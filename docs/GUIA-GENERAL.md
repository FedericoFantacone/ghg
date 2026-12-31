# Guía general · GHG AntiCheat y servidores

Esta guía explica cómo está armado el proyecto, qué hace cada componente y cómo se conectan entre sí. Está pensada para administrar, mantener y restaurar la comunidad sin tener que leer todo el código.

---

## 1. Qué es GHG

Gran Hermano Gaming es una comunidad argentina de Counter-Strike 1.6 con tres servidores MIX. El proyecto incluye:

- Un **sitio web** con servidores en vivo, historial de mixes, descarga y panel de detecciones.
- Un **cliente de escritorio** para Windows que analiza el juego y reporta al backend.
- Un **backend** en Cloudflare Workers + D1 + R2.
- **Plugins AMXX** para los servidores de juego.

---

## 2. Mapa de componentes

| Componente | Dónde vive | Responsabilidad |
| --- | --- | --- |
| Web pública | `web/` | Landing, servidores, historial, descarga, `/detectados` |
| Cliente | `anticheat/` | Análisis del juego, reportes, actualizador, bandeja |
| Backend | `backend/` | API, base D1, releases, reportes, Need, detecciones |
| Plugins | `server-plugin/` | Presencia, live players, Mix Log y Need |
| Backups | `backups/` | Copias de fuentes y binarios de plugins |

```text
Jugador ──► Cliente GHG ──► API Cloudflare ──► D1
   │                           ▲
   └──► Servidor CS 1.6 ──► Plugins AMXX ──┘
                              │
Web ◄── API ◄─────────────────┘
```

---

## 3. Flujo general

1. El jugador abre el cliente y el CS 1.6.
2. El cliente detecta el juego, analiza procesos, módulos, memoria, archivos y registro.
3. Envía un heartbeat y, si corresponde, un reporte al backend.
4. Los plugins del servidor reportan estado, jugadores y resultados de mixes.
5. La web lee la API y muestra todo en vivo.
6. Al terminar un mix, Mix Log guarda el resultado y abre el resumen en el juego.

### Ritmo de análisis del cliente

- Detección de apertura/cierre de CS: vigilante liviano cada 1 s; al abrir se dispara un escaneo profundo inmediato y al cerrar uno liviano inmediato.
- Escaneo liviano: cada 15 s con el juego abierto; cada 60 s si no hay juego.
- Escaneo profundo (memoria, integridad, drivers): cada 90 s.
- Ante un hallazgo nuevo de proceso o módulo, el siguiente escaneo se vuelve profundo de inmediato para confirmarlo.
- Escaneo de archivos/registro del PC: cada 30 min y solo cuando el juego está cerrado.
- La verificación de `config.cfg` no se reescribe si ya está presente.
- Si `config.cfg` está en modo lectura, el cliente lo quita temporalmente para escribir la verificación y lo restaura al cerrar.
- Los hashes de archivos se reutilizan si el tamaño y la fecha no cambiaron (rehash completo cada 5 min).
- Un `OPENGL32.dll` cargado desde la carpeta del juego se marca como proxy/hack OpenGL (patrón conocido de cheats CS 1.6), exista o no el archivo en disco.
- En GSClient 1.6 se reconocen como componentes propios (solo si la instalación se identifica como GSClient) `appcore.dll`, `apprun.dll`, `engine.dll`, `client_s.dll`, `video.dll`, `crashhandler.dll`, `tier0_d.dll`, `vstdlib_d.dll`, `libcurl.dll` y los codecs libav; se evitan avisos internos repetidos sin habilitar DLLs desconocidas ni el proxy OpenGL local.
- El thunk legacy `hw.dll`/`sw.dll` hacia `DDRAW.dll` (`DirectDrawCreate`) se ignora si es la única entrada IAT redirigida; es un falso positivo típico de overlays/wrappers. Si hay otros hooks IAT mezclados, se siguen reportando.
- El fragmento `esp` se busca solo como palabra delimitada: `esp.dll`/`my_esp.exe` se detectan, pero `mDNSResponder.exe` (Bonjour) no.
- `EasyAntiCheat_EOS.exe` / `EasyAntiCheat.exe` y sus drivers no se marcan como cheat (excepción por nombre exacto).
- Para no confundir la carga inicial de CS con un hook IAT, el escaneo profundo espera a que el juego tenga al menos 80 módulos cargados; el falso positivo `hw.dll -> OPENGL32.dll` con direcciones `0x0012Bxxx` durante el arranque quedó filtrado.
- Se ignora el IAT de `vgui.dll` hacia `Steam.dll` de los emuladores No-Steam (falso positivo conocido); el resto de hooks IAT se siguen reportando.
- Las instalaciones de CS/No-Steam en ubicaciones arbitrarias se detectan al iniciar (registro, historial de ejecución, bibliotecas Steam y recorrido acotado de carpetas comunes) para escribir el `setinfo` antes de abrir el juego.
- Si hay una versión nueva del anticheat y el estado sería CLEAN, el panel muestra **UPDATE REQUIRED** en ámbar con la versión disponible en lugar de CLEAN.
- Heartbeat del cliente cada 180 s (con envío inmediato al abrir/cerrar CS); el backend evita escrituras repetidas si no cambió nada y considera online una ventana de 240 s. Reportes CLEAN sin cambios cada 30 min; cambios de estado se reportan al instante.
- El panel **Usuarios online** muestra la versión activa de cada jugador en la columna `VERSIÓN`.
- El backend no guarda filas en `events` para reportes CLEAN (el payload completo queda en `reports`); en reportes con hallazgos guarda hasta 20 eventos no INFO. Así se mantiene el consumo de D1 muy por debajo del límite diario gratuito.

