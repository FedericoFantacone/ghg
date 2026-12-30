> **Estado actual:** ver [`PROJECT-STATE.md`](PROJECT-STATE.md). La base vigente es `https://api.granhermanogaming.com`; este documento conserva endpoints historicos.

# API · GHG AntiCheat

Base de producción: `https://api.ghg.liminal-code.com`

Todas las respuestas son JSON (`application/json; charset=utf-8`). El Worker habilita CORS para el sitio y limita el cuerpo a **256 KiB**.

## Autenticación

| Tipo | Header | Secreto |
| --- | --- | --- |
| Cliente | `X-GHG-Key: <API_KEY>` | `wrangler secret put API_KEY` |
| Administración | `Authorization: Bearer <ADMIN_KEY>` | `wrangler secret put ADMIN_KEY` |

`GET /api/v1/health`, `GET /api/v1/version/latest` y `GET /api/v1/download` son públicos.

## Endpoints

### `GET /api/v1/health`

Comprueba el Worker y la base D1.

```json
{
  "ok": true,
  "service": "ghg-anticheat-api",
  "environment": "production",
  "database": "ok",
  "time": "2026-12-06T12:00:00.000Z"
}
```

### `GET /api/v1/version/latest`

Devuelve la última release activa. La respuesta incluye `release` y los mismos campos en la raíz para clientes simples.

```json
{
  "release": {
    "version": "1.0.0",
    "url": "https://api.ghg.liminal-code.com/api/v1/download",
    "sha256": "65c77cf92dc3058162af181e59474449a25b5be32aa9349112ed38fd0d662fdf",
    "size": 61420174,
    "notes": "Primera versión pública de GHG AntiCheat.",
    "publishedAt": "2026-12-06T00:00:00.000Z"
  },
  "version": "1.0.0",
  "url": "https://api.ghg.liminal-code.com/api/v1/download",
  "sha256": "65c77cf92dc3058162af181e59474449a25b5be32aa9349112ed38fd0d662fdf",
  "size": 61420174,
  "notes": "Primera versión pública de GHG AntiCheat.",
  "publishedAt": "2026-12-06T00:00:00.000Z"
}
```

La respuesta se cachea 5 minutos. Si no hay releases en D1, devuelve un manifiesto de respaldo con `size: 0` y `sha256: ""`; el cliente rechaza actualizaciones sin hash.

### `GET /api/v1/servers`

Devuelve el estado en vivo de los tres servidores MIX, guardado en D1 por el puente UDP (`backend/server-status-bridge.cjs`).

```json
{
  "ok": true,
  "servers": [
    {
      "address": "45.235.98.64:27015",
      "hostname": "#1 GRAN HERMANO GAMING [MIX RECOIL]",
      "map": "aim_map",
      "players": 16,
      "maxPlayers": 47,
      "updatedAt": "2026-12-06T23:10:00.000Z",
      "stale": false
    }
  ],
  "count": 1
}
```

`stale: true` significa que el estado tiene más de 2 minutos sin actualizarse. Se cachea 15 segundos.

### `POST /api/v1/servers/update`

Publica el estado de los servidores. Requiere `X-GHG-Key`. El cuerpo es `{ "servers": [...] }` con `address`, `hostname`, `map`, `players` y `maxPlayers` por servidor. Responde `{ "ok": true, "updated": 3 }`.

### `GET /api/v1/online`

Lista los clientes con **Counter-Strike abierto** y heartbeat en los últimos 240 segundos.

```json
{
  "ok": true,
  "count": 1,
  "onlineWindowSeconds": 240,
  "users": [
    {
      "name": "liminalplayer'fanta",
      "steamId": "",
      "status": "CLEAN",
      "score": 100,
      "gameFound": true,
      "installation": "Steam",
      "clientVersion": "1.0.46",
      "lastSeen": "2026-12-07T04:32:50.099Z"
    }
  ]
}
```

### `GET|HEAD /api/v1/download`

