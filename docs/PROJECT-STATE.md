# Estado del proyecto — GHG (Gran Hermano Gaming)

> **Documento maestro.** Actualizado el **2026-12-07**.
> Si otro documento del repo no coincide con este, vale este.
> `docs/DEPLOYMENT.md` y `docs/API.md` conservan procedimientos históricos (dominio viejo, R2); usar este como referencia de producción.

## 1. Resumen

GHG tiene cuatro partes:

1. **Web** estática en Cloudflare Pages.
2. **Backend** Cloudflare Worker + D1 (y R2 opcional para el .exe).
3. **Cliente de escritorio** WPF/.NET 8 para Windows (GHG AntiCheat).
4. **Plugins AMXX** para los servidores de Counter-Strike 1.6.

La web muestra servidores en vivo, últimos mixes 5 vs 5 y descarga del cliente. Los plugins reportan al backend por HTTP usando el puerto **8080**.

## 2. Producción

| Cosa | Valor |
| --- | --- |
| Web oficial | `https://granhermanogaming.com` |
| Web con www | `https://www.granhermanogaming.com` |
| API oficial | `https://api.granhermanogaming.com` |
| Alias viejo web | `https://ghg.liminal-code.com` |
| Alias viejo API | `https://api.ghg.liminal-code.com` |
| Pages project | `ghg` |
| Pages subdomain | `ghg-dxa.pages.dev` |
| Worker | `ghg-anticheat-api` |
| D1 database | `ghg-anticheat` |
| D1 database_id | `263dc7d3-b57e-41b9-92ef-c5848087d50b` |
| Cuenta Cloudflare | `11ea54674a9949aaa98035950303f323` |
| GitHub | `FedericoFantacone/ghg` |
| Release actual | `v1.0.47` |
| Cliente | `GHG.AntiCheat.exe` 1.0.47, 61.709.815 bytes |
| SHA-256 cliente 1.0.47 | `202E5B0DA9744737424AEDEFCF7CC1D772D0D02EC759BE5D62CFF7CC754A158B` |

- El dominio viejo **sigue activo** como alias. No retirarlo hasta actualizar app/plugins viejos.
- HTTP plano y el puerto **8080** funcionan en la zona nueva (`Always Use HTTPS` desactivado).
- El sitio usa la API nueva cuando el host es `granhermanogaming.com` o subdominio; si no, usa la API vieja. Ver `web/assets/js/main.js`.

## 3. Servidores

| Servidor | IP:puerto | Paquete |
| --- | --- | --- |
| MIX 1 · RECOIL | `45.235.98.64:27015` | `MIX 1` |
| MIX 2 · NO RECOIL | `45.235.99.18:27043` | `MIX 2` |
| MIX 3 · NO RECOIL | `45.235.99.18:27016` | `MIX 3` |

Los paquetes de plugins están en el Escritorio, fuera del repo:

```text
C:\Users\fede2\Desktop\GHG-Plugin-Servidores\
C:\Users\fede2\Desktop\GHG-Live-Players\
C:\Users\fede2\Desktop\GHG-Need\
C:\Users\fede2\Desktop\GHG-Mix-Log\
```

Cada paquete tiene una carpeta `MIX 1/2/3` con el `.amxx` que lleva la IP y la API key embebidas, y el `.sma` fuente en la raíz.

## 4. Estructura del repo

```text
anticheat/          Cliente WPF/.NET 8 + núcleo + SelfTest
backend/            Worker Cloudflare + wrangler.toml + schema.sql
web/                Landing estática para Pages
server-plugin/      Fuentes/compilados base de los plugins AMXX
scripts/            release.ps1 (publicación del .exe)
docs/               Documentación
```

## 5. Web

### 5.1 Secciones y navegación

Orden actual:

| # | Sección | id |
| --- | --- | --- |
| 01 | Servidores oficiales | `#servidores` |
| 02 | Historial / Últimos 5 vs 5 | `#mix` |
| 03 | Solo en GHG | `#solo-ghg` |
| 04 | Tecnología GHG (anticheat) | `#anticheat` |
| 05 | Descarga | `#descargar` |
| 06 | Preguntas | `#faq` |

El menú superior tiene: **Servidores · Mixes · Funciones · AntiCheat · Descargar · FAQ**. `Funciones` apunta a `#solo-ghg`.

### 5.2 Archivos clave

| Archivo | Uso |
| --- | --- |
| `web/index.html` | Landing principal, meta tags, secciones |
| `web/assets/css/styles.css` | Estilos base del sitio |
| `web/assets/css/only-ghg.css` | Sección Solo en GHG |
| `web/assets/css/mix-teams.css` | Recapitulación de mixes y paginación |
| `web/assets/js/main.js` | Servidores, mixes, paginación, descarga, menú |
| `web/downloads/release.json` | Fallback estático de release |

**Cache busting:** al cambiar CSS/JS, subir la versión del query. Valores actuales:

```text
assets/css/styles.css?v=20261214
assets/css/only-ghg.css?v=2
assets/css/mix-teams.css?v=4
assets/js/main.js?v=20261214d
```

### 5.3 Solo en GHG

Contiene:

- `/mira` destacado con preview de miras (cruz, punto, circular, colores).
- `/skins`, `/faca`, `/anticheat`, `/vender`.
- Granada corta y Marcas y alertas.

El kicker es **03 SOLO EN GHG**; está debajo de Historial. No mencionar plugins en el texto de servidores en vivo: el sitio dice que todo se actualiza en vivo.

### 5.4 Descarga del cliente

- El botón arranca apuntando a GitHub latest:

```text
https://github.com/FedericoFantacone/ghg/releases/latest/download/GHG-AntiCheat.exe
```

- La API `GET /api/v1/version/latest` devuelve el release activo de D1 y la web actualiza versión/tamaño/hash.
- `GET /api/v1/download` resuelve el release activo; si no hay, redirige a GitHub latest.
- `web/downloads/release.json` es genérico (`version: "latest"`, URL GitHub latest). No hace falta actualizarlo en cada release.
- El `.exe` de 61 MB **no se sube a Pages** (límite 25 MiB). `.assetsignore` lo excluye; por eso la ruta estática `/downloads/GHG-AntiCheat.exe` da 404 a propósito.

### 5.5 SEO, favicon y link preview

- `og:image` cuadrado: `assets/brand/og-image-square.jpg` (1024x1024, 52.316 bytes). WhatsApp/Telegram recortan a cuadrado; usar este.
- `twitter:image` ancho: `assets/brand/og-image.jpg` (1200x630, 79.281 bytes).
- Favicons: `favicon.svg`, `favicon-32.png`, `icon-192.png`, `apple-touch-icon.png`.
- Título actual del preview: `Gran Hermano Gaming · Counter Strike 1.6`.
- Descripción actual: `Servidores MIX, jugadores en tiempo real, GHG AntiCheat y sistema de trackeo de mapas con estadísticas.`
- Si WhatsApp/Telegram muestra un preview viejo, compartir con `?v=2`, `?v=3`, etc. para forzar el scrape.

### 5.6 Contacto

El footer muestra:

```text
CONTACTO
www.liminal-code.com
```

