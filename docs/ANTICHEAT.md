# GHG AntiCheat · Guía técnica y de uso

## Qué hace

GHG AntiCheat es un cliente de escritorio para Windows 10/11 que observa Counter-Strike 1.6 desde afuera y, opcionalmente, desde adentro mediante un módulo nativo. No modifica el gameplay ni otorga ventajas: recopila evidencia y la reporta al backend.

## Detecciones

| Módulo | Qué revisa | Ejemplos de hallazgo |
| --- | --- | --- |
| `GameDetector` | Procesos `hl.exe`, `cstrike.exe`, `cs.exe`, `counter-strike.exe`; ruta, PID, versión, empresa | `Steam` vs. `No-Steam` vs. `Unknown` |
| `ProcessScanner` | Nombres de procesos contra una lista de herramientas | Cheat Engine, ArtMoney, x64dbg, OllyDbg, Xenos, Extreme Injector, Frida, multihacks |
| `ModuleInspector` | DLLs cargadas en `hl.exe`; firma digital, ruta y nombre | DLL de cheat, DLL externa sin firma, módulo desde `Temp/Downloads/Desktop` |
| `MemoryInspector` | Hilos, regiones, debugger, breakpoints y secciones de código | Hilos sin respaldo, memoria privada ejecutable, PE mapeado a mano, `DR0-DR3` activos, `.text` modificado |
| `FileIntegrityService` | SHA-256 de archivos clave y DLLs extra | `hl.exe` modificado, archivo faltante, DLL no estándar en `cl_dlls` |
| `InjectionEngine` | Presencia de `GHGClient.dll` dentro del juego | Inyección exitosa, fallida, bloqueada por Steam |

### Reglas de memoria

- **Hilos sin respaldo:** la dirección de inicio no pertenece a ningún módulo cargado.
- **Memoria ejecutable privada:** regiones ejecutables sin archivo de respaldo.
- **Imagen PE inyectada:** una región privada ejecutable con cabecera `MZ`/`PE` (mapeo manual de un cheat).
- **Breakpoints de hardware:** los hilos de `hl.exe` tienen `DR0-DR3` activos (depuración/hooks por hardware).
- **Depurador adjunto:** `CheckRemoteDebuggerPresent` indica que otro proceso depura el juego.
- **Código parcheado:** comparación de `.text` de `hl.exe`, `client.dll`, `engine.dll` y demás módulos del juego contra el archivo en disco (incluye instalaciones Steam).
- **Proceso padre:** si `hl.exe` fue lanzado por un proceso desconocido fuera de Steam/la carpeta del juego, se marca WARNING.

### Reglas de archivos

Archivos de referencia:

```text
hl.exe
hw.dll
sw.dll
d3d.dll
cstrike/cl_dlls/client.dll
cstrike/cl_dlls/GameUI.dll
cstrike/dlls/mp.dll
cstrike/liblist.gam
```

DLLs permitidas en `cstrike/cl_dlls`: `client.dll`, `gameui.dll`.
DLLs permitidas en `cstrike/dlls`: `mp.dll`.

La línea base se guarda en `%LOCALAPPDATA%\GHGAntiCheat\data\baseline.json`. Se crea en el primer escaneo **limpio** si no existe un manifiesto embebido con hashes. En producción conviene generar un `integrity-manifest.json` con hashes de una instalación limpia y distribuirlo con el cliente.

## Niveles

| Nivel | Cuándo se asigna | Puntaje |
| --- | --- | --- |
| `CLEAN` | Sin hallazgos | 90–100 |
| `WARNING` | Herramienta de diagnóstico, DLL externa firmada, un hilo sin respaldo | 70–89 |
| `SUSPICIOUS` | Cheat Engine, injector, DLL sin firma, RWX, archivo modificado | 36–69 |
| `DETECTED` | DLL de cheat cargada dentro del juego o ruta de inyección | 0–35 |

## Instalación y uso

1. Descargar `GHG-AntiCheat.exe` desde el sitio.
2. Ejecutar. Windows puede pedir permisos de administrador; son necesarios para leer procesos de otros usuarios y para la inyección.
3. El cliente queda en la bandeja del sistema. Al cerrar la ventana se minimiza; para salir usá **Salir** en el menú de la bandeja.
4. Abrir CS 1.6. El cliente detecta `hl.exe` automáticamente.
5. Revisar **Panel general** para el estado, **Actividad** para eventos y **Ajustes** para configuración.

### Estados de conexión

| Estado | Significado |
| --- | --- |
| `Conectado` | El backend respondió al heartbeat |
| `Sin conexión` | No se pudo contactar al backend; los reportes se encolan |
| `Error` | El backend respondió con un error HTTP |
| `Desactivado` | Los reportes están apagados en Ajustes |

### Interpretación del panel

