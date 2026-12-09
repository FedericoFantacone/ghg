/*
 * GHGClient.dll — módulo nativo de presencia para GHG AntiCheat.
 *
 * Se inyecta en hl.exe (32 bits) mediante LoadLibraryW. No modifica memoria
 * del juego ni altera el gameplay: únicamente confirma que el módulo sigue
 * cargado escribiendo un latido local que el cliente puede verificar.
 *
 * Compilar con Zig:
 *   zig cc -target x86-windows-gnu -shared -O2 -o GHGClient.dll ghg_client.c
 */

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdio.h>

#define GHG_VERSION "1.0.0"
#define HEARTBEAT_INTERVAL_MS 30000

static volatile LONG g_pings = 0;
static HMODULE g_self = NULL;

static void BuildHeartbeatPath(char *buffer, DWORD size)
{
    char localAppData[MAX_PATH];
    char root[MAX_PATH];
    DWORD length = GetEnvironmentVariableA("LOCALAPPDATA", localAppData, MAX_PATH);

    if (length == 0 || length >= MAX_PATH)
    {
        buffer[0] = '\0';
        return;
    }

    _snprintf(root, MAX_PATH, "%s\\GHGAntiCheat", localAppData);
    root[MAX_PATH - 1] = '\0';
    CreateDirectoryA(root, NULL);

    _snprintf(root, MAX_PATH, "%s\\GHGAntiCheat\\data", localAppData);
    root[MAX_PATH - 1] = '\0';
    CreateDirectoryA(root, NULL);

    _snprintf(buffer, size, "%s\\native-heartbeat.txt", root);
    buffer[size - 1] = '\0';
}

static void WriteHeartbeat(void)
{
    char path[MAX_PATH + 64];
    BuildHeartbeatPath(path, sizeof(path));
    if (path[0] == '\0') return;

    HANDLE file = CreateFileA(
        path,
        GENERIC_WRITE,
        FILE_SHARE_READ,
        NULL,
        CREATE_ALWAYS,
        FILE_ATTRIBUTE_NORMAL,
        NULL);

    if (file == INVALID_HANDLE_VALUE) return;

    char line[256];
    int length = _snprintf(
        line,
        sizeof(line),
        "ghg_client=1\r\nversion=%s\r\npid=%lu\r\ntick=%lu\r\ngame_base=0x%08lX\r\npings=%ld\r\n",
        GHG_VERSION,
        (unsigned long)GetCurrentProcessId(),
        (unsigned long)GetTickCount(),
        (unsigned long)(uintptr_t)GetModuleHandleA(NULL),
        (long)g_pings);

    if (length > 0)
    {
        DWORD written = 0;
        WriteFile(file, line, (DWORD)length, &written, NULL);
    }

    CloseHandle(file);
}

static DWORD WINAPI HeartbeatThread(LPVOID parameter)
{
    (void)parameter;

    for (;;)
    {
        WriteHeartbeat();
        Sleep(HEARTBEAT_INTERVAL_MS);
    }

    return 0;
}

BOOL WINAPI DllMain(HINSTANCE instance, DWORD reason, LPVOID reserved)
{
    (void)reserved;

    if (reason == DLL_PROCESS_ATTACH)
    {
        g_self = instance;
        DisableThreadLibraryCalls(instance);

        HANDLE thread = CreateThread(NULL, 0, HeartbeatThread, NULL, 0, NULL);
        if (thread != NULL) CloseHandle(thread);
    }

    return TRUE;
}

__declspec(dllexport) const char *__cdecl GHG_GetVersion(void)
{
    return GHG_VERSION;
}

__declspec(dllexport) int __cdecl GHG_IsLoaded(void)
{
    return g_self != NULL ? 1 : 0;
}

__declspec(dllexport) long __cdecl GHG_Ping(void)
{
    return InterlockedIncrement(&g_pings);
}

__declspec(dllexport) unsigned long __cdecl GHG_GameBase(void)
{
    return (unsigned long)(uintptr_t)GetModuleHandleA(NULL);
}
