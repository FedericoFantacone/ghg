# GHG Live Players Ã‚Â· plugin AMXX independiente

Plugin separado del anticheat. Solo reporta nombres y frags de los jugadores al backend de GHG para que la web muestre la lista en vivo.

**No modifica, reemplaza ni depende de `ghg_anticheat.amxx`.**

## Archivos

| Archivo | DescripciÃƒÂ³n |
| --- | --- |
| `ghg_live_players.sma` | CÃƒÂ³digo fuente (build configurable, sin key) |
| `ghg_live_players.amxx` | Compilado genÃƒÂ©rico, sin IP ni key |

Las builds personalizadas para cada servidor (con IP y API key embebidas) se entregan en el paquete `GHG-Live-Players.zip`, fuera del repositorio.

## InstalaciÃƒÂ³n en cada servidor

1. Subir el `ghg_live_players.amxx` de la carpeta MIX correspondiente a:

```text
cstrike/addons/amxmodx/plugins/ghg_live_players.amxx
```

2. Agregar una lÃƒÂ­nea nueva en `cstrike/addons/amxmodx/configs/plugins.ini`:

```text
ghg_live_players.amxx
```

No tocar la lÃƒÂ­nea de `ghg_anticheat.amxx`.

3. Cambiar de mapa o reiniciar. En consola debe aparecer:

```text
[GHG-LIVE] BUILD 1.0.1 | Servidor: 45.235.99.18:27016
```

4. Verificar:

```text
amx_plugins
```

Deben estar los dos, por separado:

```text
GHG AntiCheat      1.0.1   running
GHG Live Players   1.0.1   running
```

5. Abrir `https://ghg.liminal-code.com/#servidores`. En menos de 45 segundos aparecen los nombres y frags.

Para forzar un envÃƒÂ­o desde la consola del servidor:

```text
ghg_live_send
```

## CÃƒÂ³mo funciona

- Reporta al entrar y al salir un jugador.
- Reporta cada 45 segundos mediante `server_frame`, incluso con el servidor vacÃƒÂ­o.
- EnvÃƒÂ­a `POST /api/v1/servers/players` con `address`, `hostname`, `map`, `maxPlayers` y `players: [{ name, frags }]`.
- No usa `set_task` ni `Trie`: evita los errores de AMXX 1.9. El socket HTTP es no bloqueante y se conecta a una IP numÃ©rica de Cloudflare: no frena el servidor mientras espera la conexiÃ³n.
- Usa los mÃƒÂ³dulos `sockets` y `engine`, que ya estÃƒÂ¡n cargados en el servidor.

## Cvars (opcionales)

| Cvar | Default | DescripciÃƒÂ³n |
| --- | --- | --- |
| `ghg_live_enabled` | `1` | `0` desactiva el reporte |
| `ghg_live_host` | `api.ghg.liminal-code.com` | Host del backend |
| `ghg_live_port` | `80` | Puerto HTTP |
| `ghg_live_address` | vacÃƒÂ­o | IP:puerto del servidor |
| `ghg_live_key` | vacÃƒÂ­o | API key |

Las builds por servidor ignoran `ghg_live_address` y `ghg_live_key` porque ya los tienen embebidos.

## Compilar

Con AMX Mod X **1.9.0.5294**, que es la versiÃƒÂ³n del servidor:

```powershell
amxxpc.exe ghg_live_players.sma
```

Para generar una build con IP y key embebidas, compilar una copia del `.sma` con:

```pawn
#define GHG_SERVER_ADDRESS "45.235.99.18:27016"
#define GHG_API_KEY "LA_KEY"
```

antes del bloque `#if !defined`.