Sin mail y sin la leyenda “Mi página de estudio”. El link abre `https://www.liminal-code.com`.
Las páginas legales (`privacy.html`, `terms.html`) todavía usan mails `@ghg.liminal-code.com`; no se tocaron.

## 6. Backend / API / D1

### 6.1 Endpoints principales

| Método | Ruta | Auth | Uso |
| --- | --- | --- | --- |
| GET | `/api/v1/version/latest` | — | Release activo para la app/web |
| GET/HEAD | `/api/v1/download` | — | Descarga del cliente (302) |
| POST | `/api/v1/admin/release` | `Bearer ADMIN_KEY` | Publicar release |
| POST | `/api/v1/servers/players` | `X-GHG-Key` | Live players |
| GET | `/api/v1/servers` | — | Estado de servidores |
| POST | `/api/v1/need` | `X-GHG-Key` | Pedido `/ghgneed` |
| GET | `/api/v1/need/poll?server=IP:PUERTO` | `X-GHG-Key` | Mensajes pendientes del Need |
| POST | `/api/v1/mixes` | `X-GHG-Key` | Guardar mix |
| GET | `/api/v1/mixes?limit=10&offset=0` | — | Historial paginado |
| GET | `/api/v1/mixes?server=IP:PUERTO&date=YYYY-MM-DD` | — | Historial filtrado por servidor/fecha |
| GET | `/api/v1/mixes/:id/motd` | - | Tabla de resultados HTML para el MOTD |
| POST | `/api/v1/visit` | - | Registrar visita web |
| GET | `/api/v1/admin/visits` | `DETECTADOS_PASSWORD`/`ADMIN_KEY` | Visitas web (admin) |

### 6.2 Mixes: paginación y retención

- La API acepta `limit` (1–50) y `offset` (default 0).
- Filtros opcionales: `server=IP:PUERTO` y `date=YYYY-MM-DD` (fecha local de Argentina, UTC-3). El total y la paginación respetan los filtros.
- Devuelve: `mixes`, `count`, `total`, `limit`, `offset`, `page`, `totalPages`.
- La web pide **10 por página** (`MIX_PAGE_SIZE = 10`).
- El backend conserva los últimos **1.000 mixes**. La limpieza borra `mix_matches` y `mix_players` anteriores al corte.
- `mix_matches` tiene score, ganador, motivo, MVP y fecha. `mix_players` tiene nombre, steamid, equipo, K/A/D/HS, KD y `is_left`.
- El MVP se calcula con el mejor **KDA** (`(kills + asistencias) / muertes`) entre los jugadores CT/TT activos, no por kills. La API lo recalcula para todos los mixes y devuelve `mvpKd`; la web muestra `★ MVP nombre` al medio del encabezado de la tarjeta, entre el servidor y el mapa, y resalta la fila del jugador en violeta.

### 6.2.1 MOTD de resultados

- `GET /api/v1/mixes/:id/motd` devuelve una página HTML autocontenida (sin JS ni recursos externos) con la misma tabla del historial: score, ganador, MVP, CT/TT, K/A/D/K/D y Left.
- El plugin **Mix Log 1.0.6** la abre con `show_motd(0, ...)` al guardar el mix, después de las rondas 16/17, fulminado 10-0 o surrender.
- Si el servidor cambia de mapa inmediatamente, la ventana puede cerrarse; conviene dejar unos segundos antes del `changelevel`.

### 6.3 Score desde el hostname

Competitive_Maker reinicia el score del juego al cambiar de lado. El acumulado real está en el hostname:

```text
[TT 13 - 13 CT]
```

- El backend parsea el último bloque `[TT x - y CT]` y usa `scoreTT = x`, `scoreCT = y`.
- El parseo está en `parseHostnameScore()` y se aplica en `POST /api/v1/servers/players`.
- `ghg_live_players` también lo parsea al reportar.
- No usar el score del juego para el acumulado de la web.

### 6.4 Need

- `POST /api/v1/need` guarda el pedido para los otros dos servidores.
- `GET /api/v1/need/poll` devuelve líneas de texto plano y marca los mensajes como entregados.
- El mensaje del backend **no lleva** `^4`/`^1`: el plugin Need 1.0.5 separa el prefijo `[GHG-NEED] [MIX N - NOMBRE]` y lo imprime en verde con códigos literales en el formato de `client_print_color`; el resto va en color normal. Cada línea se muestra **3 veces seguidas** en el chat.
- Formato actual:

```text
[GHG-NEED] [MIX 2 - NO RECOIL] FALTAN 9 JUGADORES PARA EMPEZAR EL MIX (1/10) ENVIADO POR: "jugador"
```

- Los mensajes Need se limpian a las 24 h.

### 6.5 D1: tablas y migraciones

Tablas relevantes:

- `releases`
- `server_status`
- `need_messages`
- `mix_matches`
- `mix_players` (incluye `is_left INTEGER NOT NULL DEFAULT 0`)
- `detections`
- `web_visits` (visitas web: fecha, IP, país/ciudad, página, referrer, UA)
- `reports`, `installations`, `banned_installs` (cliente)

La columna `is_left` se agregó con:

```sql
ALTER TABLE mix_players ADD COLUMN is_left INTEGER NOT NULL DEFAULT 0;
```

`schema.sql` ya la incluye para instalaciones nuevas.

### 6.6 Caché y secretos

- `/api/v1/mixes` responde con `Cache-Control: public, max-age=15`.
- `/api/v1/version/latest` cachea 5 minutos.
- `API_KEY` y `ADMIN_KEY` están en Cloudflare Secrets. **No van al repo.**
- Las builds AMXX llevan la `API_KEY` embebida; no compartir los ZIP.

## 7. Plugins AMXX

### 7.1 Anticheat 1.0.1

