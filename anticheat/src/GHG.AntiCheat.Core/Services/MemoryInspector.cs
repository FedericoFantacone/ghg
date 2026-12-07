using System.Diagnostics;
using GHG.AntiCheat.Core.Infrastructure;
using GHG.AntiCheat.Core.Models;

namespace GHG.AntiCheat.Core.Services;

public sealed class MemoryScanResult
{
    public int ThreadCount { get; set; }
    public int ThreadsReadable { get; set; }
    public int UnbackedThreadCount { get; set; }
    public int PrivateExecutableRegions { get; set; }
    public int WritableExecutableRegions { get; set; }
    public int CodeSectionsChecked { get; set; }
    public int CodeSectionMismatches { get; set; }
    public bool AccessDenied { get; set; }
    public List<Finding> Findings { get; } = new();
}

public sealed class MemoryInspector
{
    private const long MaxUserAddress = 0x7FFF0000L;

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
        CheckCodeSections(game, modules, result);

        if (result.ThreadCount > 0 && result.ThreadsReadable == 0)
            result.AccessDenied = true;

        if (result.AccessDenied)
        {
            var level = EnvironmentInfo.IsElevated() ? SecurityLevel.Suspicious : SecurityLevel.Info;
            result.Findings.Add(new Finding(
                "MEM_ACCESS_DENIED",
                "No se pudo inspeccionar la memoria del juego",
                level,
                EnvironmentInfo.IsElevated()
                    ? "El anticheat corre elevado pero no puede abrir la memoria del juego. Revisá la configuración."
                    : "hl.exe está elevado (Steam) y el cliente no puede abrir su memoria. Ejecutá GHG AntiCheat como administrador para completar el análisis."));
        }

        if (result.UnbackedThreadCount > 0)
        {
            result.Findings.Add(new Finding(
                "MEM_UNBACKED_THREAD",
                "Hilos sin módulo de respaldo",
                result.UnbackedThreadCount > 1 ? SecurityLevel.Suspicious : SecurityLevel.Warning,
                $"{result.UnbackedThreadCount} hilo(s) con dirección de inicio fuera de los módulos conocidos. Indicador típico de CreateRemoteThread."));
        }

        if (result.PrivateExecutableRegions > 0)
        {
            result.Findings.Add(new Finding(
                "MEM_PRIVATE_EXEC",
                "Memoria ejecutable privada",
                result.PrivateExecutableRegions > 2 ? SecurityLevel.Suspicious : SecurityLevel.Warning,
                $"{result.PrivateExecutableRegions} región(es) ejecutables no respaldadas por un archivo. Puede ser shellcode o código generado dinámicamente."));
        }

        if (result.WritableExecutableRegions > 0)
        {
            result.Findings.Add(new Finding(
                "MEM_RWX",
                "Regiones RWX detectadas",
                SecurityLevel.Suspicious,
                $"{result.WritableExecutableRegions} región(es) de memoria ejecutable y escribible. Indicador de manipulación o inyección."));
        }

        if (result.CodeSectionMismatches > 0)
        {
            result.Findings.Add(new Finding(
                "MEM_CODE_PATCH",
                "Código modificado en memoria",
                SecurityLevel.Warning,
                $"{result.CodeSectionMismatches} sección(es) de código no coinciden con el archivo en disco."));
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
                    NativeMethods.THREAD_QUERY_INFORMATION | NativeMethods.THREAD_QUERY_LIMITED_INFORMATION,
                    false,
                    entry.th32ThreadID);

                if (thread == IntPtr.Zero) continue;

                result.ThreadsReadable++;

                try
                {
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
                        result.UnbackedThreadCount++;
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

            while (address.ToInt64() < MaxUserAddress && iterations++ < 250_000 &&
                   stopwatch.ElapsedMilliseconds < 2500)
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
                            result.PrivateExecutableRegions++;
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

    private static void CheckCodeSections(
        GameInfo game,
        IReadOnlyList<ModuleSnapshot> modules,
        MemoryScanResult result)
    {
        var candidates = modules
            .Where(m => m.FilePath is not null && m.Size > 0 &&
                        (m.FilePath!.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
                         m.FilePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)))
            .Where(m => !m.IsSystemModule && !m.IsSteamModule && m.Reason != "Overlay conocido")
            .Take(8)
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
                        result.CodeSectionMismatches++;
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
