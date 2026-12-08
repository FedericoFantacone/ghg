# GHG AntiCheat · Gran Hermano Gaming

Sitio web oficial, cliente de escritorio y backend de protección para los servidores de **Counter-Strike 1.6** de Gran Hermano Gaming.

> **Aviso:** este proyecto usa herramientas de terceros sobre Counter-Strike 1.6. Usalo únicamente en servidores propios y bajo tu responsabilidad. No está afiliado a Valve Corporation.

---

## Servidores

| Servidor | Modo | IP |
| --- | --- | --- |
| MIX 1 RECOIL | Retroceso real | `45.235.98.64:27015` |
| MIX 2 NO RECOIL | Sin retroceso | `45.235.99.18:27043` |
| MIX 3 NO RECOIL | Sin retroceso | `45.235.99.18:27016` |

---

## Componentes

| Carpeta | Descripción |
| --- | --- |
| `web/` | Landing page estática lista para Cloudflare Pages: servidores, características, descarga y FAQ. |
| `anticheat/` | Cliente WPF (.NET 8, x86) + núcleo de detección + módulo nativo `GHGClient.dll`. |
| `backend/` | Cloudflare Worker + D1 + R2: versiones, reportes, heartbeat, descarga y endpoints de administración. |
| `server-plugin/` | Plugins AMXX: AntiCheat, Live Players, Mix Log y Need. |
| `backups/` | Copias de fuentes y binarios de los plugins. |
| `docs/` | Arquitectura, API, despliegue, guía general y anticheat. |

---

## Inicio rápido

### 1. Sitio web

Es un sitio estático sin build:

```powershell
cd web
python -m http.server 8080
# Abrir http://localhost:8080
```

En producción se publica en Cloudflare Pages. El ejecutable **no** debe subirse a Pages (límite de 25 MiB por archivo): se aloja en R2 y se sirve con `GET /api/v1/download`.

### 2. Cliente de escritorio

Requisitos: Windows 10/11 y .NET 8 SDK.

```powershell
cd anticheat
dotnet build GHG.AntiCheat.sln -c Release -p:Platform=x86
dotnet run --project src\GHG.AntiCheat\GHG.AntiCheat.csproj -c Release -p:Platform=x86
```

Publicación portable de un solo archivo:

```powershell
dotnet publish src\GHG.AntiCheat\GHG.AntiCheat.csproj `
  -c Release -p:Platform=x86 -r win-x86 --self-contained true `
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=None -p:DebugSymbols=false -o publish
```

Resultado: `anticheat/publish/GHG.AntiCheat.exe` (~59 MB, sin instalador).

El módulo nativo se compila con Zig (solo si se modifica `native/ghg_client.c`):

```powershell
cd anticheat
powershell -ExecutionPolicy Bypass -File .\build-native.ps1
```

### 3. Backend

```powershell
cd backend
npm install
npx wrangler login
npx wrangler d1 create ghg-anticheat
# Copiar database_id en wrangler.toml
npx wrangler d1 execute ghg-anticheat --remote --file=schema.sql
npx wrangler secret put API_KEY
npx wrangler secret put ADMIN_KEY
npx wrangler r2 bucket create ghg-anticheat
npx wrangler r2 object put ghg-anticheat/GHG-AntiCheat.exe --file=..\web\downloads\GHG-AntiCheat.exe
npx wrangler deploy
```

Después, configurá la misma `API_KEY` en `anticheat/src/GHG.AntiCheat/appsettings.json` (`backendApiKey`) y volvé a publicar el cliente.

### 4. Plugin AMXX

Copiar `server-plugin/ghg_anticheat.amxx` a `cstrike/addons/amxmodx/plugins/` y agregarlo a `plugins.ini`.

```cfg
ghg_mode 2              // 0 desactivado · 1 obligatorio · 2 opcional
ghg_enforce_nosteam 0   // 1 para exigir también a No-Steam
ghg_download_url "https://ghg.liminal-code.com/#descargar"
```

Detalle completo en [`server-plugin/README.md`](server-plugin/README.md).

Plugins incluidos: **AntiCheat**, **Live Players**, **Mix Log** y **Need**. Las copias de seguridad de los `.sma` y `.amxx` están en [`backups/server-plugins/2026-12-08/`](backups/server-plugins/2026-12-08/).

---

## Cómo funciona