- Binario nuevo: **7.082 bytes**.
- SHA-256: `E3C43FD55AFB34EAFD7DF746046CF30278FFCEA15904699946173B89C52872E2`.
- Compilado con AMXX **1.10.0.5490**.
- Cambio 1.0.1: al entrar un jugador, el aviso indica **Steam / No-Steam** y **Anticheat ON/OFF** para ambos. No se tocó la detección, el modo ni el kick.
- El `.sma` no compilaba porque faltaba `new Trie:g_tInfo;`; se agregó esa declaración. Es la única corrección de código además de los mensajes.
- La detección sigue usando `setinfo ghg 1` (lo escribe el cliente) + `get_user_info` + Trie.
- **Backup del binario original de 6.875 bytes** (hash `C3947A1E4FB3E34C136C9166AFDEBF23AB33F38D2355AA1C9FB9286F2E58FA72`) en `C:\Users\fede2\Desktop\tcagame_svc6794\cstrike\addons\amxmodx\plugins\ghg_anticheat.amxx`. No borrarlo.
- No tiene `plugin_cfg` ni registro en Pause Plugins; el plugin separado que se agregó se eliminó.
- Paquete: `C:\Users\fede2\Desktop\GHG-Plugin-Servidores\` (MIX 1/2/3).

### 7.2 Live Players 1.1.3

- Paquete: `C:\Users\fede2\Desktop\GHG PLUGINS\GHG-Live-Players\`.
- Cada MIX lleva IP y key embebidas. Incluye `.sma`.
- Parsea el acumulado `[TT x - y CT]` del hostname y lo reporta.
- Reporta al entrar/salir, cada 45 s y al terminar cada ronda.
- Tiene `plugin_cfg` para registrarse en Pause Plugins.
- **1.1.3:** recorre los slots directamente (`is_user_connected`) en lugar de `get_players()`, que en los servidores devolvía 0 jugadores y enviaba `players: []`; esto hacía que la web mostrara 0 jugadores. No fue causado por el límite de D1.
- Tamaños/hashes de referencia:

```text
MIX 1  7.427  E20DF7C27326F364246D0336994CE0F7366B280788F2C46E62013FA6DA8E8837
MIX 2  7.427  CDF3BE3EFE499CAEA6FC58505F4F8FEFEF23D4F4547246B7F6190629149F58E5
MIX 3  7.427  3D55E43F0624F1BC87F95705CE6AB32DD902A1533C0DDDA0C93DE3B3B99854A1
```

### 7.3 Need 1.0.5

- Paquete: `C:\Users\fede2\Desktop\GHG-Need\`.
- Comando `/ghgneed`; cuenta CT/TT/SPEC y avisa a los otros servidores.
- Tiene `plugin_cfg` para Pause Plugins.
- 1.0.5: muestra el servidor de origen (`[MIX N - NOMBRE]`), repite el aviso 3 veces y colorea en verde `[GHG-NEED]` + servidor. El backend sigue mandando texto plano.
- Los `.amxx` de cada MIX llevan IP/key embebidas.

### 7.4 Mix Log 1.0.6

- Paquete: `C:\Users\fede2\Desktop\GHG-Mix-Log\`.
- Compilado con AMXX 1.10.0.5490 (formato compatible con 1.9).
- Tamaños/hashes de referencia:

```text
MIX 1  13.502  C660C47F5E66015F2D2C133B8FBDC531030B77F3A7D83928A9CC56731A9EC1D7
MIX 2  13.503  4C107A9909BCFD849CED9DADEB2D69EDC8560776E2E882BEB919118A0775686B
MIX 3  13.505  2EA6A42F70862201ED7715CE230F8DA3982C7544FAF7EF2E34662F458772242C
```

Comportamiento:

- **Inicio:** hostname con `[TT ... - ... CT]` y `amx_statsx_mix = 1`.
- **Score:** usa el acumulado del hostname, no el score de la mitad.
- **Fin normal:** 16 con el rival en 14 o menos.
- **Overtime:** si van 15-15, gana el primero en llegar a **17**. No cierra 16-15.
- **Fulminado:** 10-0 si `cmaker_liquidated_enable` está activo.
- **Restart/cambio de lado:** espera y no corta el mix.
- **Jugadores:** incluye CT/TT de las últimas rondas; los SPEC no aparecen.
- **Left:** solo cuenta si el jugador estuvo al menos **2 rondas en CT/TT** y después abandonó. Al desconectarse guarda stats y espera **60 segundos**. Si vuelve dentro de 1 minuto, no se marca. Un jugador que entra y sale como **SPEC** no cuenta como Left.
- **Retry:** no duplica si vuelve dentro del minuto.
- **Pause Plugins:** tiene `plugin_cfg`.
- **MOTD de resultados:** al guardar el mix, abre en todos los jugadores la tabla del historial (`GET /api/v1/mixes/:id/motd`). Si el mapa cambia muy rápido, la ventana puede cerrarse.
- **Aviso en chat:** además del MOTD, manda `Resultado (16-12) ESTADISTICAS DISPONIBLES EN: WWW.GRANHERMANOGAMING.COM` con la URL en verde.
- **Carga:** después de subir el `.amxx`, cambiar de mapa o reiniciar. Verificar `GHG Mix Log 1.0.6 running` en `amx_plugins`.

Regla resumida:

```text
Normal: 16 (rival <= 14)
15-15: 17
10-0: fulminado si el cvar está activo
```

## 7.5 Cliente de escritorio: No-Steam y falsos positivos

El cliente no debe marcar como cheat la simple presencia de archivos del cliente No-Steam.

Reglas actuales (cliente **1.0.20**, publicado el 2026-12-08):

- **Steam / No-Steam:** se decide por la ruta del ejecutable. Si está dentro de `Steam/steamapps` o del root de Steam, es Steam; si no, es No-Steam. No se usan `steam_api.dll`/`steamclient.dll` como indicador porque los packs No-Steam también los incluyen.
- **Módulos del juego:** los nombres conocidos de Steam/No-Steam (`client.dll`, `filesystem_proxy.dll`, `next_engine_mini.dll`, `next_lib.dll`, `nitro_api2.dll`, `client_mini.dll`, `particleman.dll`, `icudt.dll`, `avcodec-53.dll`, `avformat-53.dll`, `avutil-51.dll`, `serverbrowser.dll`, `libcef.dll`, etc.) se consideran componentes (`Clean`). Una DLL desconocida dentro de la carpeta del juego queda en `Warning`; si el nombre coincide con una firma de cheat, `Detected`.
- **GSClient 1.6:** es un cliente No-Steam basado en el launcher `hl.exe` de Valve con motor/DLLs propias (`appcore.dll`, `apprun.dll`, `client_s.dll`, `engine.dll`, `video.dll`, `crashhandler.dll`, `tier0_d.dll`, `vstdlib_d.dll`, `libcurl.dll` y codecs libav). Si la carpeta se identifica como GSClient, esas DLLs se consideran componentes legítimos (`Clean`) y dejan de generar avisos internos; las DLLs desconocidas y el `OPENGL32.dll` local siguen revisándose. La inyección nativa de `GHGClient.dll` y el `setinfo` en `cstrike/config.cfg` funcionan en GSClient 1.6 (verificado en reportes reales).
- **Módulos externos:** solo se aceptan si están firmados por un editor confiable (Microsoft, Valve, Discord, NVIDIA, AMD, Intel, OBS, Overwolf, RTSS/MSI, antivirus conocidos) o son un overlay conocido con firma/ruta válida. Cualquier otra DLL externa, firmada o no, queda `Suspicious`: es una inyección.
- **Archivos faltantes:** un módulo sin ruta o cuyo archivo ya no existe queda `Suspicious`.
- **IAT hooks:** se recorre la IAT de `hl.exe`, `client.dll`, `engine.dll`, `hw.dll`, etc. Si una importación apunta fuera de los módulos cargados (memoria privada o manual map), `Suspicious`.
- **Parches de código:** se compara el `.text` en memoria contra el archivo en disco. Si cambia, queda como **INFO** (diagnóstico, no detección). Los módulos conocidos del juego/No-Steam (`gameui.dll`, `vgui2.dll`, `cstrike.exe`, `next_*`, `nitro_api*`, etc.) se ignoran para no marcar parches legítimos del cliente No-Steam.
- **Manual map / threads:** se mantienen las imágenes PE en memoria privada, regiones RWX de imagen, hilos sin módulo de respaldo (confirmados en dos escaneos), debugger y breakpoints de hardware.
- **Memoria ejecutable privada aislada:** no se marca por sí sola para no confundir el JIT/CEF del cliente No-Steam; se marca cuando tiene un PE, está asociada a un hilo o a un IAT hook.
- **Permisos:** si no es administrador, la app muestra un aviso inmediato en el panel general con botón para reiniciar elevado. No cuenta como hallazgo ni como detección.
- **Integridad:** la línea base se puede crear aunque haya warnings; así no queda el warning “Sin referencia de integridad”.
- **Todo el PC:** cada 10 minutos (configurable con `pcCheatScanIntervalMinutes`) busca solo marcas fuertes de cheats en nombres de archivos y carpetas de todas las unidades fijas, en claves de registro de instalación/ejecución (Uninstall, RecentDocs, MuiCache, Compatibility Assistant, UserAssist, BAM, Services) y en Prefetch. Los hallazgos incluyen la fecha de modificación/ejecución. No escanea contenido de archivos.

Build publicado:

```text
anticheat/publish-next/GHG.AntiCheat.exe
versión 1.0.47.0
61.709.815 bytes
SHA-256 202E5B0DA9744737424AEDEFCF7CC1D772D0D02EC759BE5D62CFF7CC754A158B
```

Publicado en GitHub (`v1.0.47`) y activo en D1/API. El botón de descarga y el updater ya entregan la versión actual.

Al salir, el cliente cierra **cualquier** proceso de CS 1.6 (`hl`, `cstrike`, `cs`, `counter-strike`), no solo el `hl.exe` de Steam. Para `cs` exige una ruta que parezca una instalación de CS, así no mata procesos homónimos.

**Setinfo en No-Steam:** la app guarda una lista de configs recordadas (no una sola), escanea `X:\games` al iniciar y escribe `setinfo "ghg" "1"` en **todas** las instalaciones que encuentre antes de que se abra el juego. Esto corrige el caso de alternar Steam/No-Steam: antes recordaba solo la última ruta y el No-Steam arrancaba sin la setinfo (el servidor lo mostraba OFF).

**Limpieza 1.0.11:** la setinfo se borra al cerrar el CS, al cerrar el anticheat (que cierra el CS), al apagar/cerrar sesión de Windows, y al iniciar la app después de un cierre forzado o corte de luz. Si el CS ya estaba abierto al iniciar la app, no se escribe (llega tarde) y se limpia. Al cerrar solo el CS, la próxima partida requiere reiniciar el anticheat para volver a armarla.

Interfaz 1.0.9: fondo `#08090B`, recuadros oscuros (`#0B0D10`, `#0E1014`, `#12151A`), bordes neutros `#23262C`/`#34383F` y violeta `#8B5CF6` como acento. El recuadro principal usa borde neutro; el **separador largo de la sidebar** es violeta (`#3A2460`). Quedan recuadros violetas (`#4C2E7A`) en la tarjeta de marca, la tarjeta de versión y el aviso de actualización. Tarjetas, paneles, badges y navegación con esquinas **rectas**; solo los botones de acción conservan 3 px de redondeo. Cuando hay una versión nueva, el **Panel general** muestra un aviso con botón **Actualizar ahora** (y progreso de descarga), sin necesidad de entrar a Ajustes.