---

## 4. Sitio web

### 4.1 Servidores en vivo

Muestra:

- Estado de cada servidor.
- Mapa y score actual.
- Cantidad de jugadores y capacidad.
- Lista de conectados al desplegar la tarjeta.

Los datos vienen de `ghg_live_players` y se actualizan cada pocos segundos. La web refresca sola.

### 4.2 Historial de mixes

Muestra los últimos 5 vs 5:

- Servidor, mapa, fecha y duración.
- Score CT/TT y ganador.
- MVP por mejor KDA (`(kills + asistencias) / muertes`).
- Tabla CT/TT con K, A, D y K/D.
- Jugadores que abandonaron (Left).

Filtros disponibles:

- Todos.
- MIX 1, MIX 2 o MIX 3.
- Fecha puntual.
- **MIX DE HOY**.

El K/D se colorea:

- Verde desde 2.10.
- Blanco entre 1.00 y 2.09.
- Rojo debajo de 1.00.

La fila y las stats del MVP quedan en violeta.

### 4.3 Descarga

El botón siempre apunta al último release activo en D1/API. Muestra versión, tamaño y SHA-256. El actualizador del cliente usa el mismo manifiesto.

### 4.4 `/detectados`

Vista pública de solo lectura con los casos confirmados (`DETECTED`). Oculta máquina, install ID y ruta completa. El modo admin permite ver todo (incluidos los hallazgos internos), borrar entradas y ver la tabla de **Visitantes** de la web (IP, país/ciudad, página, referrer, navegador y totales de hoy/7 días).

---

## 5. Backend

Cloudflare Worker con D1 (SQLite) y R2 opcional para el ejecutable.

### 5.1 Endpoints principales

| Método | Ruta | Uso |
| --- | --- | --- |
| GET | `/api/v1/version/latest` | Último release |
| GET/HEAD | `/api/v1/download` | Descarga del cliente |
| GET | `/api/v1/servers` | Estado de servidores |
| POST | `/api/v1/servers/players` | Reporte de live players |
| POST | `/api/v1/need` | Pedido `/ghgneed` |
| GET | `/api/v1/need/poll` | Cola de Need |
| POST | `/api/v1/mixes` | Guardar mix |
| GET | `/api/v1/mixes` | Historial paginado/filtrado |
| GET | `/api/v1/mixes/:id/motd` | Tabla HTML para el MOTD |
| POST | `/api/v1/reports` | Reportes del cliente |
| POST | `/api/v1/heartbeat` | Presencia del cliente |
| GET | `/api/v1/detections` | Detecciones públicas |
| POST | `/api/v1/visit` | Registrar visita web |
| GET | `/api/v1/admin/visits` | Visitas web (admin) |
| GET | `/api/v1/online` | Usuarios online |
| GET | `/api/v1/admin/overview` | Resumen admin |
| GET | `/api/v1/admin/clients` | Clientes |
| GET | `/api/v1/admin/reports` | Reportes |
| GET/DELETE | `/api/v1/admin/detections` | Detecciones admin |
| POST | `/api/v1/admin/release` | Publicar release |

