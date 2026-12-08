# GHG Need Ãƒâ€šÃ‚Â· /ghgneed entre servidores

Plugin independiente. No modifica ni depende de `ghg_anticheat.amxx` ni de `ghg_live_players.amxx`.

Un jugador escribe `/ghgneed` y el aviso aparece en los otros dos servidores:

```text
[GHG-NEED] [MIX 2 - NO RECOIL] FALTAN 3 JUGADORES PARA EMPEZAR EL MIX (7/10) ENVIADO POR: "PLAYER"
```

El aviso se muestra **3 veces seguidas** y el prefijo `[GHG-NEED] [MIX N - NOMBRE]` se ve en verde.

## CÃƒÆ’Ã‚Â³mo funciona

1. El plugin cuenta **CT, TT y SPEC** (los que esperan en spec tambiÃƒÆ’Ã‚Â©n suman).
2. Si faltan jugadores para el objetivo (`ghg_need_target`, por defecto 10 = 5v5), manda el pedido al Worker.
3. El Worker encola el mensaje para los otros dos servidores.
4. Cada plugin consulta su cola cada **5 segundos** y muestra el mensaje en el chat de todos.
5. El servidor que lo envÃƒÆ’Ã‚Â­a tambiÃƒÆ’Ã‚Â©n muestra una confirmaciÃƒÆ’Ã‚Â³n en el chat.

La consulta es HTTP saliente, no bloqueante, al puerto 8080 de Cloudflare. No abre puertos en el servidor de juego.

## Archivos

| Archivo | DescripciÃƒÆ’Ã‚Â³n |
| --- | --- |
| `ghg_need.sma` | CÃƒÆ’Ã‚Â³digo fuente (build configurable) |
| `ghg_need.amxx` | Compilado genÃƒÆ’Ã‚Â©rico, sin IP ni key |

Las builds por servidor van en `GHG-Need.zip`, con la IP y la key embebidas.

## InstalaciÃƒÆ’Ã‚Â³n en cada servidor

1. Subir `ghg_need.amxx` a `cstrike/addons/amxmodx/plugins/`.
2. Agregar en `plugins.ini`:

```text
ghg_need.amxx
```

No tocar las lÃƒÆ’Ã‚Â­neas de `ghg_anticheat.amxx` ni `ghg_live_players.amxx`.

3. Cambiar de mapa o reiniciar. En consola debe aparecer:

```text
[GHG-NEED] BUILD 1.0.5 | Servidor: 45.235.99.18:27016 | Cola cada 5s
```

## Cvars

| Cvar | Default | DescripciÃƒÆ’Ã‚Â³n |
| --- | --- | --- |
| `ghg_need_target` | `10` | Jugadores para el mix (5v5) |
| `ghg_need_cooldown` | `60` | Segundos entre pedidos por servidor |
| `ghg_need_admin` | `0` | `0` todos Ãƒâ€šÃ‚Â· `1` solo `ADMIN_KICK` |
| `ghg_need_address` | vacÃƒÆ’Ã‚Â­o | IP:puerto del servidor (build genÃƒÆ’Ã‚Â©rica) |
| `ghg_need_key` | vacÃƒÆ’Ã‚Â­o | API key (build genÃƒÆ’Ã‚Â©rica) |

## Comandos

| Comando | DescripciÃƒÆ’Ã‚Â³n |
| --- | --- |
| `say /ghgneed` | Avisa a los otros dos servidores |
| `ghg_need_poll` | Consola: fuerza una consulta de la cola |

## Backend

- `POST /api/v1/need` (`X-GHG-Key`): encola el pedido para los otros servidores.
- `GET /api/v1/need/poll?server=IP:PUERTO` (`X-GHG-Key`): devuelve y marca como entregados los mensajes pendientes.
- Tabla D1: `need_messages`.

## Compilar

Con AMX Mod X **1.9.0.5294**:

```powershell
amxxpc.exe ghg_need.sma
```

Para una build por servidor, definir antes del bloque `#if !defined`:

```pawn
#define GHG_SERVER_ADDRESS "45.235.99.18:27016"
#define GHG_API_KEY "LA_KEY"
```