Interfaz 1.0.16: iconos de navegación/acciones con **Segoe MDL2 Assets** y ancho fijo para que queden alineados; se eliminó el `CLEAN` chico duplicado (queda solo el grande). `CLEAN` y `Conectado` vuelven a **verde**; el puntaje sigue violeta. El estado `Protección activa` del card ANTICHEAT queda violeta con su punto; se quitó el punto del card inferior de `Protección activa` (queda solo el de ANTICHEAT). Las líneas/badges `INFO` de actividad y la notificación de conexión quedan en violeta/neutro.

Interfaz 1.0.17: la ventana usa una **imagen de fondo** con el mismo estilo de la web: degradado muy oscuro (`#08090C` → `#050609`), brillo radial violeta arriba a la derecha y abajo a la izquierda, grilla de 80 px enmascarada hacia arriba y líneas diagonales violeta/finas. Los paneles siguen sólidos y oscuros, pero el fondo se ve en los márgenes y separaciones; el título y el borde exterior son transparentes para dejar pasar la imagen.

`anticheat/publish` puede quedar bloqueado si la app está abierta; este build se generó en `anticheat/publish-next`.

### 7.6 Firmas de cheats CS 1.6

`CheatSignatures` centraliza los nombres para módulos cargados, archivos y procesos:

- **Marcas fuertes:** AimWarik, Aimware, Dopamine, EVOL, HPP v4, HPP v6, Oxware, Interium, ExLoader, GuidedHacking, OGC, HvH.
- **Fragmentos:** cheat, hack, aimbot, wallhack, triggerbot, multihack, bhop, esp, inject, xenos, sxe, ghost, visuals, chams, glow, neverlose, gamesense, fatality, onetap, pandora, legendware, nixware, memesense, weave, skeet, ev0lve, interwebz, primordial, spirthack, otcv3, backtrack, antiaim, resolver, nightware, phantom, predator, vape, sensation, cheatloader, cscheat.
- Se revisan **módulos** cargados, **procesos** en ejecución y archivos `.dll`/`.exe`/`.asi` en la raíz del juego y `cstrike` (`FILE_CHEAT_NAME`).
- Las marcas fuertes generan `Detected`; los fragmentos genéricos, `Suspicious`. `revolver.dll` y `evolution.dll` no matchean con `evol` (se compara como token).

### 7.7 Vista /detectados (pública + modo admin)

- Tabla D1 `detections` (`report_id` único): fecha, install, machine hash, SteamID, jugador, juego/ruta, versión, status, score, hallazgo principal, `findings_json`, país.
- `POST /api/v1/reports` guarda una detección cuando el reporte es `DETECTED`, tiene un hallazgo de alta confianza (`MEM_MANUAL_MAP`, `MEM_IAT_HOOK`, `MEM_DEBUGGER`, `MEM_HW_BREAKPOINT`, `MEM_UNBACKED_THREAD` suspicious) o incluye un proceso `PROC_*` con nivel Warning/Suspicious. Los procesos de Windows firmados por Microsoft (MigHost, ScreenClippingHost, etc.) se ignoran. `MEM_CODE_PATCH` ya no se registra.
- **Visibilidad:** el panel público `/detectados` solo lista `DETECTED`. El modo admin ve también `WARNING`/`SUSPICIOUS` para revisión. La UI del cliente y Usuarios online solo muestran `CLEAN`/`DETECTED`.
- Detección de procesos **activada por defecto** en el cliente: revisa los procesos abiertos por nombre de cheat/injector/herramienta y los reporta. El propio `GHG-AntiCheat` se excluye.
- Deduplicación: una misma detección (`install_id` + `finding_code`) no se repite dentro de **6 horas**.
- `GET /api/v1/detections` es **público de solo lectura** y devuelve los datos sin `machine_hash`, `install_id` ni `game_path`.
- `GET /api/v1/admin/detections` y `DELETE /api/v1/admin/detections/:id` aceptan la contraseña del panel (`DETECTADOS_PASSWORD`, secret de Cloudflare) o `ADMIN_KEY`.
- Web: `https://granhermanogaming.com/detectados`. Es pública de solo lectura: jugador, SteamID, hallazgo, score, juego y país. El botón **Modo admin** pide la **contraseña de administrador**, la guarda solo en `sessionStorage`, muestra máquina/install/ruta completa y permite borrar. `noindex`, sin link público; la contraseña no se expone en la página.
- La contraseña del panel se carga con `wrangler secret put DETECTADOS_PASSWORD` y **no va al repo**. Cambiarla con el mismo comando.

