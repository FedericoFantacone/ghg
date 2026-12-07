using System.Security.Cryptography.X509Certificates;
using GHG.AntiCheat.Core.Infrastructure;
using GHG.AntiCheat.Core.Models;

namespace GHG.AntiCheat.Core.Services;

public sealed class ModuleScanResult
{
    public List<ModuleSnapshot> Modules { get; } = new();
    public List<Finding> Findings { get; } = new();
    public bool GhgModuleLoaded { get; set; }
    public bool CouldNotReadModules { get; set; }
}

public sealed class ModuleInspector
{
    private static readonly HashSet<string> KnownGameModules = new(StringComparer.OrdinalIgnoreCase)
    {
        "client.dll", "server.dll", "mp.dll", "hw.dll", "sw.dll", "d3d.dll",
        "gameui.dll", "vgui.dll", "vgui2.dll", "filesystem_stdio.dll",
        "tier0.dll", "tier0_s.dll", "vstdlib.dll", "vstdlib_s.dll",
        "steamclient.dll", "steam.dll", "steam_api.dll", "steam_api64.dll",
        "openal32.dll", "wrap_oal.dll", "mss32.dll", "a3dapi.dll",
        "hl.exe", "cstrike.exe"
    };

    private static readonly HashSet<string> OverlayModules = new(StringComparer.OrdinalIgnoreCase)
    {
        "gameoverlayrenderer.dll", "gameoverlayrenderer64.dll", "discordhook.dll",
        "discordhook64.dll", "discord_rpc.dll", "rtsshooks64.dll", "nahimic3.dll",
        "obs-hook64.dll", "obs-hook32.dll", "overlay.dll", "graphics-hook.dll"
    };

    private static readonly string[] CheatNameFragments =
    {
        "cheat", "hack", "aimbot", "aimware", "wallhack", "triggerbot", "multihack",
        "bhop", "esp", "inject", "xenos", "sxe", "ghost", "visuals", "chams", "glow"
    };

    private readonly Dictionary<string, bool> _signatureCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _cacheLock = new();

    public ModuleScanResult Scan(GameInfo game)
    {
        var result = new ModuleScanResult();
        if (!game.Found || game.Pid <= 0) return result;

        var snapshot = NativeMethods.CreateToolhelp32Snapshot(
            NativeMethods.TH32CS_SNAPMODULE | NativeMethods.TH32CS_SNAPMODULE32,
            (uint)game.Pid);

        if (snapshot == IntPtr.Zero || snapshot == new IntPtr(-1))
        {
            result.CouldNotReadModules = true;
            return result;
        }

        try
        {
            var entry = new NativeMethods.MODULEENTRY32
            {
                dwSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MODULEENTRY32>()
            };

            if (!NativeMethods.Module32First(snapshot, ref entry))
            {
                result.CouldNotReadModules = true;
                return result;
            }

            do
            {
                var module = BuildSnapshot(entry, game);
                result.Modules.Add(module);

                if (module.IsGhgModule)
                    result.GhgModuleLoaded = true;

                if (module.Level == SecurityLevel.Clean) continue;

                var finding = new Finding(
                    $"MODULE_{SanitizeCode(module.Name)}",
                    module.Level == SecurityLevel.Detected
                        ? "DLL de cheat cargada en el juego"
                        : module.Level == SecurityLevel.Suspicious
                            ? "Módulo externo sospechoso"
                            : "Módulo externo para revisar",
                    module.Level,
                    $"{module.Name} · {module.FilePath ?? "sin ruta"} · {module.Reason}");

                result.Findings.Add(finding);
            }
            while (NativeMethods.Module32Next(snapshot, ref entry));
        }
        catch (Exception ex)
        {
            result.CouldNotReadModules = true;
            AppLogger.Warn("modules", "Error al inspeccionar módulos", ex);
        }
        finally
        {
            NativeMethods.CloseHandle(snapshot);
        }

        return result;
    }

    public ModuleSnapshot? FindModule(GameInfo game, string moduleName)
    {
        if (!game.Found) return null;
        var snapshot = NativeMethods.CreateToolhelp32Snapshot(
            NativeMethods.TH32CS_SNAPMODULE | NativeMethods.TH32CS_SNAPMODULE32,
            (uint)game.Pid);
        if (snapshot == IntPtr.Zero || snapshot == new IntPtr(-1)) return null;

        try
        {
            var entry = new NativeMethods.MODULEENTRY32
            {
                dwSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MODULEENTRY32>()
            };

            if (NativeMethods.Module32First(snapshot, ref entry))
            {
                do
                {
                    if (string.Equals(entry.szModule, moduleName, StringComparison.OrdinalIgnoreCase))
                        return BuildSnapshot(entry, game, checkSignature: false);
                }
                while (NativeMethods.Module32Next(snapshot, ref entry));
            }
        }
        finally
        {
            NativeMethods.CloseHandle(snapshot);
        }

        return null;
    }

