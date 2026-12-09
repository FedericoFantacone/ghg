# Cliente · GHG AntiCheat

Aplicación WPF para Windows 10/11 que detecta Counter-Strike 1.6, analiza el proceso y reporta al backend.

## Requisitos

- Windows 10/11
- .NET 8 SDK
- PowerShell 5.1+ (scripts)
- Zig 0.14 (solo para recompilar `GHGClient.dll`)

El cliente se compila en **x86** para poder leer e inyectar en `hl.exe` de 32 bits.

## Compilar

```powershell
cd anticheat
dotnet build GHG.AntiCheat.sln -c Release -p:Platform=x86
```

Ejecutar:

```powershell
.\src\GHG.AntiCheat\bin\x86\Release\net8.0-windows\GHG.AntiCheat.exe
```

Autotest:

```powershell
.\src\GHG.AntiCheat.SelfTest\bin\x86\Release\net8.0-windows\GHG.AntiCheat.SelfTest.exe
```

## Publicar

```powershell
dotnet publish src\GHG.AntiCheat\GHG.AntiCheat.csproj `
  -c Release -p:Platform=x86 -r win-x86 --self-contained true `
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=None -p:DebugSymbols=false -o publish
```

El resultado es un único `.exe` de ~59 MB con el runtime incluido y `GHGClient.dll` embebida.

## Módulo nativo

Fuente: `native/ghg_client.c`.
Compilar:

```powershell
powershell -ExecutionPolicy Bypass -File .\build-native.ps1
```

Salida: `src/GHG.AntiCheat/native/GHGClient.dll` (x86).

La DLL no modifica el juego: escribe un latido cada 30 s en `%LOCALAPPDATA%\GHGAntiCheat\data\native-heartbeat.txt` y exporta funciones de diagnóstico. El cliente la extrae desde sus recursos a `cache/native/` la primera vez.

## Estructura

```text
anticheat/
├─ GHG.AntiCheat.sln
├─ build-native.ps1
├─ native/ghg_client.c
└─ src/
   ├─ GHG.AntiCheat.Core/
   │  ├─ Configuration/   AppSettings
   │  ├─ Infrastructure/  Rutas, logger, P/Invoke, bootstrap nativo
   │  ├─ Models/          GameInfo, Finding, ReportPayload, Snapshot
   │  └─ Services/        Detectores, motor, reportes, actualización
   ├─ GHG.AntiCheat/      WPF (XAML, ViewModel, tema, bandeja)
   └─ GHG.AntiCheat.SelfTest/
```

## Interfaz

- **Panel general:** veredicto, puntaje, métricas, juego, módulo GHG, inyección, eventos recientes y hallazgos.
- **Actividad:** historial de eventos, hallazgos y módulos sospechosos.
- **Ajustes:** backend, intervalos de escaneo, reportes, inyección, actualización, elevación y diagnóstico.

La ventana se puede cerrar a la bandeja; el menú de la bandeja permite restaurar, escanear, abrir actividad o salir.

## Configuración

`src/GHG.AntiCheat/appsettings.json`. Ver la tabla completa en [`../docs/ANTICHEAT.md`](../docs/ANTICHEAT.md).

Valores importantes:

```json
{
  "backendBaseUrl": "https://api.ghg.liminal-code.com",
  "backendApiKey": "",
  "injectionEnabled": true,
  "allowSteamInjection": false
}
```

## Datos locales

```text
%LOCALAPPDATA%\GHGAntiCheat\
├─ logs\ghg-anticheat.log
├─ data\state.json
├─ data\baseline.json
├─ data\report-queue.json
├─ cache\native\GHGClient.dll
└─ updates\
```

## Pruebas

El autotest no necesita CS 1.6. Verifica:

- proceso x86 y Windows;
- clasificación CLEAN/WARNING/SUSPICIOUS/DETECTED y deduplicación;
- creación de línea base, detección de archivo modificado/faltante y DLL extra;
- serialización camelCase del reporte;
- detección en vivo del juego y enumeración de procesos/módulos cuando corresponde.

## Advertencia

La inyección en Steam puede provocar un baneo de VAC. `allowSteamInjection` está en `false` por defecto. No lo actives en cuentas de Steam.

Ver también [`../docs/ARCHITECTURE.md`](../docs/ARCHITECTURE.md) y [`../docs/DEPLOYMENT.md`](../docs/DEPLOYMENT.md).