### 7.7.1 Analítica web

- `POST /api/v1/visit` registra una visita (fecha, IP, país/ciudad, página, referrer, UA). No requiere auth y nunca rompe la página si falla.
- La web incluye `assets/js/visit.js` en la home, legales y 404; usa `sessionStorage` para no duplicar la misma página en la sesión.
- `GET /api/v1/admin/visits` (misma contraseña del panel) devuelve las últimas visitas y un resumen: hoy, únicos hoy, 7 días, únicos 7d y top páginas.
- El modo admin de `/detectados` muestra la tabla **Visitantes** con fecha, IP, país/ciudad, página, referrer y navegador. La vista pública no la muestra.
- Retención: 180 días. La IP solo se muestra en modo admin.
- El nombre se toma del payload (`playerName`, cuando esté) o del `JOIN` con `clients.player_name` (heartbeat).
- Migración: `backend/migrations/0002_detections.sql`; también está en `schema.sql`.

## 8. Release del .exe

- Cliente actual: 1.0.47; `appsettings.json` apunta a `https://api.granhermanogaming.com`.
- Manifiesto del updater: `GET /api/v1/version/latest`.
- Release en GitHub: `v1.0.47` con asset `GHG-AntiCheat.exe` (61.709.815 bytes).
- Script de publicación: `scripts/release.ps1`.
- Guía corta: `docs/RELEASE.md`.
- **Importante:** el `.exe` de release se compila con la `backendApiKey` real en `appsettings.json` (sin commitearla) y después se revierte el archivo. Sin esa clave, `/reports` y `/heartbeat` devuelven **401** y el panel no recibe datos.
- Flujo:

```powershell
$env:GITHUB_TOKEN = "..."
$env:GHG_ADMIN_KEY = "..."

.\scripts\release.ps1 `
  -Version 1.0.47 `
  -Exe .\anticheat\publish\GHG.AntiCheat.exe `
  -Notes "Correcciones"
```

El script calcula SHA-256/tamaño, crea/crea el release en GitHub, sube el asset y llama a `POST /api/v1/admin/release`. La web y el updater toman la versión nueva solos.

## 9. Build de plugins AMXX

- Compilador: **AMXX 1.9.0.5294** (`amxxpc.exe`). La copia usada estaba en:

```text
C:\Users\fede2\AppData\Local\Temp\opencode\amxx19\extracted\addons\amxmodx\scripting\
```

- Ese path es temporal; si no existe, descargar AMXX 1.9.0.5294.
- Para una build por servidor, copiar el `.sma` e inyectar después de `#include <sockets>`:

```pawn
#define GHG_SERVER_ADDRESS "45.235.99.18:27016"
#define GHG_API_KEY "LA_KEY"
```

- Compilar base y variantes, copiar:
  - base al repo `server-plugin/.../plugin.amxx`;
  - variantes a `GHG-.../MIX 1/2/3/`;
  - `.sma` al paquete.
- No commitear la API key. Las builds de los servidores la llevan embebida.
- Después de subir un `.amxx`, **cambiar de mapa o reiniciar**; si no, sigue cargado el anterior.

## 10. Despliegue

### 10.1 Worker

```powershell
cd backend
node --check src/index.js
npx wrangler deploy
```

### 10.2 Web (Pages)

Pages no acepta el `.exe` de 61 MB (límite 25 MiB). Usar staging:

```powershell
$stage = Join-Path $env:TEMP "ghg-pages-deploy"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
robocopy web $stage /MIR /XF "GHG-AntiCheat.exe"
npx wrangler pages deploy $stage --project-name ghg
```

### 10.3 D1

```powershell
cd backend
npx wrangler d1 execute ghg-anticheat --remote --command "SELECT ...;"
```

Para migraciones:

```powershell
npx wrangler d1 execute ghg-anticheat --remote --command "ALTER TABLE mix_players ADD COLUMN is_left INTEGER NOT NULL DEFAULT 0;"
```

### 10.4 Verificación rápida

```powershell
# API
curl.exe -s https://api.granhermanogaming.com/api/v1/version/latest

# Descarga
curl.exe -I https://api.granhermanogaming.com/api/v1/download

# Mixes paginados
curl.exe -s "https://api.granhermanogaming.com/api/v1/mixes?limit=10&offset=0"
```

## 11. Límites y almacenamiento

- D1 **Free**: 500 MB por base, 5 GB por cuenta; 5M filas leídas/día y 100k escritas/día (referencia de plan).
- D1 **Paid**: 10 GB por base, 1 TB por cuenta.
- Al 2026-12-07 la base entera pesaba **455 kB** con 2 mixes.
- Cada mix son aproximadamente **3–5 KB** (1 partida + 10–20 jugadores).
- Con retención 1.000 mixes se usan unos **3–5 MB**; muy lejos del límite.
- Recomendación segura: **1.000–10.000 mixes** según el plan. Para mostrar más viejos haría falta paginación ya implementada y, si se quiere, filtros.

## 12. Correcciones manuales de mixes

Los mixes viejos se pueden corregir por D1. **Primero SELECT, después UPDATE/DELETE.**

Ejemplos:

```sql
-- Ver jugadores de un mix
SELECT id, name, team, kills, deaths, assists, is_left
FROM mix_players WHERE match_id = 5 ORDER BY team, kills DESC;

-- Sacar jugadores sobrantes (dejar solo los ids elegidos)
DELETE FROM mix_players
WHERE match_id = 5 AND id NOT IN (61,57,68,60,58,64,66,63,71,62);

-- Marcar un jugador como Left
UPDATE mix_players SET is_left = 1 WHERE match_id = 5 AND name = 'Negrit0';

-- Corregir score/ganador
UPDATE mix_matches
SET score_ct = 16, score_tt = 7, winner = 'CT', end_reason = 'normal'
WHERE id = 5;
```

- La API cachea los mixes 15 s; refrescar la web después.
- Los mixes jugados antes de 1.0.4 pueden tener Left 0-0 (spec que entró/salió); la web los oculta y se pueden limpiar por SQL.
- No borrar `mix_matches` sin borrar también `mix_players` del mismo `match_id`.

## 13. Cosas que NO tocar

1. **Anticheat**: no tocar la detección ON. Si se recompila, partir del `.sma` con `new Trie:g_tInfo;`; el binario original de 6.875 queda como backup. No agregar `plugin_cfg`.
2. **Dominio viejo**: no retirar `ghg.liminal-code.com` / `api.ghg.liminal-code.com` hasta actualizar todo.
3. **Pages**: no subir el `.exe` de 61 MB; usar staging y excluirlo.
4. **Claves**: no commitear `API_KEY`, `ADMIN_KEY`, tokens de GitHub ni el `.txt` de llaves.
5. **Plugins en caliente**: subir el `.amxx` no alcanza; cambiar de mapa/reiniciar.
6. **Score**: no usar el score del juego en el cambio de lado; usar el acumulado del hostname.
7. **Need**: no meter códigos `^4`/`^1` en el texto que llega del backend y se pasa como `%s`; se ven crudos. El color va en el formato literal del plugin (Need 1.0.5).
8. **Mixes viejos**: no asumir que tienen Left/últimas rondas; fueron grabados con 1.0.2 o anterior.
9. **Cache de previews**: WhatsApp/Telegram cachean; usar `?v=N` para forzar.
10. **Docs viejas**: `DEPLOYMENT.md`/`API.md` son históricas; este documento manda.

