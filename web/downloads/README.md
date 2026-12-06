# Carpeta de descargas

Contiene el ejecutable de prueba local y el manifiesto de respaldo:

```text
GHG-AntiCheat.exe    Cliente compilado (x86, self-contained)
release.json         Manifiesto estático usado si el backend no responde
```

En producción, Cloudflare Pages **no acepta archivos de más de 25 MiB**. El
ejecutable real (~59 MB) debe subirse a R2:

```powershell
npx wrangler r2 object put ghg-anticheat/GHG-AntiCheat.exe `
  --file=..\web\downloads\GHG-AntiCheat.exe
```

Y publicarse con `POST /api/v1/admin/release` apuntando a:

```text
https://api.granhermanogaming.com/api/v1/download
```

El sitio consulta primero `GET /api/v1/version/latest`; si el backend no está
disponible, usa `release.json`. Para una demo totalmente estática, el botón
apunta a `downloads/GHG-AntiCheat.exe`, pero ese archivo no debe incluirse en
el despliegue de Pages.

Ver [`../../docs/DEPLOYMENT.md`](../../docs/DEPLOYMENT.md) para el procedimiento
completo.