Descarga `GHG-AntiCheat.exe` desde el bucket R2 (`DOWNLOAD_KEY`). Soporta `Range` y devuelve `206 Partial Content` cuando corresponde.

```
Content-Type: application/octet-stream
Content-Disposition: attachment; filename="GHG-AntiCheat.exe"
Accept-Ranges: bytes
Cache-Control: public, max-age=300
```

Si falta el binding R2: `503 download_bucket_not_configured`. Si el objeto no existe: `404 download_not_found`.

### `POST /api/v1/reports`

Requiere `X-GHG-Key`. Registra un reporte completo y actualiza el cliente. Cuerpo máximo: 256 KiB. Eventos máximos: 80.

```json
{
  "schema": 1,
  "clientVersion": "1.0.0",
  "installId": "8c1f0a52-3f4e-4f0e-9a4e-2c7b9f6d1a22",
  "machineHash": "a3f1c9d2e4b6a8c0d1e2f3a4b5c6d7e8",
  "steamId": "76561198000000000",
  "player": {
    "windowsUser": "fede2",
    "windowsVersion": "Microsoft Windows NT 10.0.22631.0",
    "architecture": "X86",
    "isElevated": false
  },
  "game": {
    "found": true,
    "pid": 4242,
    "process": "hl",
    "path": "C:\\Games\\Half-Life\\hl.exe",
    "installation": "No-Steam",
    "version": "1.1.2.7",
    "moduleCount": 24,
    "ghgModuleLoaded": true
  },
  "security": {
    "level": "CLEAN",
    "score": 100,
    "summary": "Sin anomalías detectadas",
    "findings": []
  },
  "stats": {
    "totalProcesses": 180,
    "suspiciousProcesses": 0,
    "threads": 14,
    "unbackedThreads": 0,
    "privateExecutableRegions": 0,
    "integrityCheckedFiles": 8,
    "integrityFailures": 0
  },
  "events": [
    {
      "timestamp": "2026-12-06T12:00:00.000Z",
      "severity": "INFO",
      "category": "game",
      "message": "Counter-Strike detectado: hl.exe (PID 4242)",
      "detail": "No-Steam · C:\\Games\\Half-Life\\hl.exe"
    }
  ]
}
```

Reglas:

- `installId`: 8–64 caracteres, solo `a-z`, `0-9` y `-`.
- `machineHash`: obligatorio, máximo 64.
- `security.level`: `CLEAN`, `WARNING`, `SUSPICIOUS` o `DETECTED`; se normaliza a mayúsculas.
- `security.score`: entero 0–100.
- `game.pid`, `size` y números similares se truncan.
- Los textos se recortan y se eliminan caracteres de control.

Respuesta:

```json
{ "ok": true, "reportId": 42, "receivedAt": "2026-12-06T12:00:01.000Z" }
```

El Worker inserta el reporte, sus eventos y hace *upsert* del cliente en D1.

### `POST /api/v1/heartbeat`

Requiere `X-GHG-Key`. Mantiene actualizado al cliente aunque no haya cambios.

```json
{
  "clientVersion": "1.0.0",
  "installId": "8c1f0a52-3f4e-4f0e-9a4e-2c7b9f6d1a22",
  "machineHash": "a3f1c9d2e4b6a8c0d1e2f3a4b5c6d7e8",
  "status": "CLEAN",
  "score": 100,
  "gameFound": true,
  "gamePid": 4242,
  "gameProcess": "hl",
  "gamePath": "C:\\Games\\Half-Life\\hl.exe",
  "installation": "No-Steam",
  "windowsVersion": "Microsoft Windows NT 10.0.22631.0",
  "isElevated": false
}
```

Respuesta:

```json
{ "ok": true, "serverTime": "2026-12-06T12:00:01.000Z" }
```

### `GET /api/v1/admin/overview`

Requiere `Bearer ADMIN_KEY`.