## 14. Checklist de salida

- [ ] `GET /api/v1/version/latest` devuelve la versión esperada.
- [ ] `GET /api/v1/download` redirige al asset correcto.
- [ ] La web carga en `https://granhermanogaming.com`.
- [ ] El botón de descarga baja el último release.
- [ ] `/detectados` es público de solo lectura y el modo admin pide la contraseña para ver todo/borrar.
- [ ] `/api/v1/servers` muestra los 3 servidores y el score acumulado.
- [ ] `/api/v1/mixes?limit=10&offset=0` devuelve `totalPages`.
- [ ] La tarjeta de mix muestra CT/TT, stats y Left (si hay).
- [ ] El MVP aparece como `★ MVP nombre` entre servidor y mapa, y su fila/stats se ven violeta.
- [ ] K/D: verde desde 2.10, rojo debajo de 1.00, blanco en el medio.
- [ ] Historial filtrable por Todos/MIX 1/MIX 2/MIX 3, fecha y MIX DE HOY.
- [ ] La app busca marcas fuertes de cheats en todo el PC (archivos, registro y Prefetch) y muestra la fecha del hallazgo.
- [ ] En los servidores: `GHG Live Players 1.1.3`, `GHG Need 1.0.5`, `GHG Mix Log 1.0.6`.
- [ ] Al terminar un mix (16/17/10-0/surrender) se abre el MOTD de resultados en todos los jugadores.
- [ ] El anticheat 1.0.1 está cargado y muestra Steam/No-Steam + ON/OFF en el aviso de ingreso.
- [ ] `/ghgneed` muestra el servidor de origen, se repite 3 veces y el prefijo se ve en verde.
- [ ] Si se publicó un `.exe`: GitHub release + D1 + hash/tamaño correctos.

## 15. Changelog reciente

- Migración a `granhermanogaming.com` (web/API) manteniendo aliases viejos.
- App 1.0.47 publicada en GitHub y activa en D1/API; botón de descarga siempre al último release.
- Anticheat 1.0.1: aviso de ingreso con Steam/No-Steam + Anticheat ON/OFF; se agregó `new Trie:g_tInfo;` al `.sma` (faltaba y por eso no compilaba). Detección sin cambios. El binario original de 6.875 queda como backup.
- Live Players 1.1.3: recorre los slots directamente para enviar la lista de jugadores; corrige el `players: []` que dejaba la web en 0 jugadores.
- Need 1.0.4: `/ghgneed` con CT/TT/SPEC; mensaje entre servidores ahora texto plano (fix backend).
- Need 1.0.5: incluye el servidor de origen, repite el aviso 3 veces y colorea el prefijo en verde.
- Mix Log 1.0.3 / 1.0.4 / 1.0.5 / 1.0.6:
  - Overtime a 17 después de 15-15.
  - Score desde hostname; no se corta en el cambio de lado.
  - Solo CT/TT de las últimas rondas; SPEC fuera.
  - Left con 60 s de gracia para retry.
  - `is_left` en D1 y backend.
  - 1.0.4: Left solo si jugó al menos 2 rondas en CT/TT; spec que entra/sale no cuenta. La web oculta Left 0-0.
  - 1.0.5: al guardar el mix abre un MOTD con la tabla de resultados (`GET /api/v1/mixes/:id/motd`).
- Web:
  - Sección **Solo en GHG** (03) debajo de Historial, con acceso **Funciones** en el menú.
  - Mixes en columnas CT/TT con stats; el MVP se muestra como `★ MVP nombre` al medio del encabezado (entre servidor y mapa); su fila y sus stats (K/A/D/K/D) son los únicos violeta. El resto del K/D va verde desde 2.10, rojo debajo de 1.00 (rojo apagado) y blanco en el medio.
  - Vista `/detectados` pública de solo lectura (sin máquina/install/ruta) y modo admin con `ADMIN_KEY` para ver todo y borrar; `noindex` y sin link público.
  - MVP por mejor KDA, con comparación por KDA y desempate por kills/asistencias/menos muertes.
  - Tipografía: los títulos de sección (01–06, Anticheat, Descarga y FAQ) usan **Inter** en sentence case; se dejó de usar Barlow Condensed en mayúsculas ahí. El hero y los números grandes conservan el estilo condensed.
  - Paginación de 10 tarjetas; retención 1.000 mixes.
  - Historial con filtros: **Todos / MIX 1 / MIX 2 / MIX 3**, selector de **fecha** y botón **MIX DE HOY**. Los filtros se combinan y reinician la paginación.
  - Nuevo preview cuadrado y favicons. Favicon corregido: “GHG” completo y centrado, sin recorte, con `.ico` y PNG actualizados.
  - Contacto del footer: `www.liminal-code.com`.
  - Descarga con fallback a GitHub latest.
