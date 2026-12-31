using System.Diagnostics;
using System.Runtime.InteropServices;
using GHG.AntiCheat.Core.Infrastructure;
using GHG.AntiCheat.Core.Models;

namespace GHG.AntiCheat.Core.Services;

public sealed class MemoryScanResult
{
    public int ThreadCount { get; set; }
    public int ThreadsReadable { get; set; }
    public int UnbackedThreadCount { get; set; }
    public int ConfirmedUnbackedThreadCount { get; set; }
    public List<long> UnbackedThreadAddresses { get; } = new();
    public int PrivateExecutableRegions { get; set; }
    public int WritableExecutableRegions { get; set; }
    public int CodeSectionsChecked { get; set; }
    public int CodeSectionMismatches { get; set; }
    public int CoreCodePatches { get; set; }
    public bool DebuggerAttached { get; set; }
    public int HardwareBreakpointThreads { get; set; }
    public int ManualMappedImages { get; set; }
    public int IatHooks { get; set; }
    public List<string> IatHookDetails { get; } = new();
    public bool ParentUnknown { get; set; }
    public string? ParentName { get; set; }
    public string? ParentPath { get; set; }
    public List<string> PatchedModules { get; } = new();
    public List<string> ManualMappedBases { get; } = new();
    public bool AccessDenied { get; set; }
    public List<Finding> Findings { get; } = new();
}

public sealed class MemoryInspector
{
    private const long MaxUserAddress = 0x7FFF0000L;
    private string _lastUnbackedSignature = string.Empty;
    private int _unbackedStrikes;

    // Módulos que Steam/el runtime o el cliente No-Steam parchean legítimamente en memoria.
    private static readonly HashSet<string> RuntimePatched = new(StringComparer.OrdinalIgnoreCase)
    {
        "mss32.dll", "miles32.dll", "sdl2.dll", "steam_api.dll", "steam_api64.dll",
        "steamclient.dll", "tier0.dll", "vstdlib.dll", "crashhandler.dll",
        "gameoverlayrenderer.dll", "gameoverlayrenderer64.dll", "binkw32.dll",
        "fmodex.dll", "d3d9.dll", "dsound.dll", "opengl32.dll", "winmm.dll",
        // No-Steam / NextClient: se parchean a sí mismos y al lanzador.
        "cstrike.exe", "client_mini.dll", "clientmini.dll", "next_clientmini.dll",
        "next_engine_mini.dll", "next_engine.dll", "next_lib.dll", "next_game.dll",
        "next_ui.dll", "next_loader.dll", "nitro_api.dll", "nitro_api2.dll",
        "filesystem_proxy.dll", "particleman.dll", "serverbrowser.dll",
        "chromehtml.dll", "libcef.dll", "icudt.dll", "icuin.dll", "icuuc.dll",
        "avcodec-53.dll", "avformat-53.dll", "avutil-51.dll",
        "swscale-2.dll", "swresample-0.dll", "voice_miles.dll", "voice_speex.dll"
    };

    // Módulos esenciales: si su código cambió, es señal real.
    private static readonly HashSet<string> CoreModules = new(StringComparer.OrdinalIgnoreCase)
    {
        "hl.exe", "client.dll", "engine.dll", "hw.dll", "sw.dll", "d3d.dll",
        "gameui.dll", "mp.dll", "vgui.dll", "vgui2.dll"
    };

    public static bool IsKnownSteamEmulatorIat(string moduleName, string importedModule) =>
        string.Equals(moduleName, "vgui.dll", StringComparison.OrdinalIgnoreCase) &&
        string.Equals(importedModule, "Steam.dll", StringComparison.OrdinalIgnoreCase);

    // Steam/overlays/legacy wrappers pueden redirigir DirectDrawCreate (hw.dll
    // o sw.dll -> DDRAW.dll) a un stub privado. Un unico thunk de DirectDraw
    // no alcanza para marcar cheat; si hay otros hooks mezclados, se reportan.
    public static bool IsKnownLegacyDirectDrawIat(string moduleName, string importedModule) =>
        (string.Equals(moduleName, "hw.dll", StringComparison.OrdinalIgnoreCase) ||
         string.Equals(moduleName, "sw.dll", StringComparison.OrdinalIgnoreCase)) &&
        string.Equals(importedModule, "DDRAW.dll", StringComparison.OrdinalIgnoreCase);

