using System.Text;
using GHG.AntiCheat.Core.Infrastructure;
using GHG.AntiCheat.Core.Models;

namespace GHG.AntiCheat.Core.Services;

public sealed class InjectionResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public string? DllPath { get; set; }
    public int Pid { get; set; }
    public long RemoteModuleHandle { get; set; }
}

public sealed class InjectionEngine
{
    private readonly ModuleInspector _moduleInspector;

    public InjectionEngine(ModuleInspector moduleInspector)
    {
        _moduleInspector = moduleInspector;
    }

    public InjectionResult Inject(GameInfo game, string dllPath, bool allowSteamInjection)
    {
        if (!game.Found || game.Pid <= 0)
            return Fail("No hay un proceso de Counter-Strike activo.");

        if (!File.Exists(dllPath))
            return Fail($"No se encontró el módulo nativo: {dllPath}");

        if (game.InstallationKind == InstallationKind.Steam && !allowSteamInjection)
        {
            return Fail("Inyección bloqueada en instalaciones de Steam para evitar conflictos con VAC. " +
                        "El monitoreo externo sigue activo.");
        }

        if (Environment.Is64BitProcess)
            return Fail("El cliente debe ejecutarse en modo x86 para inyectar en hl.exe.");

        if (Environment.Is64BitOperatingSystem)
        {
            var probe = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, game.Pid);
            if (probe != IntPtr.Zero)
            {
                try
                {
                    if (NativeMethods.IsWow64Process(probe, out var wow64) && !wow64)
                        return Fail("hl.exe se está ejecutando en 64 bits; se requiere un proceso de 32 bits.");
                }
                finally
                {
                    NativeMethods.CloseHandle(probe);
                }
            }
        }

        NativeMethods.EnableDebugPrivilege();

        var process = NativeMethods.OpenProcess(
            NativeMethods.PROCESS_CREATE_THREAD |
            NativeMethods.PROCESS_QUERY_INFORMATION |
            NativeMethods.PROCESS_VM_OPERATION |
            NativeMethods.PROCESS_VM_WRITE |
            NativeMethods.PROCESS_VM_READ,
            false,
            game.Pid);

        if (process == IntPtr.Zero)
        {
            var error = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
            return Fail(error == 5
                ? "Acceso denegado al proceso del juego. Ejecutá GHG AntiCheat como administrador."
                : $"No se pudo abrir hl.exe (PID {game.Pid}), error {error}.");
        }

        IntPtr remoteMemory = IntPtr.Zero;
        IntPtr thread = IntPtr.Zero;

        try
        {
            var kernel32 = _moduleInspector.FindModule(game, "kernel32.dll");
            if (kernel32 is null || kernel32.BaseAddress <= 0)
                return Fail("No se pudo localizar kernel32.dll dentro de hl.exe.");

            var localKernel32 = NativeMethods.GetModuleHandle("kernel32.dll");
            var localLoadLibrary = NativeMethods.GetProcAddress(localKernel32, "LoadLibraryW");
            if (localKernel32 == IntPtr.Zero || localLoadLibrary == IntPtr.Zero)
                return Fail("No se pudo resolver LoadLibraryW.");

            var offset = localLoadLibrary.ToInt64() - localKernel32.ToInt64();
            var remoteLoadLibrary = new IntPtr(kernel32.BaseAddress + offset);

            var pathBytes = Encoding.Unicode.GetBytes(dllPath + "\0");
            remoteMemory = NativeMethods.VirtualAllocEx(
                process,
                IntPtr.Zero,
                new IntPtr(pathBytes.Length),
                NativeMethods.MEM_COMMIT | NativeMethods.MEM_RESERVE,
                NativeMethods.PAGE_READWRITE);

            if (remoteMemory == IntPtr.Zero)
                return Fail("No se pudo reservar memoria en hl.exe.");

            if (!NativeMethods.WriteProcessMemory(
                    process,
                    remoteMemory,
                    pathBytes,
                    new IntPtr(pathBytes.Length),
                    out var written) ||
                written.ToInt64() != pathBytes.Length)
            {
                return Fail("No se pudo escribir la ruta del módulo en hl.exe.");
            }

            thread = NativeMethods.CreateRemoteThread(
                process,
                IntPtr.Zero,
                0,
                remoteLoadLibrary,
                remoteMemory,
                0,
                IntPtr.Zero);

            if (thread == IntPtr.Zero)
                return Fail("CreateRemoteThread falló. El juego puede estar protegido o sin permisos.");

            var wait = NativeMethods.WaitForSingleObject(thread, 10_000);
            if (wait != 0)
                return Fail("La inyección no terminó a tiempo.");

            NativeMethods.GetExitCodeThread(thread, out var moduleHandle);
            if (moduleHandle == 0)
                return Fail("LoadLibraryW devolvió 0. El módulo no pudo cargarse en hl.exe.");

            ModuleSnapshot? loaded = null;
            for (var attempt = 0; attempt < 8 && loaded is null; attempt++)
            {
                loaded = _moduleInspector.FindModule(game, Path.GetFileName(dllPath));
                if (loaded is null) Thread.Sleep(150);
            }

            if (loaded is null)
            {
                return new InjectionResult
                {
                    Success = true,
                    Pid = game.Pid,
                    DllPath = dllPath,
                    RemoteModuleHandle = moduleHandle,
                    Message = "El módulo se cargó, pero todavía no aparece en la lista de módulos. Reintentando verificación."
                };
            }

            return new InjectionResult
            {
                Success = true,
                Pid = game.Pid,
                DllPath = dllPath,
                RemoteModuleHandle = loaded.BaseAddress,
                Message = "GHGClient.dll inyectado correctamente en hl.exe."
            };
        }
        catch (Exception ex)
        {
            AppLogger.Error("injection", "Error durante la inyección", ex);
            return Fail($"Error de inyección: {ex.Message}");
        }
        finally
        {
            if (thread != IntPtr.Zero) NativeMethods.CloseHandle(thread);
            if (remoteMemory != IntPtr.Zero)
                NativeMethods.VirtualFreeEx(process, remoteMemory, IntPtr.Zero, NativeMethods.MEM_RELEASE);
            NativeMethods.CloseHandle(process);
        }
    }

    private static InjectionResult Fail(string message) => new() { Success = false, Message = message };
}