- Limpieza manual de mixes viejos (mirage, dust2, inferno) para dejarlos 5 vs 5 y corregir scores.
- Cliente 1.0.2 (publicado): deja de marcar DLLs del cliente No-Steam, módulos firmados, memoria privada normal y código parcheado como cheat; mantiene la detección de inyección real (hilos sin respaldo, PE manual, RWX, debugger, breakpoints de hardware). Los hilos sin respaldo ahora deben persistir en dos escaneos para marcar SUSPICIOUS; un pico transitorio de Steam no alerta.
- Cliente 1.0.3: iconos GHG centrados en header, sidebar y tarjeta de versión, icono de aplicación nuevo y bordes reducidos. Sin cambios en la detección.
- Cliente 1.0.4: paleta neutra igual a la web, paneles planos sin degradé violeta, esquinas rectas en tarjetas y navegación, y redondeo de 3 px solo en los botones de acción.
- Cliente 1.0.5: recuadros más oscuros y aviso de actualización en el Panel general con botón **Actualizar ahora** y progreso de descarga. Sin cambios en la detección.
- Cliente 1.0.6: líneas y recuadros violetas en el Panel general, la tarjeta de marca de la sidebar y la tarjeta de versión, más separador violeta, siguiendo el estilo de la web.
- Cliente 1.0.7: quita las líneas violetas del recuadro principal y del separador; mantiene los recuadros violetas de marca, versión y aviso de actualización.
- Cliente 1.0.8: restaura la línea violeta larga que separa la sidebar del contenido. El recuadro principal sigue neutro.
- Cliente 1.0.9: al salir cierra cualquier cliente de CS 1.6 (`hl`, `cstrike`, `cs`, `counter-strike`), no solo el `hl.exe` de Steam. Probado con un `cstrike.exe` simulado.
- Cliente 1.0.10: recuerda varias rutas de config y escribe la setinfo en todas las instalaciones (Steam + No-Steam) al iniciar, con escaneo de `X:\games`. Corrige el OFF del No-Steam al alternar instalaciones.
- Cliente 1.0.11: borra la setinfo al cerrar el CS, al cerrar el anticheat, al apagar Windows y al iniciar tras un cierre forzado/corte. Si el CS ya estaba abierto al iniciar la app, no escribe para esa sesión.
- Cliente 1.0.12: detección reforzada de inyección: política estricta de módulos externos, IAT hooks hacia memoria sin módulo, parches de `.text` en `hl/client/engine`, módulos sin archivo de respaldo, overlays validados por firma/ruta y nombres de cheats/injectors ampliados.
- Cliente 1.0.13: firmas de CS 1.6 (AimWarik, Aimware, Dopamine, EVOL, HPP v4/v6, Oxware, Interium, ExLoader, GuidedHacking, OGC, HvH) para DLL/EXE y archivos en la carpeta del juego. Se agregó la vista `/detectados` con la tabla `detections` y el endpoint admin.
- Cliente 1.0.14: detección de procesos abiertos activada por defecto; los `PROC_*` sospechosos se cargan en `/detectados` y se deduplican 6 h. Se excluye el propio GHG AntiCheat.
- Cliente 1.0.15: iconos MDL2 alineados, `CLEAN` duplicado eliminado, verde reducido (CLEAN/puntaje/estados/actividad en violeta) y banner de conexión neutro con acento violeta.
- Cliente 1.0.16: `CLEAN` y `Conectado` vuelven a verde; se quita el punto del card inferior de `Protección activa` y queda solo el de ANTICHEAT. Puntaje y actividad siguen violeta.
- Cliente 1.0.17: fondo de ventana con el estilo de la web (degradado oscuro, brillo violeta, grilla y diagonales); paneles siguen sólidos y oscuros.
- Cliente 1.0.18: se quita la línea violeta diagonal que cruzaba el fondo; se mantienen degradado, brillo violeta, grilla y diagonales finas claras.
- Cliente 1.0.19: No-Steam sin falsos positivos. Se permiten `client_mini.dll`, `particleman.dll`, `icudt.dll`, `avcodec/avformat/avutil-53/51`, `serverbrowser.dll` y componentes NextClient. El aviso de parche en memoria queda solo para `hl.exe`, `client.dll` y `engine.dll`.
- Cliente 1.0.20: la instalación Steam/No-Steam se decide por la **ruta**: si el ejecutable no está dentro de `Steam/steamapps`, es No-Steam. Los packs No-Steam que traen `steam_api.dll` ya no se marcan como Steam ni muestran SteamID64 falso.
- Cliente 1.0.21: ignora procesos de Windows firmados por Microsoft (`mighost.exe`, `ScreenClippingHost.exe`, etc.) que contenían el fragmento `ghost`. El parche de `.text` en memoria pasa a **INFO** y deja de registrarse en `/detectados`; solo quedan las detecciones de alta confianza.
- Cliente 1.0.22: búsqueda de marcas fuertes de cheats en **todo el PC**: nombres de archivos (`.exe/.dll/.asi/.sys/.zip/.rar/.7z/.msi`), carpetas, registro de Windows (uninstall, RecentDocs, MuiCache, Compatibility Assistant, UserAssist, BAM, servicios) y Prefetch. Solo AimWarik, Aimware, Dopamine, EVOL, HPP v4/v6, Oxware, Interium, ExLoader, GuidedHacking, OGCheat/OGC y HVH; sin fragmentos genéricos.
- Cliente 1.0.23: en la búsqueda por carpetas solo se usan marcas inequívocas (AimWarik, Aimware, Oxware, Interium, ExLoader, GuidedHacking, OGCheat, HPP v4/v6). Dopamine/EVOL/HPP/OGC/HVH se siguen buscando en archivos, registro y Prefetch, pero no como nombre de carpeta para evitar falsos positivos.
- Cliente 1.0.24: el actualizador borra `GHG-AntiCheat.exe.old` después de actualizar y la app lo limpia al iniciar si quedó bloqueado. También elimina descargas viejas de la carpeta `updates`.
- Cliente 1.0.25: la UI del cliente y Usuarios online solo muestran **CLEAN** o **DETECTED**; se eliminaron WARNING/SUSPICIOUS de la vista. Las inyecciones confirmadas y nombres de cheats se elevan a DETECTED. El aviso de administrador aparece al abrir la app, los textos de CS cerrado son explícitos, la ventana baja a 1080×700 y Usuarios online explica que hay que abrir CS 1.6. El panel público de detectados solo muestra DETECTED; el admin sigue viendo todo.
- Cliente 1.0.26: ventana 1180×660 con scrollbar fina y oscura. Al abrir CS suena una notificación “GHG AntiCheat ON” y la app se minimiza. Si se cierra CS sin cerrar la app, avisa con sonido y muestra un banner persistente para reiniciar el anticheat.
- Cliente 1.0.27: corrige el crash de arranque de 1.0.26 (estilo ScrollBar duplicado en `Theme.xaml`). Mantiene la ventana 1180×660, la scrollbar con hover violeta, la notificación ON con sonido/minimizado y el aviso de sesión finalizada.
- Cliente 1.0.28: si se cerró CS, el estado grande muestra **RESTART REQUIRED** en rojo en lugar de CLEAN. Se quitó el contador de hallazgos del panel principal y el sonido de ON usa el tono suave de Windows en vez del sonido de alerta.
- Cliente 1.0.29: la tarjeta antes llamada BACKEND ahora dice **ESTADO: Online**.
- Cliente 1.0.30: el bloque de estado vuelve a alinearse arriba en la tarjeta y CLEAN queda más cerca del puntaje de seguridad, sin el espacio sobrante anterior.
- Cliente 1.0.31: corrige falsos positivos. Los componentes de antivirus conocidos dentro de Program Files (AVG `ashook.dll`, Avast, ESET, etc.) se consideran limpios si están firmados. El fragmento `ghost` ya no coincide dentro de `messaginghost`, por lo que `WCChromeNativeMessagingHost` deja de marcarse. Los módulos firmados por editores desconocidos quedan como advertencia interna, no como DETECTED.
- Cliente 1.0.32: corrige el falso positivo de IAT con OpenGL (`hw.dll` -> `OPENGL32.dll`). Antes de reportar un hook, se consulta la región de memoria: si la dirección pertenece a una imagen cargada (MEM_IMAGE), se ignora. Solo se reportan destinos en memoria privada.
- Cliente 1.0.33: corrige el falso positivo de `rsDNSResolver.exe` (ReasonLabs DNS). Los fragmentos `resolver`, `phantom` y `predator` ahora solo coinciden como palabra completa, no dentro de otro nombre. Se limpiaron de D1 las detecciones históricas falsas (AVG, OpenGL, DDRAW, resolver) y se corrigieron los reportes/clientes afectados a CLEAN.
- Cliente 1.0.34: reduce el consumo. `config.cfg` no se reescribe si la verificación ya está, los hashes se cachean por tamaño/fecha, el escaneo de memoria tiene un tope de 1,5 s, el escaneo de PC corre cada 30 min y solo sin juego, y el latido de la DLL nativa pasa de 5 s a 30 s.
- Cliente 1.0.35: mantiene el bajo consumo y refuerza la seguridad en partida. Escaneo liviano cada 15 s con juego abierto (60 s inactivo), escaneo profundo cada 90 s y **escaneo profundo inmediato ante cualquier hallazgo nuevo** de proceso o módulo. Rehash completo de integridad cada 5 min; entre medio se usa el hash si tamaño y fecha no cambiaron. En pruebas: ~1,8 % de CPU con el juego abierto.
- Backend (2026-12-10): filtra en la ingesta los falsos positivos que aún envían clientes viejos. Los módulos firmados dentro de carpetas de antivirus (`Program Files`/`ProgramData`), el IAT de OpenGL/DDRAW en clientes anteriores a 1.0.32 y `rsDNSResolver` en clientes anteriores a 1.0.33 se ignoran: el reporte queda CLEAN y no se crea detección. Se eliminó la detección falsa de `aswhook.dll` (AVG) reportada por un cliente 1.0.30.
- Cliente 1.0.36: si `config.cfg` está en modo lectura, se quita el atributo temporalmente para escribir la verificación y se restaura automáticamente al cerrar el anticheat o al cerrar CS.
- Cliente 1.0.37: vigilante liviano con Toolhelp que revisa cada 1 s si el proceso del juego apareció o desapareció. Al abrir CS dispara un escaneo profundo inmediato (aviso ON + minimizado en ~1-2 s); al cerrarlo dispara un escaneo liviano inmediato y muestra RESTART REQUIRED sin esperar al intervalo normal.
- Cliente 1.0.38: un `OPENGL32.dll` cargado desde la carpeta del juego ahora se marca **Detected** aunque el archivo siga existiendo (antes, si estaba en la lista de módulos conocidos, podía pasar como limpio y solo se detectaba si faltaba en disco). Es el patrón del hack OpenGL para CS 1.6 (panzerGL/OpenGL wrapper: `opengl32.dll` + `oglconf.cfg` en la raíz del juego). También se agregó `cs.exe` a los ejecutables reconocidos para evitar el WARNING adicional `MODULE_csexe` en clientes No-Steam.
- Cliente 1.0.39: ignora el IAT de `vgui.dll` hacia `Steam.dll` en clientes No-Steam (131 stubs de un emulador Steam en memoria privada). Era un falso positivo de `MEM_IAT_HOOK`; solo se ignoran las entradas de `vgui.dll -> Steam.dll`, no otros hooks. Backend filtra también ese patrón para clientes viejos y se eliminó la detección falsa #13/reporte 1814, corrigiendo el reporte a CLEAN.
- Cliente 1.0.40: descubre instalaciones de CS/No-Steam en ubicaciones arbitrarias al iniciar (candidatos comunes ampliados, registro de Valve/desinstalación, historial de ejecución MuiCache/AppCompat, bibliotecas de Steam, y recorrido acotado de Desktop/Descargas/Documentos/Program Files/discos) y escribe el `setinfo` antes de que el juego abra, para que el servidor muestre ON. Si hay una actualización disponible y el estado sería CLEAN, el estado grande muestra **UPDATE REQUIRED** en ámbar con "Actualización necesaria · nueva versión vX disponible" y el botón Actualizar ahora; si hay DETECTED o RESTART REQUIRED, esos tienen prioridad. La comprobación de actualizaciones en segundo plano pasa de 6 h a 1 h.
- Cliente 1.0.41: excepción puntual **solo** para el proceso `EasyCheatDetector` (nombre exacto, con o sin `.exe`) que contiene "cheat" y se marcaba por el fragmento genérico. Backend filtra también ese patrón para clientes viejos; se eliminó la detección falsa #14 (reporte 6178) y se corrigieron sus reportes/cliente a CLEAN. Otros nombres con "cheat" siguen detectándose.
- Cliente 1.0.42: compatibilidad con GSClient 1.6. Se detecta la variante GSClient por AppCore/AppRun/client_s/engine y se reconocen sus DLLs propias (appcore, apprun, engine, client_s, video, crashhandler, tier0_d, vstdlib_d, libcurl y codecs libav) como componentes legítimos sin avisos internos. Se amplían las rutas GSClient en el puente del servidor (`setinfo`). La inyección nativa de `GHGClient.dll` y el `setinfo` ya funcionaban en GSClient 1.6 (confirmado en reportes prod); no se requirió cambiar el inyector.
- Cliente 1.0.43 + backend: reduce el consumo de `rows_written` de D1. El cliente manda heartbeat cada 180 s (antes 60 s) con envío inmediato al abrir/cerrar CS para conservar la presencia; los reportes CLEAN sin cambios pasan a cada 30 min (antes 5 min). El backend omite guardar eventos de reportes CLEAN y solo guarda hasta 20 eventos no INFO en reportes con hallazgos (el payload completo sigue en `reports`), evita el UPSERT de `clients` si el heartbeat no cambió nada y el último registro es reciente, y amplía la ventana online a 240 s. No se tocó `web_visits`.
- Cliente 1.0.44: ignora el thunk legacy `hw.dll`/`sw.dll` -> `DDRAW.dll` (`DirectDrawCreate`) como falso positivo de overlays/wrappers; solo lo ignora si todas las entradas IAT reportadas son de ese tipo. Backend aplica el mismo filtro. Se eliminó la detección falsa #15 (Legolas, reporte 8214, cliente 1.0.37): era una sola entrada IAT transitoria que desapareció 15 s después con el mismo PID y no volvió a aparecer tras actualizar a 1.0.43.
- Cliente 1.0.45: el fragmento `esp` ahora solo coincide como palabra delimitada (`esp.dll`, `my_esp.exe`), no dentro de `mDNSResponder` (Bonjour) ni `responder`. Backend filtra también `mDNSResponder.exe` de `Program Files\Bonjour` en clientes viejos. Se eliminó la detección falsa #16 (MOKOZINHO, reporte 8368) y se corrigió el reporte/cliente a CLEAN.
- Cliente 1.0.46: el panel **Usuarios online** muestra la versión activa de cada jugador en una columna `VERSIÓN` (`v1.0.46`, `v1.0.44`, etc.). `/api/v1/online` incluye `clientVersion` leído de `clients.client_version`.
- Cliente 1.0.47: `EasyAntiCheat.exe`, `EasyAntiCheat_EOS.exe` y sus drivers `EasyAntiCheat*.sys` se ignoran por nombre exacto (son anticheats legítimos, no cheats). Se evita el falso positivo de IAT `hw.dll -> OPENGL32.dll` (45 entradas con direcciones `0x0012Bxxx`) durante el arranque temprano de CS: el escaneo profundo espera a que el proceso cargue al menos 80 módulos (el juego cargado tiene ~140) y `MemoryInspector` no revisa IAT con menos de 80 módulos. Backend filtra ambos casos en clientes viejos; se limpiaron las detecciones falsas #17, #19, #20 y #21 y sus reportes/clientes quedaron CLEAN.

## 16. Documentos relacionados

- [`docs/RELEASE.md`](RELEASE.md) — publicación del `.exe`.
- [`docs/ANTICHEAT.md`](ANTICHEAT.md) — detecciones y privacidad.
- [`docs/ARCHITECTURE.md`](ARCHITECTURE.md) — diseño general.
- [`docs/DEPLOYMENT.md`](DEPLOYMENT.md) — procedimientos históricos; puede estar desactualizado.
- [`docs/API.md`](API.md) — API histórica; revisar este documento para endpoints vigentes.
- `server-plugin/*/README.md` — notas de cada plugin (algunas con encoding viejo).
