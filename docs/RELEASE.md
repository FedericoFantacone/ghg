# Publicar un nuevo ejecutable

El boton de descarga y el actualizador del cliente leen el release activo
desde la API. No hay que editar la web para cada version.

## Camino rapido

1. Compilar el cliente.
2. Ejecutar el script:

```powershell
$env:GITHUB_TOKEN = "..."   # token con permiso repo
$env:GHG_ADMIN_KEY = "..."  # ADMIN_KEY de la API

.\scripts\release.ps1 `
  -Version 1.0.2 `
  -Exe .\anticheat\publish\GHG.AntiCheat.exe `
  -Notes "Correcciones y mejoras"
```

El script:

- calcula SHA-256 y tamano;
- crea o reutiliza el release `v1.0.2` en GitHub;
- sube `GHG-AntiCheat.exe` como asset;
- llama a `POST /api/v1/admin/release` para activarlo en D1.

Desde ese momento:

- el boton de la web usa la nueva version;
- `GET /api/v1/version/latest` devuelve la nueva version, hash y tamano;
- el actualizador del cliente ve la nueva version.

## Si ya subiste el .exe a otro lado

```powershell
.\scripts\release.ps1 `
  -Version 1.0.2 `
  -Exe .\GHG.AntiCheat.exe `
  -SkipGitHub `
  -Url "https://tu-hosting/GHG-AntiCheat.exe"
```

## Fallback de la web

Aunque la API no responda, el boton apunta a:

```text
https://github.com/FedericoFantacone/ghg/releases/latest/download/GHG-AntiCheat.exe
```

Ese link siempre baja el ultimo release publicado en GitHub. La version,
el hash y el tamano se muestran cuando la API responde.
