> **Estado actual:** ver [`PROJECT-STATE.md`](PROJECT-STATE.md). Este documento conserva procedimientos historicos (dominio viejo, R2) y puede no reflejar la produccion actual.

# Despliegue · GHG AntiCheat

## Requisitos

- Cuenta de Cloudflare con un dominio (por ejemplo `ghg.liminal-code.com`).
- Node.js 18+ y npm.
- .NET 8 SDK para publicar el cliente.
- Cuenta de AMX Mod X en el servidor de CS 1.6 (para el plugin).

## 1. Backend: Worker + D1 + R2

### 1.1 Instalar Wrangler

```powershell
cd backend
npm install
npx wrangler login
```

### 1.2 Crear la base D1

```powershell
npx wrangler d1 create ghg-anticheat
```

Copiá el `database_id` que devuelve el comando en `backend/wrangler.toml`:

```toml
[[d1_databases]]
binding = "DB"
database_name = "ghg-anticheat"
database_id = "xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx"
```

Aplicar el esquema:

```powershell
npx wrangler d1 execute ghg-anticheat --remote --file=schema.sql
```

### 1.3 Crear el bucket R2

```powershell
npx wrangler r2 bucket create ghg-anticheat
```

En `wrangler.toml` ya está el binding:

```toml
[[r2_buckets]]
binding = "BUCKET"
bucket_name = "ghg-anticheat"
```

### 1.4 Configurar secretos

```powershell
# Clave que usa el cliente para reportar
npx wrangler secret put API_KEY

# Clave exclusiva de administración
npx wrangler secret put ADMIN_KEY
```

Guardá ambos valores en un gestor de contraseñas. `API_KEY` se embebe en el ejecutable; `ADMIN_KEY` nunca debe salir del panel administrativo.

### 1.5 Publicar el Worker

```powershell
npx wrangler deploy
```

Rutas de producción sugeridas:

| Host | Destino |
| --- | --- |
| `api.ghg.liminal-code.com/*` | Worker (`ghg-anticheat-api`) |
| `ghg.liminal-code.com/*` | Cloudflare Pages (sitio) |
| `ghg.liminal-code.com/downloads/*` | Opcional: Worker o R2 |
| `api.ghg.liminal-code.com/api/v1/download` | Worker → R2 |

Verificación:

```powershell
curl https://api.ghg.liminal-code.com/api/v1/health
```

Debe devolver `"database": "ok"`.

### 1.6 Publicar el ejecutable en R2

El ejecutable self-contained pesa ~59 MB y **Cloudflare Pages rechaza archivos de más de 25 MiB**. Por eso se aloja en R2:

```powershell
npx wrangler r2 object put ghg-anticheat/GHG-AntiCheat.exe `
  --file=..\web\downloads\GHG-AntiCheat.exe
```

El Worker lo sirve en `GET /api/v1/download` con soporte de `Range` y `HEAD`.

### 1.7 Publicar la release

Calculá el hash y el tamaño:

```powershell
$exe = "..\web\downloads\GHG-AntiCheat.exe"
$hash = (Get-FileHash $exe -Algorithm SHA256).Hash.ToLowerInvariant()
$size = (Get-Item $exe).Length
"$hash $size"
```

Anunciá la release:

```powershell
$body = @{
  version = "1.0.0"
  url     = "https://api.ghg.liminal-code.com/api/v1/download"
  sha256  = $hash
  size    = $size
  notes   = "Primera versión pública."
} | ConvertTo-Json

Invoke-RestMethod -Method Post `
  -Uri "https://api.ghg.liminal-code.com/api/v1/admin/release" `
  -Headers @{ Authorization = "Bearer $env:ADMIN_KEY" } `
  -ContentType "application/json" `
  -Body $body
```

## 2. Sitio: Cloudflare Pages

### 2.1 Publicar

```powershell
npx wrangler pages deploy web --project-name ghg-anticheat
```

En el panel de Cloudflare, asociá el dominio `ghg.liminal-code.com` al proyecto de Pages y configurá el DNS que Cloudflare indique.

### 2.2 Excluir el ejecutable de Pages

Antes de desplegar, quitá el `.exe` de la carpeta publicada o usá una copia sin el binario:

```powershell
$stage = "C:\Users\fede2\AppData\Local\Temp\opencode\ghg-web"
robocopy web $stage /MIR /XF GHG-AntiCheat.exe
npx wrangler pages deploy $stage --project-name ghg-anticheat
```

El sitio mantiene `web/downloads/release.json` como respaldo. En producción, el backend responde antes y sobrescribe la URL del botón con la de R2.

### 2.3 Encabezados y caché

`web/_headers` ya define:

- `X-Content-Type-Options: nosniff`
- `X-Frame-Options: DENY`
- `Referrer-Policy`
- caché larga para `/assets/`
- `Content-Security-Policy` para el sitio

Revisá que la CSP permita el dominio del backend (`https://api.ghg.liminal-code.com`), ya que `main.js` hace `fetch` al manifiesto.

