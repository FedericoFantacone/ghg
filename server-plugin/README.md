# Plugin AMXX Ã‚Â· GHG AntiCheat

Plugin para servidores de Counter-Strike 1.6 con AMX Mod X. Hace tres cosas:

1. Verifica la presencia del cliente GHG AntiCheat.
2. Permite exigir el anticheat y expulsar a quien no lo tenga (`/obligar`, modos).
3. Publica la lista de jugadores en vivo (nombre y frags) para la web de GHG.

## Archivos

| Archivo | DescripciÃƒÂ³n |
| --- | --- |
| `ghg_anticheat.sma` | CÃƒÂ³digo fuente |
| `ghg_anticheat.amxx` | Compilado con AMX Mod X 1.9.0.5294 |

## InstalaciÃƒÂ³n (build por servidor)

El paquete `GHG-Plugin-Servidores/MIX N/ghg_anticheat.amxx` ya trae embebidas la IP:puerto y la API key de ese servidor. No necesita `.cfg` ni `exec`.

1. Reemplazar el archivo en el hosting:

```text
cstrike/addons/amxmodx/plugins/ghg_anticheat.amxx
```

2. Cambiar de mapa o reiniciar el servidor. El `.amxx` no se recarga solo: el proceso sigue usando el plugin viejo que tiene en memoria. Un cambio de mapa al final de la partida no expulsa a los jugadores.

3. Verificar en consola:

```text
[GHG] BUILD 1.1.2 | Modo: 2 | Reporte: 45.235.99.18:27016
```

4. Abrir la web y comprobar que aparece la lista de jugadores con frags.

El archivo `server-plugin/ghg_anticheat.amxx` del repositorio es la build **configurable** (sin IP ni key embebidas). Esa variante sÃƒÂ­ usa `ghg_status_address` y `ghg_status_key` por cvar o por `ghg_status.cfg`.

Si ya existÃƒÂ­a un `ghg_status.cfg` o un `exec` en `amxx.cfg`, las builds por servidor los ignoran para la IP y la key, asÃƒÂ­ que no interfieren.

## Cvars

| Cvar | Default | DescripciÃƒÂ³n |
| --- | --- | --- |
| `ghg_mode` | `2` | `0` desactivado Ã‚Â· `1` obligatorio Ã‚Â· `2` opcional |
| `ghg_download_url` | `https://ghg.liminal-code.com/#descargar` | URL mostrada a los jugadores |
| `ghg_prefix` | `[GHG]` | Etiqueta de los mensajes |
| `ghg_status_report` | `1` | `0` desactiva el reporte de jugadores |
| `ghg_status_host` | `api.ghg.liminal-code.com` | Host del backend |
| `ghg_status_port` | `80` | Puerto HTTP del backend |
| `ghg_status_address` | vacÃƒÂ­o | IP:puerto pÃƒÂºblica del servidor (obligatorio) |
| `ghg_status_key` | vacÃƒÂ­o | API key del backend (obligatoria para reportar) |

## Comandos

| Comando | Acceso | DescripciÃƒÂ³n |
| --- | --- | --- |
| `say /ghg` | Todos | Estado del anticheat y lista de jugadores |
| `say /anticheat` | Todos | Alias de `/ghg` |
| `say /obligar` | `ADMIN_KICK` | MenÃƒÂº para obligar o liberar a un jugador |
| `ghg_mode <0\|1\|2>` | Consola del servidor | Cambia el modo |

## CÃƒÂ³mo funciona la verificaciÃƒÂ³n

1. La app escribe `setinfo "ghg" "1"` en `cstrike/config.cfg` al iniciar.
2. Al entrar un jugador, el servidor lee ese valor con `get_user_info`.
3. TambiÃƒÂ©n se conserva el mÃƒÂ©todo de `torneo.sma`: se envÃƒÂ­a `alias` al cliente y se escucha `ghg_verify` en `client_command`.
4. Si no verificÃƒÂ³:
   - modo `1`: expulsa;
   - modo `2`: avisa a todos y recuerda al jugador;
   - si estÃƒÂ¡ obligado con `/obligar`, se expulsa sin importar el modo.
5. Los jugadores No-Steam se omiten del filtro (pasan libres).

La lista de obligados se guarda en `amxmodx/logs/ghg_obligados.log`.

## CÃƒÂ³mo funciona el reporte en vivo

- Cada **45 segundos** el plugin envÃƒÂ­a un `POST` HTTP a `/api/v1/servers/players` con:
  `address`, `hostname`, `map`, `maxPlayers` y la lista `{ name, frags }`.
- TambiÃƒÂ©n envÃƒÂ­a un reporte **2 segundos despuÃƒÂ©s** de que alguien entra o sale.
- No abre puertos en el servidor de juego: es una conexiÃƒÂ³n saliente a Cloudflare por el puerto 80.
- La web consulta `/api/v1/servers` cada 15 segundos.
- Si el plugin no estÃƒÂ¡ configurado, la web muestra igual el conteo que obtiene el puente A2S.

## Compilar

Con el compilador de AMX Mod X 1.9.0 (`amxxpc.exe`):

```powershell
amxxpc.exe ghg_anticheat.sma
```

Los includes tienen que corresponder a AMX Mod X **1.9.0.5294**, que es la versiÃƒÂ³n que corre el servidor. Un plugin compilado con 1.10 puede cargar mal o fallar en ejecuciÃƒÂ³n con errores como `Function is not present` o `TrieSetCell`.

## LÃƒÂ­mites de seguridad

- La verificaciÃƒÂ³n es de **presencia**, no criptogrÃƒÂ¡fica. Un cliente podrÃƒÂ­a escribir el mismo `setinfo` sin usar la app.
- El anÃƒÂ¡lisis real lo hace `GHG.AntiCheat.exe` y lo reporta al backend.
- El plugin no puede detectar cheats por sÃƒÂ­ solo ni impedir que un jugador cierre el anticheat despuÃƒÂ©s de verificar.
- Para exigir que la app estÃƒÂ© abierta en todo momento harÃƒÂ­a falta un canal dentro de `hl.exe`, con riesgo de VAC en Steam.

## Referencia

El flujo de verificaciÃƒÂ³n estÃƒÂ¡ inspirado en `torneo.sma` (`client_cmd(id, "alias")` + `client_command`), adaptado a GHG AntiCheat con menÃƒÂºs, modo obligatorio, registro de obligados y reporte de jugadores en vivo.