- **Seguridad:** veredicto global y puntaje.
- **Juego:** proceso, PID, instalación, versión y ruta.
- **Módulo GHG:** si `GHGClient.dll` está cargado.
- **Inyección:** inyectada, externa, esperando juego o fallida.
- **Reportes pendientes:** cantidad en cola local.
- **Última actualización:** versión disponible, si existe.

## Configuración

`anticheat/src/GHG.AntiCheat/appsettings.json`:

| Campo | Default | Descripción |
| --- | --- | --- |
| `clientVersion` | `1.0.0` | Versión reportada y comparada |
| `backendBaseUrl` | `https://api.ghg.liminal-code.com` | Base del Worker |
| `backendApiKey` | vacío | `API_KEY` del backend |
| `updateManifestUrl` | `.../api/v1/version/latest` | Manifiesto de actualización |
| `websiteUrl` | `https://ghg.liminal-code.com` | Sitio oficial |
| `discordUrl` | vacío | Enlace opcional |
| `scanIntervalSeconds` | `8` | Escaneo liviano |
| `deepScanIntervalSeconds` | `60` | Memoria + integridad |
| `heartbeatIntervalSeconds` | `30` | Latido al backend |
| `reportingEnabled` | `true` | Enviar reportes |
| `injectionEnabled` | `true` | Inyectar en No-Steam |
| `allowSteamInjection` | `false` | **No recomendado** en Steam |
| `startMinimized` | `false` | Iniciar en bandeja |
| `maxEvents` | `150` | Eventos en memoria |
| `nativeDllName` | `GHGClient.dll` | Nombre del módulo |

Los valores se validan con límites: escaneo 3–300 s, profundo 15–3600 s, heartbeat 10–600 s, eventos 20–1000.

## Datos y privacidad

Se recopilan:

- identificador de instalación aleatorio (`installId`);
- hash derivado de `MachineGuid` + `installId` (no se envía el GUID);
- usuario de Windows, versión de Windows, arquitectura y si el proceso está elevado;
- proceso, PID, ruta, versión e instalación del juego;
- hallazgos, eventos y estadísticas del escaneo;
- SteamID64 si la instalación es Steam.

No se recopilan capturas de pantalla, teclas, archivos personales ni el contenido de la memoria del juego. Las rutas se envían para diagnóstico.

Los datos se almacenan en D1 y el ejecutable en R2. El sitio no usa cookies de seguimiento.

## VAC y Steam

La inyección de DLL en un juego de Steam puede ser detectada por Valve Anti-Cheat y provocar un baneo permanente de la cuenta. Por eso:

- `allowSteamInjection` es `false` por defecto;
- en instalaciones Steam el cliente hace **monitoreo externo**;
- no se debe activar la inyección en Steam sin asumir el riesgo.

El plugin AMXX tampoco puede proteger una cuenta de Steam: solo verifica presencia en el servidor.

## Límites

- No hay driver de kernel; cheats que ocultan hilos o módulos pueden pasar.
- La heurística de nombres de módulos puede generar falsos positivos con DLLs legítimas poco comunes.
- La integridad de archivos es tan buena como la línea base inicial.
- La atestación del plugin es de presencia, no criptográfica.
- El cliente debe estar abierto; si se cierra, el servidor solo sabe que no respondió.
- La actualización automática requiere permisos de escritura en la carpeta del ejecutable.

## Problemas frecuentes

| Síntoma | Causa probable | Solución |
| --- | --- | --- |
| “Sin conexión” | Backend no desplegado, URL o clave incorrecta | Verificar `/api/v1/health` y `backendApiKey` |
| “Falta el módulo GHGClient.dll” | DLL no embebida o antivirus la bloqueó | Recompilar con `build-native.ps1`; revisar cuarentena |
| Inyección fallida | Juego elevado y cliente no, o arquitectura distinta | Ejecutar el cliente como administrador (x86) |
| No detecta el juego | `hl.exe` con otro nombre o ruta inaccesible | Ejecutar como administrador; revisar el proceso |
| Windows SmartScreen | Ejecutable sin firma comercial | Verificar SHA-256 publicado; firmar el binario en el futuro |
| `WARNING` con `MODULE_ACCESS_DENIED` | `hl.exe` corre elevado y el cliente no | Ejecutar GHG AntiCheat como administrador |
| Actualización no aplica | El `.exe` está en una carpeta protegida | Mover a una carpeta con permisos de escritura |

## Verificación de integridad del ejecutable

```powershell
Get-FileHash .\GHG-AntiCheat.exe -Algorithm SHA256
```

Comparar con el SHA-256 del sitio o del manifiesto. El cliente también verifica el hash de cada actualización antes de aplicarla.

## Compilar y probar

```powershell
cd anticheat
dotnet build GHG.AntiCheat.sln -c Release -p:Platform=x86
.\src\GHG.AntiCheat.SelfTest\bin\x86\Release\net8.0-windows\GHG.AntiCheat.SelfTest.exe
```

El autotest no requiere CS 1.6: simula una instalación para probar hashes y verifica el resto del núcleo contra el sistema real.
