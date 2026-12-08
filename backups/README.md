# Backups

Copias de seguridad de los componentes funcionales del proyecto.

## Estructura

```text
backups/
└─ server-plugins/
   └─ 2026-12-08/
      ├─ MANIFEST.md
      ├─ anticheat/
      ├─ live-players/
      ├─ mix-log/
      └─ need/
```

Cada carpeta guarda el `.sma` y el `.amxx` del plugin, con versión, tamaño y SHA-256 en `MANIFEST.md`.

## Qué incluye

- `GHG AntiCheat` 1.0.1
- `GHG Live Players` 1.1.2
- `GHG Mix Log` 1.0.6
- `GHG Need` 1.0.5

## Qué no incluye

- Paquetes por servidor con IP/API key embebidas.
- Plugins de terceros o específicos del servidor (Competitive_Maker, StatsX personalizado, etc.).
- Binarios del cliente de escritorio; esos se publican en GitHub Releases.

## Cómo restaurar

1. Copiar el `.amxx` a `cstrike/addons/amxmodx/plugins/`.
2. Verificar `plugins.ini`.
3. Cambiar de mapa o reiniciar.
4. Para recompilar, usar el `.sma` con `amxxpc.exe`.

## Cómo agregar un backup nuevo

1. Crear `backups/server-plugins/AAAA-MM-DD/`.
2. Copiar los `.sma` y `.amxx` actuales manteniendo el nombre del plugin.
3. Actualizar `MANIFEST.md` con versión, tamaño y SHA-256.
4. No incluir claves ni datos privados.