    private ModuleSnapshot BuildSnapshot(NativeMethods.MODULEENTRY32 entry, GameInfo game, bool checkSignature = true)
    {
        var path = string.IsNullOrWhiteSpace(entry.szExePath) ? null : entry.szExePath;
        var module = new ModuleSnapshot
        {
            Name = entry.szModule,
            FilePath = path,
            BaseAddress = entry.modBaseAddr.ToInt64(),
            Size = entry.modBaseSize,
            IsGameModule = IsInsideDirectory(path, game.InstallDirectory),
            IsSystemModule = IsSystemPath(path),
            IsSteamModule = IsSteamPath(path),
            IsGhgModule = string.Equals(entry.szModule, "GHGClient.dll", StringComparison.OrdinalIgnoreCase)
        };

        var lowerName = entry.szModule.ToLowerInvariant();
        var isKnownGame = KnownGameModules.Contains(entry.szModule);
        var isOverlay = OverlayModules.Contains(entry.szModule);
        var isInjectedPath = IsInjectedLocation(path);
        var cheatToken = CheatNameFragments.FirstOrDefault(token =>
            lowerName.Contains(token, StringComparison.OrdinalIgnoreCase));

        if (module.IsGhgModule)
        {
            module.Level = SecurityLevel.Clean;
            module.Reason = "Módulo GHG AntiCheat";
            return module;
        }

        if (isOverlay)
        {
            module.Level = SecurityLevel.Clean;
            module.Reason = "Overlay conocido";
            return module;
        }

        if (module.IsSteamModule && !string.IsNullOrEmpty(path) && IsValveSigned(path!))
        {
            module.Level = SecurityLevel.Clean;
            module.Reason = "Módulo de Steam firmado por Valve";
            return module;
        }

        if (module.IsSystemModule && !isInjectedPath)
        {
            module.Level = SecurityLevel.Clean;
            return module;
        }

        if (module.IsGameModule && (isKnownGame || module.IsSteamModule))
        {
            module.Level = SecurityLevel.Clean;
            return module;
        }

        if (!string.IsNullOrEmpty(cheatToken))
        {
            module.Level = isInjectedPath || module.IsGameModule
                ? SecurityLevel.Detected
                : SecurityLevel.Suspicious;
            module.Reason = $"Nombre de módulo asociado a cheats ({cheatToken})";
            return module;
        }

        if (module.IsGameModule)
        {
            // Los clientes No-Steam agregan o reemplazan DLLs dentro de la carpeta.
            // La presencia en la carpeta no es una inyección por sí sola.
            module.Level = SecurityLevel.Clean;
            module.Reason = "Componente del cliente dentro de la carpeta del juego";
            return module;
        }

        if (isInjectedPath)
        {
            module.Level = SecurityLevel.Suspicious;
            module.Reason = "Módulo cargado desde Temp, Descargas o Escritorio";
            return module;
        }

        if (!isKnownGame && !string.IsNullOrWhiteSpace(path))
        {
            var signed = checkSignature && IsSigned(path!);
            module.IsSigned = signed;
            module.IsSignatureChecked = checkSignature;

            if (!signed)
            {
                module.Level = SecurityLevel.Warning;
                module.Reason = "DLL externa sin firma digital";
            }
            else
            {
                module.Level = SecurityLevel.Clean;
                module.Reason = "Módulo externo firmado";
            }
        }

        return module;
    }

    private static bool IsValveSigned(string path)
    {
        try
        {
#pragma warning disable SYSLIB0057
            using var certificate = X509Certificate.CreateFromSignedFile(path);
#pragma warning restore SYSLIB0057
            using var certificate2 = new X509Certificate2(certificate);
            return certificate2.Subject.Contains("Valve", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private bool IsSigned(string path)
    {
        lock (_cacheLock)
        {
            if (_signatureCache.TryGetValue(path, out var cached))
                return cached;
        }

        var signed = false;
        try
        {
#pragma warning disable SYSLIB0057
            using var certificate = X509Certificate.CreateFromSignedFile(path);
#pragma warning restore SYSLIB0057
            signed = certificate is not null;
        }
        catch
        {
            signed = false;
        }

        lock (_cacheLock)
        {
            if (_signatureCache.Count > 500) _signatureCache.Clear();
            _signatureCache[path] = signed;
        }

        return signed;
    }

    private static bool IsInsideDirectory(string? path, string? directory)
    {
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(directory)) return false;
        try
        {
            var fullPath = Path.GetFullPath(path!);
            var fullDirectory = Path.GetFullPath(directory!);
            return fullPath.StartsWith(fullDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(fullPath, fullDirectory, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static bool IsSystemPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        try
        {
            var full = Path.GetFullPath(path!);
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var system = Environment.SystemDirectory;
            var sysWow = Path.Combine(windows, "SysWOW64");
            var winSxS = Path.Combine(windows, "WinSxS");

            return full.StartsWith(Path.GetFullPath(system), StringComparison.OrdinalIgnoreCase) ||
                   full.StartsWith(Path.GetFullPath(sysWow), StringComparison.OrdinalIgnoreCase) ||
                   full.StartsWith(Path.GetFullPath(winSxS), StringComparison.OrdinalIgnoreCase) ||
                   full.StartsWith(Path.GetFullPath(windows), StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static bool IsSteamPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        var steamRoot = AppPaths.GetSteamInstallPath();
        return !string.IsNullOrWhiteSpace(steamRoot) &&
               path.StartsWith(steamRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsInjectedLocation(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        var lower = path.ToLowerInvariant();
        return lower.Contains(@"\temp\") || lower.Contains(@"\downloads\") ||
               lower.Contains(@"\desktop\") || lower.Contains(@"\appdata\local\temp\") ||
               lower.Contains(@"\users\public\");
    }

    private static string SanitizeCode(string name) =>
        new(name.Where(char.IsLetterOrDigit).Take(24).ToArray());
}