    public MemoryScanResult Scan(GameInfo game, IReadOnlyList<ModuleSnapshot> modules)
    {
        var result = new MemoryScanResult();
        if (!game.Found || game.Pid <= 0) return result;

        var ranges = modules
            .Where(m => m.BaseAddress > 0 && m.Size > 0)
            .Select(m => (Start: m.BaseAddress, End: m.BaseAddress + m.Size, m.Name))
            .ToList();

        ScanThreads(game, ranges, result);
        ScanRegions(game, ranges, result);
        // Durante el arranque temprano de CS (pocos módulos cargados) la IAT
        // de hw.dll todavía puede mostrar valores transitorios que no
        // pertenecen a ningún módulo. No reportar hooks hasta que el juego
        // termine de cargar.
        if (modules.Count >= 80)
            ScanIatHooks(game, modules, ranges, result);
        CheckCodeSections(game, modules, result);
        CheckDebugger(game, result);
        CheckParent(game, result);

        if (result.ThreadCount > 0 && result.ThreadsReadable == 0)
            result.AccessDenied = true;

        if (result.AccessDenied)
        {
            result.Findings.Add(new Finding(
                "MEM_ACCESS_DENIED",
                "No se pudo inspeccionar la memoria del juego",
                SecurityLevel.Warning,
                "Ejecutá GHG AntiCheat como administrador para inspeccionar la memoria de hl.exe."));
        }

        var confirmedUnbacked = ConfirmUnbackedThreads(result);
        if (result.UnbackedThreadCount > 0 && confirmedUnbacked)
        {
            result.Findings.Add(new Finding(
                "MEM_UNBACKED_THREAD",
                "Hilos sin módulo de respaldo",
                result.UnbackedThreadCount > 1 ? SecurityLevel.Suspicious : SecurityLevel.Warning,
                $"{result.UnbackedThreadCount} hilo(s) con dirección de inicio fuera de los módulos conocidos. Indicador típico de CreateRemoteThread. Confirmado en escaneos consecutivos."));
        }

        if (result.WritableExecutableRegions > 0)
        {
            result.Findings.Add(new Finding(
                "MEM_RWX",
                "Regiones RWX detectadas",
                SecurityLevel.Suspicious,
                $"{result.WritableExecutableRegions} región(es) de memoria ejecutable y escribible. Indicador de manipulación o inyección."));
        }

        if (result.DebuggerAttached)
        {
            result.Findings.Add(new Finding(
                "MEM_DEBUGGER",
                "Depurador adjunto a hl.exe",
                SecurityLevel.Suspicious,
                "Otro proceso está depurando el juego. Es una técnica habitual para leer o modificar memoria."));
        }

        if (result.HardwareBreakpointThreads > 0)
        {
            result.Findings.Add(new Finding(
                "MEM_HW_BREAKPOINT",
                "Breakpoints de hardware en hl.exe",
                SecurityLevel.Suspicious,
                $"{result.HardwareBreakpointThreads} hilo(s) del juego con registros DR0-DR3 activos. Indica depuración o hooks por hardware."));
        }

        if (result.ManualMappedImages > 0)
        {
            result.Findings.Add(new Finding(
                "MEM_MANUAL_MAP",
                "Imagen PE inyectada en memoria",
                SecurityLevel.Suspicious,
                $"{result.ManualMappedImages} imagen(es) PE en memoria privada sin archivo de respaldo: {string.Join(", ", result.ManualMappedBases.Take(3))}"));
        }

        if (result.IatHooks > 0)
        {
            result.Findings.Add(new Finding(
                "MEM_IAT_HOOK",
                "Importaciones redirigidas a memoria sin módulo",
                SecurityLevel.Suspicious,
                $"{result.IatHooks} entrada(s) de IAT apuntan fuera de los módulos cargados: {string.Join(" · ", result.IatHookDetails.Take(3))}"));
        }

        if (result.CodeSectionMismatches > 0)
        {
            result.Findings.Add(new Finding(
                "MEM_CODE_PATCH",
                "Código modificado en memoria",
                SecurityLevel.Info,
                $"Se modificó el .text de: {string.Join(", ", result.PatchedModules.Take(5))}"));
        }

        if (result.ParentUnknown)
        {
            result.Findings.Add(new Finding(
                "GAME_PARENT_UNKNOWN",
                "hl.exe iniciado por un proceso desconocido",
                SecurityLevel.Warning,
                $"{result.ParentName ?? "Proceso"} · {result.ParentPath ?? "ruta no disponible"}"));
        }

        return result;
    }

