# GHG Mix Log · historial de mixes

Plugin independiente. No modifica `ghg_anticheat.amxx`, `ghg_live_players.amxx`, `ghg_need.amxx`, StatsX ni Competitive_Maker: solo observa y reporta.

## Detección

- **Inicio:** el hostname tiene el sufijo `[TT ... - ... CT]` que agrega Competitive_Maker y `amx_statsx_mix` está en `1` (lo ponen `cerrado.cfg`, `rates.cfg` y `vale.cfg`).
- **Fin:**
  - `16` con diferencia de 2.
  - `17` (definición 15-15).
  - Fulminado `10-0` si `cmaker_liquidated_enable` está activo.
  - `/surrender` o interrupción: cuando el hostname pierde el sufijo o `amx_statsx_mix` vuelve a `0`.
  - Intermission del mapa.

## Stats

- Kills/deaths por `DeathMsg`.
- Asistencias: daño acumulado de al menos 30 al mismo enemigo en la ronda, sin ser el killer.
- Headshots, nombre, SteamID/IP y equipo.
- En la web el K/D cuenta la asistencia como +1 kill: `(kills + asistencias) / deaths`.
- MVP por mejor KDA (`(kills + asistencias) / deaths`) entre CT/TT activos.
- Sin ELO.

## MOTD de resultados (1.0.5+)

Al guardar el mix, el plugin abre en todos los jugadores un MOTD con la misma tabla del historial:
score, ganador, MVP, CT/TT, K/A/D/K/D y Left. La página la genera el backend en
`GET /api/v1/mixes/:id/motd` (HTML sin JavaScript, compatible con clientes viejos).

Además manda al chat:

```text
Resultado (16-12) ESTADISTICAS DISPONIBLES EN: WWW.GRANHERMANOGAMING.COM
```

## Archivos

| Archivo | Descripción |
| --- | --- |
| `ghg_mix_log.sma` | Código fuente (build configurable) |
| `ghg_mix_log.amxx` | Compilado genérico |

Las builds por servidor van en `GHG-Mix-Log.zip`, con IP y API key embebidas.

## Instalación

1. Subir `ghg_mix_log.amxx` a `cstrike/addons/amxmodx/plugins/`.
2. Agregar en `plugins.ini`:

```text
ghg_mix_log.amxx
```

3. Cambiar de mapa o reiniciar. En consola debe aparecer:

```text
[GHG-MIX] BUILD 1.0.6 | Servidor: 45.235.99.18:27016 | Esperando mix
```

## Diagnóstico

Durante un mix, desde la consola del servidor:

```text
ghg_mix_status
```

Muestra si está activo, el score, el cvar `amx_statsx_mix`, el hostname y si hay un envío pendiente.

Logs esperados:

```text
[GHG-MIX] INICIO | de_dust2 | 10 jugadores
[GHG-MIX] FIN | 16-12 | normal | 42 min | 10 jugadores
[GHG-MIX] Mix guardado en el backend. (16-12)
[GHG-MIX] Resultados: https://api.granhermanogaming.com/api/v1/mixes/19/motd
```

## Backend

- `POST /api/v1/mixes` (`X-GHG-Key`): guarda el mix y sus jugadores.
- `GET /api/v1/mixes?limit=40`: devuelve los últimos 40 globales.
- Tablas D1: `mix_matches` y `mix_players`.
- GET /api/v1/mixes/:id/motd: tabla de resultados en HTML para el MOTD.
- Retención: últimos 1.000 globales.

## Compilar

Con AMX Mod X **1.9.0.5294**:

```powershell
amxxpc.exe ghg_mix_log.sma
```

Para una build por servidor, definir antes del bloque `#if !defined`:

```pawn
#define GHG_SERVER_ADDRESS "45.235.99.18:27016"
#define GHG_API_KEY "LA_KEY"
```