## 3. Cliente de escritorio

### 3.1 Configurar el backend

Editá `anticheat/src/GHG.AntiCheat/appsettings.json`:

```json
{
  "backendBaseUrl": "https://api.ghg.liminal-code.com",
  "backendApiKey": "LA_MISMA_API_KEY",
  "updateManifestUrl": "https://api.ghg.liminal-code.com/api/v1/version/latest",
  "websiteUrl": "https://ghg.liminal-code.com",
  "allowSteamInjection": false
}
```

La `API_KEY` queda dentro del binario. No es un secreto fuerte: sirve para filtrar tráfico casual, no para autenticar usuarios.

### 3.2 Publicar

```powershell
cd anticheat
powershell -ExecutionPolicy Bypass -File .\build-native.ps1

dotnet publish src\GHG.AntiCheat\GHG.AntiCheat.csproj `
  -c Release -p:Platform=x86 -r win-x86 --self-contained true `
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=None -p:DebugSymbols=false -o publish
```

Resultado: `anticheat/publish/GHG.AntiCheat.exe`.

### 3.3 Flujo de actualización

1. Subir el nuevo `.exe` a R2 con la misma clave (`GHG-AntiCheat.exe`) o una nueva.
2. Calcular SHA-256 y tamaño.
3. `POST /api/v1/admin/release` con la nueva versión.
4. Los clientes consultan el manifiesto cada 6 horas y al iniciar.
5. El cliente descarga a `%LOCALAPPDATA%\GHGAntiCheat\updates\`, verifica el hash y lanza un script que reemplaza el ejecutable y lo reinicia.

Nunca publiques una release con `sha256` vacío: el cliente rechaza la actualización por diseño.

## 4. Plugin AMXX

1. Copiar `ghg_anticheat.amxx` a:

```text
cstrike/addons/amxmodx/plugins/ghg_anticheat.amxx
```

2. Agregar el nombre al final de `cstrike/addons/amxmodx/configs/plugins.ini`:

```text
ghg_anticheat.amxx
```

3. Reiniciar el servidor o ejecutar:

```text
amx_plugins
```

4. Configurar cvars en `amxmodx/configs/amxx.cfg` o desde consola:

```cfg
ghg_mode 2
ghg_enforce_nosteam 0
ghg_download_url "https://ghg.liminal-code.com/#descargar"
ghg_prefix "[GHG]"
```

Modos:

| `ghg_mode` | Comportamiento |
| --- | --- |
| `0` | Desactivado |
| `1` | Obligatorio: expulsa a quien no verifique |
| `2` | Opcional: avisa y recomienda |

## 5. Operación

### Respaldos D1

```powershell
npx wrangler d1 export ghg-anticheat --remote --output=backup.sql
```

### Logs en vivo

```powershell
npx wrangler tail
```

### Rotar claves

```powershell
npx wrangler secret put API_KEY
npx wrangler secret put ADMIN_KEY
```

Después de rotar `API_KEY`, recompilá y publicá el cliente.

### Monitoreo

- `GET /api/v1/health` cada minuto.
- Alertas si `detections24h` crece de forma anormal.
- Revisar `GET /api/v1/admin/reports?status=DETECTED&limit=50`.
- Revisar clientes con `last_seen` antiguo antes de asumir que están limpios.

## 6. Checklist de salida

- [ ] D1 creada y `schema.sql` aplicado.
- [ ] Secretos `API_KEY` y `ADMIN_KEY` cargados.
- [ ] Bucket R2 creado y `.exe` subido.
- [ ] Worker desplegado y `/api/v1/health` responde `database: ok`.
- [ ] Release publicada con SHA-256 correcto.
- [ ] Sitio desplegado en Pages sin el `.exe`.
- [ ] Cliente compilado con la `API_KEY` y probado en Windows 10/11.
- [ ] Plugin AMXX instalado y probado con `/ghg` y `/obligar`.
- [ ] Aviso de VAC/Steam leído por el equipo.