    private static void ScanThreads(
        GameInfo game,
        IReadOnlyList<(long Start, long End, string Name)> ranges,
        MemoryScanResult result)
    {
        var snapshot = NativeMethods.CreateToolhelp32Snapshot(NativeMethods.TH32CS_SNAPTHREAD, 0);
        if (snapshot == IntPtr.Zero || snapshot == new IntPtr(-1)) return;

        try
        {
            var entry = new NativeMethods.THREADENTRY32
            {
                dwSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.THREADENTRY32>()
            };

            if (!NativeMethods.Thread32First(snapshot, ref entry)) return;

            do
            {
                if (entry.th32OwnerProcessID != (uint)game.Pid) continue;
                result.ThreadCount++;

                var thread = NativeMethods.OpenThread(
                    NativeMethods.THREAD_QUERY_INFORMATION |
                    NativeMethods.THREAD_QUERY_LIMITED_INFORMATION |
                    NativeMethods.THREAD_GET_CONTEXT |
                    NativeMethods.THREAD_SUSPEND_RESUME,
                    false,
                    entry.th32ThreadID);

                if (thread == IntPtr.Zero)
                {
                    thread = NativeMethods.OpenThread(
                        NativeMethods.THREAD_QUERY_INFORMATION | NativeMethods.THREAD_QUERY_LIMITED_INFORMATION,
                        false,
                        entry.th32ThreadID);
                }

                if (thread == IntPtr.Zero) continue;

                result.ThreadsReadable++;

                try
                {
                    var suspended = NativeMethods.SuspendThread(thread);
                    if (suspended != uint.MaxValue)
                    {
                        try
                        {
                            if (HasHardwareBreakpoints(thread))
                                result.HardwareBreakpointThreads++;
                        }
                        finally
                        {
                            NativeMethods.ResumeThread(thread);
                        }
                    }

                    var status = NativeMethods.NtQueryInformationThread(
                        thread,
                        NativeMethods.ThreadQuerySetWin32StartAddress,
                        out var startAddress,
                        IntPtr.Size,
                        out _);

                    if (status != 0 || startAddress == IntPtr.Zero) continue;

                    var address = startAddress.ToInt64();
                    if (address <= 0 || address >= MaxUserAddress) continue;

                    var backed = ranges.Any(range => address >= range.Start && address < range.End);
                    if (!backed)
                    {
                        result.UnbackedThreadCount++;
                        result.UnbackedThreadAddresses.Add(address);
                    }
                }
                finally
                {
                    NativeMethods.CloseHandle(thread);
                }
            }
            while (NativeMethods.Thread32Next(snapshot, ref entry));
        }
        catch (Exception ex)
        {
            AppLogger.Warn("memory", "Error al inspeccionar hilos", ex);
        }
        finally
        {
            NativeMethods.CloseHandle(snapshot);
        }
    }