```json
{
  "ok": true,
  "clients": 128,
  "active24h": 43,
  "reports": 1920,
  "detections24h": 7,
  "latestReport": {
    "id": 1920,
    "install_id": "8c1f...",
    "status": "SUSPICIOUS",
    "score": 58,
    "received_at": "2026-12-06T12:00:01.000Z"
  }
}
```

### `GET /api/v1/admin/clients`

Parámetros opcionales:

| Parámetro | Descripción |
| --- | --- |
| `limit` | 1–200, por defecto 50 |
| `status` | `CLEAN`, `WARNING`, `SUSPICIOUS`, `DETECTED` |
| `q` | Búsqueda por `install_id`, `steam_id` o usuario de Windows |

```bash
curl -H "Authorization: Bearer $ADMIN_KEY" \
  "https://api.ghg.liminal-code.com/api/v1/admin/clients?status=DETECTED&limit=20"
```

### `GET /api/v1/admin/reports`

Parámetros: `limit`, `status`, `installId`. Devuelve el resumen de reportes, sin el payload completo.

### `GET /api/v1/admin/reports/:id`

Devuelve el reporte, sus eventos normalizados y el payload original (`payload`).

### `POST /api/v1/admin/release`

Publica una release y desactiva la anterior.

```json
{
  "version": "1.0.1",
  "url": "https://api.ghg.liminal-code.com/api/v1/download",
  "sha256": "64-caracteres-hexadecimales",
  "size": 61420174,
  "notes": "Corrección de detección de módulos."
}
```

Validaciones: versión semántica simple, URL `https://`, SHA-256 de 64 hexadecimales. El campo `size` es en bytes.

Respuesta:

```json
{
  "ok": true,
  "release": {
    "version": "1.0.1",
    "url": "https://api.ghg.liminal-code.com/api/v1/download",
    "sha256": "…",
    "size": 61420174,
    "notes": "…",
    "publishedAt": "2026-12-06T12:00:00.000Z"
  }
}
```

## Códigos de error

| HTTP | `error` | Causa |
| --- | --- | --- |
| 400 | `invalid_body` | Cuerpo ausente o no es objeto |
| 400 | `invalid_json` | JSON mal formado |
| 400 | `empty_body` | Cuerpo vacío |
| 400 | `invalid_install_id` | `installId` fuera de formato |
| 400 | `invalid_machine_hash` | Falta `machineHash` |
| 400 | `unsupported_schema` | `schema` distinto de 1 |
| 400 | `invalid_version` / `invalid_url` / `invalid_sha256` | Release inválida |
| 401 | `unauthorized` | Clave ausente o incorrecta |
| 404 | `not_found` / `download_not_found` | Ruta u objeto inexistente |
| 413 | `body_too_large` | Más de 256 KiB |
| 500 | `internal_error` | Error no controlado |
| 503 | `api_key_not_configured` / `admin_key_not_configured` / `download_bucket_not_configured` | Falta configuración |

Formato de error:

```json
{ "ok": false, "error": "unauthorized" }
```

## Ejemplos rápidos

```bash
# Salud
curl https://api.ghg.liminal-code.com/api/v1/health

# Última versión
curl https://api.ghg.liminal-code.com/api/v1/version/latest

# Reporte
curl -X POST https://api.ghg.liminal-code.com/api/v1/reports \
  -H "Content-Type: application/json" \
  -H "X-GHG-Key: $API_KEY" \
  --data @report.json

# Descarga con rango
curl -r 0-1048575 -o parte.bin \
  https://api.ghg.liminal-code.com/api/v1/download
```

## Notas de seguridad

- Rotalas claves con `wrangler secret put` si se filtran; el cliente debe recompilarse con la nueva `API_KEY`.
- No publiques `ADMIN_KEY` en el sitio ni en el ejecutable.
- Para producción, restringí el origen CORS a `https://ghg.liminal-code.com` en lugar de `*`.
- Considerá firmar los reportes por instalación en una versión futura para que el backend pueda distinguir clientes genuinos.