1. **Detección del juego:** busca `hl.exe`, obtiene PID, ruta, versión y distingue Steam de No-Steam.
2. **Procesos:** enumera procesos activos y los compara con una lista de herramientas conocidas.
3. **Módulos:** inspecciona las DLLs cargadas en `hl.exe`, firmas y rutas externas.
4. **Memoria:** detecta hilos sin respaldo y regiones privadas ejecutables (RWX).
5. **Integridad:** calcula SHA-256 de archivos clave y compara contra una línea base.
6. **Clasificación:** combina los hallazgos en un veredicto y un puntaje de 0 a 100.
7. **Reportes:** envía eventos al backend, con cola local si no hay conexión.
8. **Actualización:** consulta el manifiesto cada 6 horas y verifica el SHA-256 antes de aplicar.

| Nivel | Significado | Puntaje |
| --- | --- | --- |
| `CLEAN` | Sin anomalías | 90–100 |
| `WARNING` | Elementos para revisar | 70–89 |
| `SUSPICIOUS` | Indicadores de posible cheat | 36–69 |
| `DETECTED` | Modificación prohibida confirmada | 0–35 |

---

## Estructura

```text
GHG Anticheat/
├─ web/                     Landing page + assets + descarga local
├─ anticheat/
│  ├─ GHG.AntiCheat.sln
│  ├─ build-native.ps1
│  ├─ native/ghg_client.c
│  └─ src/
│     ├─ GHG.AntiCheat.Core/      Detección, reportes, actualización
│     ├─ GHG.AntiCheat/           Interfaz WPF + bandeja del sistema
│     └─ GHG.AntiCheat.SelfTest/  Pruebas del núcleo
├─ backend/                 Worker, esquema D1, configuración Wrangler
├─ server-plugin/           Plugin AMXX y binario compilado
└─ docs/                    Arquitectura, API, despliegue, anticheat
```

---

## Pruebas

```powershell
# Núcleo + autotest
cd anticheat
dotnet build GHG.AntiCheat.sln -c Release -p:Platform=x86
.\src\GHG.AntiCheat.SelfTest\bin\x86\Release\net8.0-windows\GHG.AntiCheat.SelfTest.exe

# Sintaxis del Worker
cd ..\backend
node --check src\index.js

# Sitio
cd ..\web
python -m http.server 8080
```

El autotest cubre entorno x86, motor de clasificación, integridad de archivos con una instalación simulada, serialización de reportes y lectura del sistema en vivo.

---

## Documentación

- [`docs/GUIA-GENERAL.md`](docs/GUIA-GENERAL.md) — **guía general: cómo funciona todo, componentes, flujos y backups.**
- [`docs/PROJECT-STATE.md`](docs/PROJECT-STATE.md) — **estado actual de producción, versiones, despliegue y cuidados. Empezar por acá.**
- [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) — diseño y flujo de datos.
- [`docs/API.md`](docs/API.md) — endpoints, autenticación y ejemplos.
- [`docs/DEPLOYMENT.md`](docs/DEPLOYMENT.md) — Cloudflare Pages, Worker, D1 y R2.
- [`docs/ANTICHEAT.md`](docs/ANTICHEAT.md) — detecciones, configuración, privacidad y límites.
- [`backend/README.md`](backend/README.md) — backend en detalle.
- [`server-plugin/README.md`](server-plugin/README.md) — instalación del plugin AMXX.

---

## Limitaciones conocidas

- La verificación del plugin AMXX es de **presencia**, no una atestación criptográfica: un cliente modificado podría simularla. El análisis real ocurre en el cliente de escritorio y se reporta al backend.
- Sin driver de kernel no es posible detectar todas las técnicas de cheat; el cliente prioriza evidencia externa y de espacio de usuario.
- La línea base de archivos se crea en el primer escaneo limpio. Una instalación ya modificada antes del primer uso puede quedar registrada como referencia.
- La detección de `hl.exe` se validó con una instalación real de Steam (proceso, PID, ruta, versión y SteamID). La lectura de módulos y memoria queda limitada si el juego corre elevado y el cliente no; ejecutá GHG AntiCheat como administrador para el análisis completo.
- `web/downloads/` contiene el ejecutable compilado y el manifiesto de respaldo. Está excluido de Cloudflare Pages mediante `web/.assetsignore`; para producción subilo a R2.

---

© Gran Hermano Gaming. Counter-Strike y Half-Life son marcas de Valve Corporation.