    private static bool HasHardwareBreakpoints(IntPtr thread)
    {
        const int contextSize = 716; // sizeof(CONTEXT) en x86.
        var buffer = Marshal.AllocHGlobal(contextSize);
        try
        {
            for (var i = 0; i < 32; i++) Marshal.WriteByte(buffer, i, 0);
            Marshal.WriteInt32(buffer, 0, unchecked((int)NativeMethods.CONTEXT_DEBUG_REGISTERS));

            if (!NativeMethods.GetThreadContext(thread, buffer)) return false;

            return Marshal.ReadInt32(buffer, 4) != 0 ||
                   Marshal.ReadInt32(buffer, 8) != 0 ||
                   Marshal.ReadInt32(buffer, 12) != 0 ||
                   Marshal.ReadInt32(buffer, 16) != 0;
        }
        catch
        {
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private bool ConfirmUnbackedThreads(MemoryScanResult result)
    {
        if (result.UnbackedThreadCount == 0)
        {
            _lastUnbackedSignature = string.Empty;
            _unbackedStrikes = 0;
            result.ConfirmedUnbackedThreadCount = 0;
            return false;
        }

        var signature = string.Join(",", result.UnbackedThreadAddresses.OrderBy(address => address));
        if (string.Equals(signature, _lastUnbackedSignature, StringComparison.Ordinal))
            _unbackedStrikes++;
        else
        {
            _lastUnbackedSignature = signature;
            _unbackedStrikes = 1;
        }

        var confirmed = _unbackedStrikes >= 2;
        result.ConfirmedUnbackedThreadCount = confirmed ? result.UnbackedThreadCount : 0;
        return confirmed;
    }

    private static bool LooksLikePeImage(IntPtr process, IntPtr address)
    {
        var header = ReadMemory(process, address, 0x400);
        if (header is null || header.Length < 0x40) return false;
        if (header[0] != (byte)'M' || header[1] != (byte)'Z') return false;

        var peOffset = BitConverter.ToInt32(header, 0x3C);
        if (peOffset <= 0 || peOffset + 4 > header.Length) return false;

        return header[peOffset] == (byte)'P' &&
               header[peOffset + 1] == (byte)'E' &&
               header[peOffset + 2] == 0 &&
               header[peOffset + 3] == 0;
    }

    private static void CheckDebugger(GameInfo game, MemoryScanResult result)
    {
        var process = NativeMethods.OpenProcess(
            NativeMethods.PROCESS_QUERY_INFORMATION | NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION,
            false,
            game.Pid);

        if (process == IntPtr.Zero) return;

        try
        {
            if (NativeMethods.CheckRemoteDebuggerPresent(process, out var present) && present)
                result.DebuggerAttached = true;
        }
        finally
        {
            NativeMethods.CloseHandle(process);
        }
    }

    private static void CheckParent(GameInfo game, MemoryScanResult result)
    {
        uint parentPid = 0;

        var snapshot = NativeMethods.CreateToolhelp32Snapshot(NativeMethods.TH32CS_SNAPPROCESS, 0);
        if (snapshot == IntPtr.Zero || snapshot == new IntPtr(-1)) return;

        try
        {
            var entry = new NativeMethods.PROCESSENTRY32
            {
                dwSize = (uint)Marshal.SizeOf<NativeMethods.PROCESSENTRY32>()
            };

            if (!NativeMethods.Process32First(snapshot, ref entry)) return;

            do
            {
                if (entry.th32ProcessID == (uint)game.Pid)
                {
                    parentPid = entry.th32ParentProcessID;
                    break;
                }
            }
            while (NativeMethods.Process32Next(snapshot, ref entry));
        }
        finally
        {
            NativeMethods.CloseHandle(snapshot);
        }

        if (parentPid == 0) return;

        string? name = null;
        try
        {
            using var parent = Process.GetProcessById((int)parentPid);
            name = parent.ProcessName;
        }
        catch
        {
            return;
        }

        var path = NativeMethods.GetProcessPath((int)parentPid);

        var trusted = name.Equals("steam", StringComparison.OrdinalIgnoreCase) ||
                      name.Equals("steamwebhelper", StringComparison.OrdinalIgnoreCase) ||
                      name.Equals("explorer", StringComparison.OrdinalIgnoreCase) ||
                      name.Equals("hl", StringComparison.OrdinalIgnoreCase) ||
                      name.Equals("hlds", StringComparison.OrdinalIgnoreCase) ||
                      name.Equals("cstrike", StringComparison.OrdinalIgnoreCase) ||
                      IsInsideGameDirectory(path ?? string.Empty, game.InstallDirectory) ||
                      IsTrustedPublisher(path);

        if (trusted) return;

        result.ParentUnknown = true;
        result.ParentName = $"{name}.exe (PID {parentPid})";
        result.ParentPath = path;
    }

    private static bool IsTrustedPublisher(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;

        try
        {
            var company = FileVersionInfo.GetVersionInfo(path).CompanyName ?? string.Empty;
            return company.Contains("Valve", StringComparison.OrdinalIgnoreCase) ||
                   company.Contains("Microsoft", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static void ScanRegions(
        GameInfo game,
        IReadOnlyList<(long Start, long End, string Name)> ranges,
        MemoryScanResult result)
    {
        var process = NativeMethods.OpenProcess(
            NativeMethods.PROCESS_QUERY_INFORMATION | NativeMethods.PROCESS_VM_READ,
            false,
            game.Pid);

        if (process == IntPtr.Zero)
        {
            result.AccessDenied = true;
            return;
        }

        try
        {
            var address = new IntPtr(0x10000);
            var stopwatch = Stopwatch.StartNew();
            var iterations = 0;

            while (address.ToInt64() < MaxUserAddress && iterations++ < 150_000 &&
                   stopwatch.ElapsedMilliseconds < 1500)
            {
                var querySize = new IntPtr(System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MEMORY_BASIC_INFORMATION>());
                var queried = NativeMethods.VirtualQueryEx(process, address, out var info, querySize);
                if (queried == IntPtr.Zero) break;

                var regionSize = (long)info.RegionSize.ToUInt64();
                if (regionSize <= 0) break;

                var next = address.ToInt64() + regionSize;
                if (next <= address.ToInt64()) break;

                if (info.State == NativeMethods.MEM_COMMIT &&
                    NativeMethods.IsExecutableProtection(info.Protect) &&
                    (info.Protect & NativeMethods.PAGE_GUARD) == 0)
                {
                    var executablePrivate = info.Type != NativeMethods.MEM_IMAGE;
                    var writableExecutable = NativeMethods.IsWritableExecutable(info.Protect);

                    if (executablePrivate && regionSize >= 0x1000)
                    {
                        var insideModule = ranges.Any(range =>
                            address.ToInt64() >= range.Start && address.ToInt64() < range.End);

                        if (!insideModule)
                        {
                            result.PrivateExecutableRegions++;

                            if (LooksLikePeImage(process, address))
                            {
                                result.ManualMappedImages++;
                                if (result.ManualMappedBases.Count < 5)
                                    result.ManualMappedBases.Add($"0x{address.ToInt64():X}");
                            }
                        }
                    }

                    if (writableExecutable && info.Type == NativeMethods.MEM_IMAGE)
                        result.WritableExecutableRegions++;
                }

                address = new IntPtr(next);
            }
        }
        catch (Exception ex)
        {
            AppLogger.Warn("memory", "Error al recorrer regiones de memoria", ex);
        }
        finally
        {
            NativeMethods.CloseHandle(process);
        }
    }

    private static void ScanIatHooks(
        GameInfo game,
        IReadOnlyList<ModuleSnapshot> modules,
        IReadOnlyList<(long Start, long End, string Name)> ranges,
        MemoryScanResult result)
    {
        var candidates = modules
            .Where(m => m.BaseAddress > 0 && m.Size > 0 && CoreModules.Contains(m.Name))
            .OrderBy(m => ModulePriority(m.Name))
            .Take(8)
            .ToList();

        if (candidates.Count == 0) return;

        var process = NativeMethods.OpenProcess(
            NativeMethods.PROCESS_QUERY_INFORMATION | NativeMethods.PROCESS_VM_READ,
            false,
            game.Pid);

        if (process == IntPtr.Zero) return;

        try
        {
            foreach (var module in candidates)
            {
                try
                {
                    ScanModuleIat(process, module, ranges, result);
                }
                catch
                {
                    // Módulo no legible: continuar con el resto.
                }
            }
        }
        finally
        {
            NativeMethods.CloseHandle(process);
        }
    }

    private static void ScanModuleIat(
        IntPtr process,
        ModuleSnapshot module,
        IReadOnlyList<(long Start, long End, string Name)> ranges,
        MemoryScanResult result)
    {
        var header = ReadMemory(process, new IntPtr(module.BaseAddress), 0x1000);
        if (header is null || header.Length < 0x200) return;
        if (header[0] != (byte)'M' || header[1] != (byte)'Z') return;

        var peOffset = BitConverter.ToInt32(header, 0x3C);
        if (peOffset <= 0 || peOffset + 0x18 > header.Length) return;
        if (header[peOffset] != (byte)'P' || header[peOffset + 1] != (byte)'E') return;

        var coff = peOffset + 4;
        if (coff + 20 > header.Length) return;

        var optionalSize = BitConverter.ToUInt16(header, coff + 16);
        var optional = coff + 20;
        if (optionalSize < 0x70 || optional + optionalSize > header.Length) return;
        if (BitConverter.ToUInt16(header, optional) != 0x10B) return; // Solo PE32.

        var dataDirectory = optional + 96;
        if (dataDirectory + 16 > header.Length) return;

        var importRva = BitConverter.ToUInt32(header, dataDirectory + 8);
        var importSize = BitConverter.ToUInt32(header, dataDirectory + 12);
        if (importRva == 0 || importSize == 0) return;

        var descriptorBytes = (int)Math.Min(importSize, 0x4000);
        var descriptors = ReadMemory(process, new IntPtr(module.BaseAddress + importRva), descriptorBytes);
        if (descriptors is null) return;

        var scannedEntries = 0;

        for (var offset = 0; offset + 20 <= descriptors.Length; offset += 20)
        {
            var originalFirstThunk = BitConverter.ToUInt32(descriptors, offset);
            var nameRva = BitConverter.ToUInt32(descriptors, offset + 12);
            var firstThunk = BitConverter.ToUInt32(descriptors, offset + 16);
            if (originalFirstThunk == 0 && nameRva == 0 && firstThunk == 0) break;
            if (firstThunk == 0) continue;

            var importedModule = ReadAscii(process, module.BaseAddress + nameRva, 64) ?? "?";

            // En clientes No-Steam, vgui.dll suele importar una tabla completa
            // de stubs de un emulador Steam.dll (direcciones bajas y contiguas
            // que no pertenecen a un módulo PE normal). No es un cheat.
            if (IsKnownSteamEmulatorIat(module.Name, importedModule) ||
                IsKnownLegacyDirectDrawIat(module.Name, importedModule))
                continue;

            var iatAddress = module.BaseAddress + firstThunk;

            for (var index = 0; index < 4096 && scannedEntries < 12000; index += 256)
            {
                var chunk = ReadMemory(process, new IntPtr(iatAddress + index * 4), 256 * 4);
                if (chunk is null || chunk.Length < 4) break;

                var stop = false;
                for (var i = 0; i + 4 <= chunk.Length; i += 4)
                {
                    scannedEntries++;
                    var target = BitConverter.ToUInt32(chunk, i);
                    if (target == 0)
                    {
                        stop = true;
                        break;
                    }

                    if (target == 0 || target == uint.MaxValue) continue;

                    var inside = ranges.Any(range => target >= range.Start && target < range.End);
                    if (inside) continue;

                    // Algunos thunks legítimos (por ejemplo las importaciones de
                    // OPENGL32.dll en hw.dll) pueden no aparecer en la lista de
                    // módulos por diferencias de enumeración. Si la dirección
                    // pertenece a una imagen mapeada, no es un hook a memoria
                    // privada y no debe reportarse.
                    if (IsImageBacked(process, target)) continue;

                    result.IatHooks++;
                    if (result.IatHookDetails.Count < 8)
                    {
                        result.IatHookDetails.Add(
                            $"{module.Name} -> {importedModule} #{index + (i / 4)}: 0x{target:X8}");
                    }
                }

                if (stop) break;
            }
        }
    }

    private static bool IsImageBacked(IntPtr process, uint address)
    {
        var size = new IntPtr(Marshal.SizeOf<NativeMethods.MEMORY_BASIC_INFORMATION>());
        var queried = NativeMethods.VirtualQueryEx(process, new IntPtr(address), out var info, size);
        return queried != IntPtr.Zero && info.Type == NativeMethods.MEM_IMAGE;
    }

    private static string? ReadAscii(IntPtr process, long address, int maxLength)
    {
        var bytes = ReadMemory(process, new IntPtr(address), maxLength);
        if (bytes is null) return null;

        var length = Array.IndexOf(bytes, (byte)0);
        if (length < 0) length = bytes.Length;
        return System.Text.Encoding.ASCII.GetString(bytes, 0, length);
    }

    private static void CheckCodeSections(
        GameInfo game,
        IReadOnlyList<ModuleSnapshot> modules,
        MemoryScanResult result)
    {
        var candidates = modules
            .Where(m => m.FilePath is not null && m.Size > 0 &&
                        (m.FilePath!.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
                         m.FilePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)))
            .Where(m => !m.IsSystemModule && m.Reason != "Overlay conocido")
            .Where(m => !m.IsGhgModule && !RuntimePatched.Contains(m.Name))
            // Solo el núcleo del juego y módulos externos. Los componentes
            // No-Steam/NextClient se parchean solos y no son señal.
            .Where(m => IsCriticalCodeModule(m.Name) || (!m.IsGameModule && !m.IsSteamModule))
            .OrderBy(m => ModulePriority(m.Name))
            .Take(12)
            .ToList();

        if (candidates.Count == 0) return;

        var process = NativeMethods.OpenProcess(
            NativeMethods.PROCESS_QUERY_INFORMATION | NativeMethods.PROCESS_VM_READ,
            false,
            game.Pid);

        if (process == IntPtr.Zero)
        {
            result.AccessDenied = true;
            return;
        }

        try
        {
            foreach (var module in candidates)
            {
                try
                {
                    if (CompareCodeSection(process, module))
                    {
                        result.CodeSectionMismatches++;
                        result.PatchedModules.Add(module.Name);
                        if (CoreModules.Contains(module.Name))
                            result.CoreCodePatches++;
                    }
                    result.CodeSectionsChecked++;
                }
                catch
                {
                    // Unreadable module: skip.
                }
            }
        }
        finally
        {
            NativeMethods.CloseHandle(process);
        }
    }

    private static bool IsCriticalCodeModule(string name) =>
        name.Equals("hl.exe", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("client.dll", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("engine.dll", StringComparison.OrdinalIgnoreCase);

    private static int ModulePriority(string name)
    {
        if (name.Equals("hl.exe", StringComparison.OrdinalIgnoreCase)) return 0;
        if (name.Equals("client.dll", StringComparison.OrdinalIgnoreCase)) return 1;
        if (name.Equals("engine.dll", StringComparison.OrdinalIgnoreCase)) return 2;
        if (name.Equals("hw.dll", StringComparison.OrdinalIgnoreCase)) return 3;
        return 10;
    }

    private static bool IsInsideGameDirectory(string path, string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory)) return false;

        try
        {
            var full = Path.GetFullPath(path);
            var root = Path.GetFullPath(directory!);
            return full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(full, root, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static bool CompareCodeSection(IntPtr process, ModuleSnapshot module)
    {
        if (module.FilePath is null || !File.Exists(module.FilePath)) return false;

        var header = ReadMemory(process, new IntPtr(module.BaseAddress), 0x1000);
        if (header is null || header.Length < 0x1000) return false;
        if (header[0] != (byte)'M' || header[1] != (byte)'Z') return false;

        var peOffset = BitConverter.ToInt32(header, 0x3C);
        if (peOffset <= 0 || peOffset + 0x100 >= header.Length) return false;
        if (header[peOffset] != (byte)'P' || header[peOffset + 1] != (byte)'E') return false;

        var coff = peOffset + 4;
        var sections = BitConverter.ToUInt16(header, coff + 2);
        var optionalSize = BitConverter.ToUInt16(header, coff + 16);
        var optional = coff + 20;

        if (sections == 0 || sections > 96) return false;
        if (optional + optionalSize >= header.Length) return false;

        var magic = BitConverter.ToUInt16(header, optional);
        if (magic != 0x10B) return false; // PE32 only.

        var imageBase = BitConverter.ToUInt32(header, optional + 28);
        if (imageBase != module.BaseAddress) return false; // Relocations would alter .text.

        var sectionTable = optional + optionalSize;
        for (var i = 0; i < sections; i++)
        {
            var section = sectionTable + i * 40;
            if (section + 40 > header.Length) break;

            var name = System.Text.Encoding.ASCII.GetString(header, section, 8).TrimEnd('\0');
            if (!string.Equals(name, ".text", StringComparison.OrdinalIgnoreCase)) continue;

            var virtualSize = BitConverter.ToUInt32(header, section + 8);
            var virtualAddress = BitConverter.ToUInt32(header, section + 12);
            var rawSize = BitConverter.ToUInt32(header, section + 16);
            var rawPointer = BitConverter.ToUInt32(header, section + 20);

            var size = (int)Math.Min(virtualSize == 0 ? rawSize : virtualSize, rawSize);
            if (size <= 0 || size > 16 * 1024 * 1024) return false;

            var memory = ReadMemory(process, new IntPtr(module.BaseAddress + virtualAddress), size);
            if (memory is null || memory.Length != size) return false;

            using var file = new FileStream(module.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (rawPointer + (long)size > file.Length) return false;

            file.Seek(rawPointer, SeekOrigin.Begin);
            var disk = new byte[size];
            var read = file.Read(disk, 0, size);
            if (read != size) return false;

            var memoryHash = System.Security.Cryptography.SHA256.HashData(memory);
            var diskHash = System.Security.Cryptography.SHA256.HashData(disk);
            return !memoryHash.SequenceEqual(diskHash);
        }

        return false;
    }

    private static byte[]? ReadMemory(IntPtr process, IntPtr address, int size)
    {
        var buffer = new byte[size];
        if (!NativeMethods.ReadProcessMemory(process, address, buffer, new IntPtr(size), out var read))
            return null;

        var bytes = read.ToInt64();
        if (bytes <= 0) return null;
        if (bytes == size) return buffer;

        var partial = new byte[bytes];
        Array.Copy(buffer, partial, (int)bytes);
        return partial;
    }
}