Los endpoints de escritura usan `X-GHG-Key`; los de admin usan `Bearer ADMIN_KEY`.

### 5.2 Tablas

| Tabla | Uso |
| --- | --- |
| `clients` | Estado/presencia del cliente |
| `reports` | Reportes crudos |
| `events` | Eventos de un reporte |
| `detections` | Detecciones públicas |
| `web_visits` | Visitas web (IP, país/ciudad, página, referrer, UA) |
| `server_status` | Estado de servidores |
| `mix_matches` | Cabecera de mixes |
| `mix_players` | Stats por jugador |
| `need_messages` | Cola `/ghgneed` |
| `releases` | Versiones publicadas |
| `banned_installs` | Instalaciones bloqueadas |

### 5.3 Reportes y detecciones

- El cliente envía un reporte con estado visible **CLEAN** o **DETECTED**; internamente los hallazgos conservan su severidad para el panel admin.
- El backend guarda el reporte y decide si genera una detección pública.
- Se registran detecciones de alta confianza: manual map, IAT hook, debugger, breakpoints de hardware, hilos sin respaldo confirmados, y procesos sospechosos.
- El parche de `.text` en memoria y los módulos conocidos del juego/No-Steam ya no generan detección.
- Las detecciones se deduplican por `install_id + finding_code` durante 6 horas.

### 5.4 Releases

`POST /api/v1/admin/release` activa una versión en D1. La web y el actualizador la toman automáticamente. El asset se sube a GitHub Releases; R2 es opcional.

---

## 6. Cliente de escritorio

Aplicación WPF x86 para Windows 10/11.

### 6.1 Detección

- **Procesos:** busca herramientas y nombres de cheats en todo el PC.
- **Módulos:** revisa DLLs cargadas en el juego, firmas y rutas externas.
- **Memoria:** hilos sin respaldo, regiones RWX, manual maps, IAT hooks, debugger y breakpoints.
- **Integridad:** SHA-256 de archivos del juego contra una línea base.
- **Configuración:** revisa archivos y ajustes del juego.
- **Todo el PC:** nombres de archivos/carpetas, registro de Windows y Prefetch cada 10 minutos.
- **Clasificación:** combina hallazgos en un nivel y un puntaje de 0 a 100.

### 6.2 Presencia y servidor

El cliente deja una marca de presencia mientras está abierto. El plugin del servidor la consulta y muestra si el jugador está **ON** u **OFF**. Si el cliente se cierra, se limpia la marca y se cierra el juego para evitar estados falsos.

Al abrir CS 1.6, la app avisa **GHG AntiCheat ON** con sonido y se minimiza. Si el CS se cierra sin cerrar la app, avisa que la sesión de protección terminó, muestra **RESTART REQUIRED** en rojo y pide reiniciar el anticheat.

### 6.3 Reportes

- Heartbeat periódico al backend.
- Reporte cuando hay hallazgos relevantes.
- Cola local si no hay conexión.
- Deduplicación y reintentos.

### 6.4 Actualizador

- Consulta el manifiesto cada 6 horas.
- Descarga el `.exe`, verifica SHA-256 y reemplaza la versión anterior.
- Borra el archivo `.old` después de actualizar; si queda bloqueado, lo limpia al iniciar.
- Limpia descargas viejas de `updates`.

### 6.5 Niveles

La UI del cliente y Usuarios online solo muestran dos estados:

| Nivel | Significado |
| --- | --- |
| `CLEAN` | Sin detecciones confirmadas |
| `DETECTED` | Inyección, cheat o modificación confirmada |

Los hallazgos internos `WARNING`/`SUSPICIOUS` no se muestran al jugador, pero se envían al backend y pueden verse en el panel admin. El panel público de `/detectados` solo muestra `DETECTED`.

---

## 7. Plugins AMXX

### 7.1 GHG AntiCheat · 1.0.1

