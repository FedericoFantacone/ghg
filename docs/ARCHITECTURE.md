# Arquitectura · GHG AntiCheat

## Vista general

```text
┌──────────────────────────┐        HTTPS         ┌──────────────────────────┐
│  GHG.AntiCheat.exe       │  reportes/heartbeat  │  Cloudflare Worker       │
│  WPF · .NET 8 · x86      │ ───────────────────► │  api.granhermanogaming  │
│                          │                      │                          │
│  ┌────────────────────┐  │ ◄─────────────────── │  D1  (clientes,         │
│  │ MonitoringService  │  │   manifiesto/version │      reportes, eventos) │
│  └─────────┬──────────┘  │                      │  R2  (ejecutable)        │
│            │             │                      └──────────────────────────┘
│  ┌─────────▼──────────┐  │
│  │ Detectores         │  │        ┌──────────────────────────┐
│  │ · GameDetector     │  │        │  Sitio (Cloudflare Pages)│
│  │ · ProcessScanner   │  │        │  ghg.liminal-code.com   │
│  │ · ModuleInspector  │  │        └──────────────────────────┘
│  │ · MemoryInspector  │  │
│  │ · FileIntegrity    │  │        ┌──────────────────────────┐
│  └─────────┬──────────┘  │        │  Servidor CS 1.6         │
│            │             │        │  plugin AMXX ghg_anticheat│
│  ┌─────────▼──────────┐  │        └──────────────────────────┘
│  │ SecurityEngine     │  │
│  └─────────┬──────────┘  │
│            │             │
│  ┌─────────▼──────────┐  │
│  │ Interfaz WPF + tray│  │
│  └────────────────────┘  │
└──────────────────────────┘
```

## Componentes

### Sitio web (`web/`)

HTML/CSS/JS sin framework. Se despliega como sitio estático. La sección de descarga consulta `GET /api/v1/version/latest`; si el backend no responde, usa `web/downloads/release.json`. El botón de descarga apunta al ejecutable local por defecto y el manifiesto puede sobrescribir la URL con la de R2.

### Cliente de escritorio (`anticheat/`)

Tres proyectos:

- **GHG.AntiCheat.Core** (`net8.0-windows`, x86): detección, clasificación, reportes y actualización. No depende de WPF.
- **GHG.AntiCheat** (WPF, x86): interfaz, bandeja del sistema, configuración y ciclo de vida.
- **GHG.AntiCheat.SelfTest** (consola, x86): pruebas ejecutables del núcleo.

El proceso completo se compila en **x86** porque `hl.exe` es de 32 bits y la inyección con `CreateRemoteThread` + `LoadLibraryW` exige la misma arquitectura. En Windows de 64 bits corre bajo WOW64.

### Backend (`backend/`)

Worker de Cloudflare con:

- **D1** para clientes, reportes, eventos, releases y baneos.
- **R2** para el ejecutable (Pages no acepta archivos de más de 25 MiB).
- **KV** no se usa en la versión actual; el manifiesto se lee de D1.
- Secretos `API_KEY` (clientes) y `ADMIN_KEY` (administración).

### Plugin de servidor (`server-plugin/`)

Plugin AMXX que pide al cliente una respuesta de presencia mediante `client_cmd(id, "alias")` y la evalúa con `client_command`. No sustituye al cliente de escritorio: sirve para avisar, exigir y expulsar jugadores que no lo tengan.

## Flujo de un escaneo

1. `MonitoringService.LoopAsync` arranca y ejecuta un escaneo profundo inicial.
2. `GameDetector.Detect` busca `hl.exe` (y alias), obtiene ruta y versión, y clasifica la instalación:
   - ruta dentro de `steamapps` o del directorio de Steam;
   - presencia de `steam_api.dll`, `steamclient.dll`, `Steam.dll` o `steam_appid.txt`;
   - en caso contrario, **No-Steam**.
3. `ProcessScanner` enumera procesos y aplica reglas de nombres conocidos (Cheat Engine, injectores, depuradores, etc.).
4. `ModuleInspector` recorre los módulos de `hl.exe` con Toolhelp32 y clasifica:
   - módulos del juego y del sistema → limpios;
   - overlays conocidos → limpios;
   - DLLs con nombres de cheat → sospechosas/detectadas;
   - DLLs externas sin firma o desde `Temp/Downloads/Desktop` → sospechosas.
