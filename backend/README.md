# Backend · GHG AntiCheat

Cloudflare Worker que recibe reportes y heartbeats, publica versiones y sirve el ejecutable desde R2.

## Estructura

```text
backend/
├─ src/index.js                Worker (router, validación, D1, R2)
├─ server-status-bridge.cjs    Puente UDP → Worker para el estado de los servers
├─ schema.sql                  Tablas D1 y release inicial
├─ wrangler.toml               Bindings D1/R2 y variables
└─ package.json                Scripts de Wrangler
```

## Estado en vivo de los servidores

Cloudflare Workers no soporta UDP, y los servidores CS 1.6 solo responden consultas A2S por UDP. El script `server-status-bridge.cjs` corre en una máquina con Node.js (una PC o uno de los servidores) y publica el estado en el Worker:

```powershell
$env:API_KEY="la-misma-api-key-del-worker"
$env:INTERVAL=30000
node server-status-bridge.cjs
```

Variables: `API_URL` (default `https://api.ghg.liminal-code.com`), `API_KEY` (requerida), `INTERVAL` y `TIMEOUT` en milisegundos.

La web consulta `GET /api/v1/servers` cada 30 segundos y muestra jugadores y mapa en cada tarjeta. Si el puente no corre, la web muestra `—`.

## Usuarios online

La app envía `playerName` en cada heartbeat y el Worker lo guarda en `clients.player_name`. `GET /api/v1/online` devuelve solo los clientes con **CS abierto** (`game_found = 1`) y heartbeat en los últimos 90 segundos.

Si tu base D1 ya existía antes de esta función, agregá la columna una vez:

```powershell
npx wrangler d1 execute ghg-anticheat --remote --command="ALTER TABLE clients ADD COLUMN player_name TEXT"
```

## Puesta en marcha

```powershell
npm install
npx wrangler login

npx wrangler d1 create ghg-anticheat
# Pegar database_id en wrangler.toml

npx wrangler d1 execute ghg-anticheat --local --file=schema.sql
npx wrangler d1 execute ghg-anticheat --remote --file=schema.sql

npx wrangler secret put API_KEY
npx wrangler secret put ADMIN_KEY

npx wrangler r2 bucket create ghg-anticheat
npx wrangler r2 object put ghg-anticheat/GHG-AntiCheat.exe `
  --file=..\web\downloads\GHG-AntiCheat.exe

npx wrangler deploy
```

Ver [`../docs/DEPLOYMENT.md`](../docs/DEPLOYMENT.md) para el paso a paso completo y [`../docs/API.md`](../docs/API.md) para el contrato de endpoints.

## Desarrollo local

```powershell
npm run dev
npm run db:local
```

Wrangler levanta el Worker en `http://localhost:8787`. Para probar reportes:

```powershell
curl -X POST http://localhost:8787/api/v1/reports `
  -H "Content-Type: application/json" `
  -H "X-GHG-Key: test" `
  --data "@report.json"
```

Con `wrangler dev`, definí `API_KEY`/`ADMIN_KEY` en un archivo `.dev.vars` (no lo commitees):

```text
API_KEY=test
ADMIN_KEY=admin-test
```

## Endpoints

| Método | Ruta | Auth |
| --- | --- | --- |
| `GET` | `/api/v1/health` | — |
| `GET` | `/api/v1/version/latest` | — |
| `GET`/`HEAD` | `/api/v1/download` | — |
| `POST` | `/api/v1/reports` | `X-GHG-Key` |
| `POST` | `/api/v1/heartbeat` | `X-GHG-Key` |
| `GET` | `/api/v1/admin/overview` | Bearer |
| `GET` | `/api/v1/admin/clients` | Bearer |
| `GET` | `/api/v1/admin/reports` | Bearer |
| `GET` | `/api/v1/admin/reports/:id` | Bearer |
| `POST` | `/api/v1/admin/release` | Bearer |

## Variables y bindings

| Nombre | Tipo | Descripción |
| --- | --- | --- |
| `DB` | D1 | Clientes, reportes, eventos, releases |
| `BUCKET` | R2 | Ejecutable descargable |
| `API_KEY` | Secreto | Clave de clientes |
| `ADMIN_KEY` | Secreto | Clave de administración |
| `DOWNLOAD_KEY` | Variable | Nombre del objeto en R2 |
| `ENVIRONMENT` | Variable | `production` / `development` |

## Operación

```powershell
npm run tail
npx wrangler d1 export ghg-anticheat --remote --output=backup.sql
```

## Limitaciones

- No incluye panel web de administración; se consume la API.
- No hay rate limiting por IP; agregarlo con Cloudflare WAF o Durable Objects si el tráfico crece.
- La autenticación de clientes es una clave compartida embebida; no prueba que el binario sea genuino.
- CORS está abierto (`*`) para simplificar el desarrollo; restringilo al dominio del sitio en producción.