- Verifica presencia del cliente.
- Muestra estado y lista de jugadores.
- Permite exigir el uso del cliente y expulsar a quien no verifica.
- Comandos: `/ghg`, `/anticheat`, `/obligar`.
- Cvars: `ghg_mode`, `ghg_enforce_nosteam`, `ghg_download_url`, `ghg_prefix`.

La verificación es de presencia, no criptográfica. El análisis real lo hace el cliente de escritorio.

### 7.2 GHG Live Players · 1.1.3

- Reporta estado del servidor, mapa, jugadores, capacidad y score.
- Parsea el score acumulado del hostname para no perderlo en el cambio de lado.
- Alimenta la sección de servidores en vivo de la web.

### 7.3 GHG Mix Log · 1.0.6

- Detecta inicio y fin de mix.
- Registra kills, asistencias, deaths, HS, Left y MVP.
- Guarda el resultado en el backend.
- Al terminar (16/17, 10-0, surrender) abre un MOTD con la tabla de resultados.
- También manda un aviso al chat con el resultado y la web.
- Comando de diagnóstico: `ghg_mix_status`.

### 7.4 GHG Need · 1.0.5

- Comando `/ghgneed`.
- Avisa a los otros dos servidores que faltan jugadores.
- Muestra el servidor de origen, repite el mensaje 3 veces y colorea el prefijo.
- Consulta la cola cada 5 segundos.
- Comando de prueba: `ghg_need_test`.

---

## 8. Datos y retención

- Se conservan los últimos **1.000 mixes**.
- Los mensajes de Need se borran a las 24 horas.
- Las detecciones se deduplican 6 horas.
- Los reportes crudos se guardan para auditoría.
- La web cachea mixes 15 segundos y estados en vivo pocos segundos.

---

## 9. Build y despliegue

### Web

```powershell
$stage = Join-Path $env:TEMP "ghg-pages-deploy"
robocopy web $stage /MIR /XF "GHG-AntiCheat.exe"
npx wrangler pages deploy $stage --project-name ghg
```

### Backend

```powershell
cd backend
node --check src/index.js
npx wrangler deploy
```

### Cliente

```powershell
dotnet publish anticheat\src\GHG.AntiCheat\GHG.AntiCheat.csproj `
  -c Release -p:Platform=x86 -r win-x86 --self-contained true `
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=None -p:DebugSymbols=false -o publish
```

Luego:

```powershell
.\scripts\release.ps1 -Version X.Y.Z -Exe .\anticheat\publish\GHG.AntiCheat.exe
```

### Plugins

Compilar el `.sma` con `amxxpc.exe`, subir el `.amxx` y cambiar de mapa o reiniciar.

---

## 10. Backups

Los plugins propios están respaldados en:

```text
backups/server-plugins/2026-12-08/
```

Incluye `.sma` y `.amxx` de AntiCheat, Live Players, Mix Log y Need, con versión, tamaño y SHA-256 en `MANIFEST.md`.

Para restaurar:

1. Copiar el `.amxx` a `cstrike/addons/amxmodx/plugins/`.
2. Verificar `plugins.ini`.
3. Cambiar de mapa o reiniciar.
4. Para recompilar, usar el `.sma` con las definiciones de build correspondientes.

No se incluyen paquetes con IP/API key embebidas ni plugins de terceros.

---

## 11. Privacidad y límites

- El cliente analiza el juego y el PC para detectar trampas; no está pensado para leer contenido personal.
- La web registra visitas (IP, país/ciudad, página, referrer) para estadísticas internas. Esa tabla se muestra solo en modo admin.
- La vista pública de detecciones oculta máquina, install ID y ruta completa.
- Sin driver de kernel no se detectan todas las técnicas; se prioriza evidencia de espacio de usuario.
- La verificación del plugin es de presencia: un cliente modificado podría simularla. El análisis real está en el cliente de escritorio.
- Ejecutar el cliente como administrador mejora la lectura de módulos y memoria.

---

## 12. Documentos relacionados

- `docs/PROJECT-STATE.md`: estado actual, versiones y cuidados.
- `docs/ARCHITECTURE.md`: diseño técnico.
- `docs/ANTICHEAT.md`: detecciones y configuración.
- `docs/API.md`: endpoints y ejemplos.
- `docs/DEPLOYMENT.md`: despliegue.
- `server-plugin/README.md`: instalación de plugins.
- `backups/README.md`: backups.