5. `MemoryInspector` (solo en escaneo profundo):
   - hilos cuyo inicio no cae dentro de ningún módulo;
   - regiones `PAGE_EXECUTE_READWRITE` privadas;
   - comparación de secciones `.text` contra el archivo en disco cuando la base coincide con `ImageBase`.
6. `FileIntegrityService` calcula SHA-256 de `hl.exe`, `hw.dll`, `sw.dll`, `d3d.dll`, `client.dll`, `GameUI.dll`, `mp.dll` y `liblist.gam`; compara con el manifiesto embebido o con `baseline.json`, y detecta DLLs extra en `cstrike/cl_dlls` y `cstrike/dlls`.
7. `SecurityEngine` deduplica hallazgos, calcula el nivel global y el puntaje.
8. `MonitoringService` publica un `ScanSnapshot` a la interfaz, encola el reporte si cambió la firma de hallazgos (o cada 30 min si sigue CLEAN) y envía heartbeat cada 180 s (más un envío inmediato al abrir/cerrar CS). El backend omite reescribir `clients` si el heartbeat no cambió nada.
9. `UpdateService` consulta el manifiesto cada 6 h; si hay versión nueva, descarga, verifica SHA-256 y lanza un script de reemplazo.

## Puntaje

```text
score = 100 − (warnings × 6) − (suspicious × 18) − (detected × 40)
```

Luego se limita por nivel:

| Nivel | Rango de puntaje |
| --- | --- |
| `CLEAN` | 90–100 |
| `WARNING` | 70–89 |
| `SUSPICIOUS` | 36–69 |
| `DETECTED` | 0–35 |

Un solo hallazgo `DETECTED` alcanza para que el veredicto global sea `DETECTED`, aunque el puntaje no llegue a 0.

## Inyección nativa

`InjectionEngine` abre `hl.exe` con `PROCESS_CREATE_THREAD | PROCESS_VM_OPERATION | PROCESS_VM_WRITE`, escribe la ruta de `GHGClient.dll` y llama `CreateRemoteThread(LoadLibraryW)`.

`GHGClient.dll` (compilada con Zig, x86):

- no modifica el juego;
- crea un hilo que escribe `%LOCALAPPDATA%\GHGAntiCheat\data\native-heartbeat.txt` cada 30 s;
- exporta `GHG_GetVersion`, `GHG_IsLoaded`, `GHG_Ping` y `GHG_GameBase`.

`ModuleInspector` considera cargado el módulo si aparece `GHGClient.dll` entre los módulos de `hl.exe`. La inyección está desactivada por defecto para Steam (`allowSteamInjection: false`) por el riesgo de VAC.

La DLL se embebe en el ejecutable como recurso y `NativeBootstrap` la extrae a `%LOCALAPPDATA%\GHGAntiCheat\cache\native\` la primera vez. Así el instalador sigue siendo un único `.exe`.

## Persistencia local

```text
%LOCALAPPDATA%\GHGAntiCheat\
├─ logs\ghg-anticheat.log
├─ data\state.json
├─ data\baseline.json
├─ data\report-queue.json
├─ cache\native\GHGClient.dll
└─ updates\GHG-AntiCheat-<version>.exe
```

Los archivos se escriben con temporales y `File.Move(..., overwrite: true)` para evitar corrupción si el proceso se cierra a mitad de escritura.

## Concurrencia

- Un `SemaphoreSlim` de escaneo impide solapamientos.
- Un `SemaphoreSlim` separado serializa el envío de reportes.
- El bucle principal late cada segundo y decide si toca escanear, enviar heartbeat, vaciar la cola o buscar actualizaciones.
- La interfaz solo consume instantáneas; no ejecuta detección en el hilo de UI.

## Modelo de confianza y límites

- La atestación del plugin AMXX es **de presencia**, no criptográfica.
- Sin driver de kernel, un cheat puede ocultarse de Toolhelp32 y de las APIs de memoria.
- La integridad de archivos depende de una línea base creada en un estado limpio; si el primer escaneo ocurre con el juego ya modificado, esa modificación se toma como referencia.
- El cliente puede ser cerrado por el usuario; el servidor decide si eso implica expulsión.
- El backend valida y limita los datos, pero no puede demostrar que un cliente sea genuino sin una firma por instalación (mejora futura: clave pública embebida + firma de reportes).
