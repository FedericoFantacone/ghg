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
        "filesystem_proxy.dll", "core.dll", "proxy.dll",
        "tier0.dll", "tier0_s.dll", "vstdlib.dll", "vstdlib_s.dll",
        "steamclient.dll", "steam.dll", "steam_api.dll", "steam_api64.dll",
        "openal32.dll", "wrap_oal.dll", "mss32.dll", "a3dapi.dll",
        "mssmp3.asi", "mssvoice.asi", "mssmp3asii.dll", "avifil32.dll",
        "next_engine_mini.dll", "next_lib.dll", "nitro_api2.dll",
        "chromehtml.dll", "libcef.dll", "sdl2.dll", "demoplayer.dll",
        "binkawin.asi", "hl.exe", "cstrike.exe", "hltv.exe", "cs.exe",
        "d3d8.dll", "d3d9.dll", "d3d10.dll", "d3d11.dll", "dxgi.dll",
        "opengl32.dll", "dinput8.dll", "dsound.dll", "winmm.dll",
        "version.dll", "winhttp.dll", "wininet.dll", "bass.dll", "bass2d.dll", "sdl.dll",
        // Componentes del cliente No-Steam / NextClient.
        "client_mini.dll", "clientmini.dll", "next_clientmini.dll",
        "next_engine.dll", "next_game.dll", "next_ui.dll", "next_loader.dll",
        "nitro_api.dll", "particleman.dll", "serverbrowser.dll",
        "icudt.dll", "icuin.dll", "icuuc.dll",
        "avcodec-53.dll", "avformat-53.dll", "avutil-51.dll",
        "swscale-2.dll", "swresample-0.dll",
        "voice_miles.dll", "voice_speex.dll"
    };

    // Componentes propios de GSClient 1.6. Solo se aceptan cuando la carpeta
    // fue identificada como una instalación GSClient; si faltan los marcadores,
    // siguen siendo DLLs desconocidas para no ocultar cheats.
    private static readonly HashSet<string> GsClientModules = new(StringComparer.OrdinalIgnoreCase)
    {
        "appcore.dll", "apprun.dll", "engine.dll", "client_s.dll",
        "video.dll", "crashhandler.dll", "tier0_d.dll", "vstdlib_d.dll",
        "libcurl.dll", "libavcodec-57.dll", "libavformat-57.dll",
        "libavutil-55.dll", "libswscale-4.dll", "libavresample-3.dll"
    };

    private static readonly HashSet<string> OverlayModules = new(StringComparer.OrdinalIgnoreCase)
    {
        "gameoverlayrenderer.dll", "gameoverlayrenderer64.dll", "discordhook.dll",
        "discordhook64.dll", "discord_rpc.dll", "discord_game_sdk.dll",
        "rtsshooks.dll", "rtsshooks64.dll", "rtsscore.dll", "nahimic3.dll", "nahimic2.dll",
        "obs-hook64.dll", "obs-hook32.dll", "overlay.dll", "graphics-hook.dll",
        "graphics-hook32.dll", "graphics-hook64.dll", "nvspcap.dll", "nvspcap64.dll",
        "medal-hook.dll", "medal-hook64.dll", "xboxgamebar.dll"
    };



    private static readonly string[] TrustedPublishers =
    {
        "Microsoft", "Valve", "Discord", "NVIDIA", "AMD", "Advanced Micro Devices",
        "Intel", "OBS", "Overwolf", "RivaTuner", "Unwinder", "MSI", "Medal",
        "Easy Anti-Cheat", "BattlEye", "Malwarebytes", "Avast", "AVG", "ESET",
        "Kaspersky", "Bitdefender", "Norton", "McAfee", "CrowdStrike", "SentinelOne",
        "Gen Digital", "NortonLifeLock", "Avast Software", "Avira", "G Data",
        "Trend Micro", "Sophos", "F-Secure", "Panda Security", "Webroot", "Comodo",
        "Qihoo", "360 Security",
        "Logitech", "Razer", "Corsair", "SteelSeries", "Streamlabs", "Twitch",
        "TeamViewer", "AnyDesk", "Nahimic", "A-Volute", "Elgato", "Voicemod",
        "Waves", "Realtek", "Dolby", "DTS", "Sonic", "GoXLR", "FACEIT", "ESEA", "ESL"
    };

    // Carpetas de antivirus conocidos. Los hooks de seguridad (por ejemplo
    // ashook.dll de AVG) se inyectan legítimamente en todos los procesos.
    private static readonly string[] SecurityVendorFolders =
    {
        @"\avg\", @"\avast\", @"\avira\", @"\bitdefender\", @"\eset\", @"\kaspersky",
        @"\malwarebytes\", @"\mcafee\", @"\norton\", @"\symantec\", @"\sophos\",
        @"\trend micro\", @"\g data\", @"\f-secure\", @"\crowdstrike\", @"\sentinelone\",
        @"\panda security\", @"\webroot\", @"\comodo\"
    };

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
        var isGsClientComponent = game.IsGsClient && GsClientModules.Contains(entry.szModule);
        var isOverlay = OverlayModules.Contains(entry.szModule);
        var isInjectedPath = IsInjectedLocation(path);
        var cheat = CheatSignatures.Match(lowerName);

        if (module.IsGhgModule)
        {
            var expected = Path.Combine(AppPaths.Cache, "native", "GHGClient.dll");
            var legitimate = !string.IsNullOrWhiteSpace(path) &&
                             string.Equals(Path.GetFullPath(path!), Path.GetFullPath(expected), StringComparison.OrdinalIgnoreCase);

            module.Level = legitimate ? SecurityLevel.Clean : SecurityLevel.Suspicious;
            module.Reason = legitimate
                ? "Módulo GHG AntiCheat"
                : "Suplantación del módulo GHGClient.dll";
            return module;
        }

        if (string.IsNullOrWhiteSpace(path))
        {
            module.Level = SecurityLevel.Suspicious;
            module.Reason = "Módulo sin archivo de respaldo";
            return module;
        }

        if (!File.Exists(path))
        {
            module.Level = SecurityLevel.Suspicious;
            module.Reason = "El archivo del módulo ya no existe en disco";
            return module;
        }

        if (cheat is not null)
        {
            module.Level = cheat.Value.Strong || isInjectedPath || module.IsGameModule
                ? SecurityLevel.Detected
                : SecurityLevel.Suspicious;
            module.Reason = $"Nombre de módulo asociado a cheats ({cheat.Value.Token})";
            return module;
        }

        if (isOverlay && IsTrustedOverlay(path!))
        {
            module.Level = SecurityLevel.Clean;
            module.Reason = "Overlay conocido";
            return module;
        }

        if (module.IsSteamModule && IsValveSigned(path!))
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

        if (module.IsGameModule)
        {
            // Un opengl32.dll en la raíz del juego no es el de Windows: es el
            // patrón clásico de proxy/hack OpenGL para CS 1.6 (wallhack/ESP).
            if (IsLocalOpenGlProxy(entry.szModule))
            {
                module.Level = SecurityLevel.Suspicious;
                module.Reason = "OPENGL32.dll cargada desde la carpeta del juego (posible proxy/hack OpenGL)";
                return module;
            }

            if (isKnownGame || module.IsSteamModule || isGsClientComponent)
            {
                module.Level = SecurityLevel.Clean;
                module.Reason = isGsClientComponent && !isKnownGame && !module.IsSteamModule
                    ? "Componente de GSClient 1.6 dentro de la carpeta del juego"
                    : "Componente del cliente dentro de la carpeta del juego";
                return module;
            }

            module.Level = SecurityLevel.Warning;
            module.Reason = "DLL dentro de la carpeta del juego no reconocida";
            return module;
        }

        if (isInjectedPath)
        {
            module.Level = SecurityLevel.Suspicious;
            module.Reason = "Módulo cargado desde Temp, Descargas o Escritorio";
            return module;
        }

        module.IsSignatureChecked = checkSignature;
        module.IsSigned = checkSignature && IsSigned(path!);

        if (IsTrustedPublisher(path!))
        {
            module.Level = SecurityLevel.Clean;
            module.Reason = "Módulo externo de un editor confiable";
            return module;
        }

        if (module.IsSigned && IsTrustedVendorPath(path!))
        {
            module.Level = SecurityLevel.Clean;
            module.Reason = "Componente de seguridad reconocido";
            return module;
        }

        // Una DLL firmada por un editor desconocido no confirma un cheat: puede
        // ser un overlay, un hook de antivirus o una herramienta de accesibilidad.
        // Queda como advertencia interna en lugar de DETECTED.
        module.Level = module.IsSigned ? SecurityLevel.Warning : SecurityLevel.Suspicious;
        module.Reason = module.IsSigned
            ? "Módulo externo firmado por un editor no reconocido"
            : "DLL externa cargada en el juego sin ser componente del juego";
        return module;
    }

    public static bool IsLocalOpenGlProxy(string name) =>
        string.Equals(name, "opengl32.dll", StringComparison.OrdinalIgnoreCase);

    internal static bool IsGsClientComponent(string name) =>
        GsClientModules.Contains(name);

    /// <summary>
    /// Comprueba si el archivo está dentro de la carpeta de un antivirus conocido.
    /// El llamador debe verificar además que el archivo esté firmado.
    /// </summary>
    public static bool IsTrustedVendorPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;

        var lower = path.ToLowerInvariant();
        if (!IsUnderProgramFiles(lower)) return false;

        return SecurityVendorFolders.Any(folder =>
            lower.Contains(folder, StringComparison.Ordinal));
    }

    private static bool IsUnderProgramFiles(string lowerPath)
    {
        // Se comparan ambas variantes como texto porque el proceso es de 32 bits
        // y la redirección de WOW64 puede devolver solo "Program Files (x86)".
        return lowerPath.Contains(@"\program files\", StringComparison.Ordinal) ||
               lowerPath.Contains(@"\program files (x86)\", StringComparison.Ordinal);
    }

    private static bool IsValveSigned(string path)
    {
        var publisher = GetPublisher(path);
        return publisher?.Contains("Valve", StringComparison.OrdinalIgnoreCase) == true;
    }

    private static bool IsSigned(string path) => GetPublisher(path) is not null;

    private static bool IsTrustedPublisher(string path)
    {
        var publisher = GetPublisher(path);
        if (publisher is null) return false;

        return TrustedPublishers.Any(name =>
            publisher.Contains(name, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsTrustedOverlay(string path)
    {
        if (IsTrustedPublisher(path)) return true;

        var lower = path.ToLowerInvariant();
        var isRivaTuner = lower.Contains(@"\rivatuner") ||
                          lower.Contains(@"\rtss") ||
                          lower.Contains(@"\msi afterburner");

        return isRivaTuner && lower.Contains(@"\program files");
    }

    private static readonly Dictionary<string, string?> _publisherCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object _publisherLock = new();

    private static string? GetPublisher(string path)
    {
        lock (_publisherLock)
        {
            if (_publisherCache.TryGetValue(path, out var cached))
                return cached;
        }

        string? subject = null;
        try
        {
#pragma warning disable SYSLIB0057
            using var certificate = X509Certificate.CreateFromSignedFile(path);
#pragma warning restore SYSLIB0057
            using var certificate2 = new X509Certificate2(certificate);
            subject = certificate2.Subject;
        }
        catch
        {
            subject = null;
        }

        lock (_publisherLock)
        {
            if (_publisherCache.Count > 500) _publisherCache.Clear();
            _publisherCache[path] = subject;
        }

        return subject;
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
