# Plugin AMXX · GHG AntiCheat

Plugin para servidores de Counter-Strike 1.6 con AMX Mod X. Hace tres cosas:

1. Verifica la presencia del cliente GHG AntiCheat.
2. Permite exigir el anticheat y expulsar a quien no lo tenga (`/obligar`, modos).
3. Publica la lista de jugadores en vivo (nombre y frags) para la web de GHG.

## Archivos

| Archivo | Descripción |
| --- | --- |
| `ghg_anticheat.sma` | Código fuente |
| `ghg_anticheat.amxx` | Compilado con AMX Mod X 1.9.0.5294 |

## Instalación (build por servidor)

El paquete `GHG-Plugin-Servidores/MIX N/ghg_anticheat.amxx` ya trae embebidas la IP:puerto y la API key de ese servidor. No necesita `.cfg` ni `exec`.

1. Reemplazar el archivo en el hosting:

```text
cstrike/addons/amxmodx/plugins/ghg_anticheat.amxx
```

2. Cambiar de mapa o reiniciar el servidor. El `.amxx` no se recarga solo: el proceso sigue usando el plugin viejo que tiene en memoria. Un cambio de mapa al final de la partida no expulsa a los jugadores.

3. Verificar en consola:

```text
[GHG] Plugin v1.1.0 cargado | Modo: 2
```

4. Abrir la web y comprobar que aparece la lista de jugadores con frags.

El archivo `server-plugin/ghg_anticheat.amxx` del repositorio es la build **configurable** (sin IP ni key embebidas). Esa variante sí usa `ghg_status_address` y `ghg_status_key` por cvar o por `ghg_status.cfg`.

Si ya existía un `ghg_status.cfg` o un `exec` en `amxx.cfg`, las builds por servidor los ignoran para la IP y la key, así que no interfieren.

## Cvars

| Cvar | Default | Descripción |
| --- | --- | --- |
| `ghg_mode` | `2` | `0` desactivado · `1` obligatorio · `2` opcional |
| `ghg_download_url` | `https://ghg.liminal-code.com/#descargar` | URL mostrada a los jugadores |
| `ghg_prefix` | `[GHG]` | Etiqueta de los mensajes |
| `ghg_status_report` | `1` | `0` desactiva el reporte de jugadores |
| `ghg_status_host` | `api.ghg.liminal-code.com` | Host del backend |
| `ghg_status_port` | `80` | Puerto HTTP del backend |
| `ghg_status_address` | vacío | IP:puerto pública del servidor (obligatorio) |
| `ghg_status_key` | vacío | API key del backend (obligatoria para reportar) |

## Comandos

| Comando | Acceso | Descripción |
| --- | --- | --- |
| `say /ghg` | Todos | Estado del anticheat y lista de jugadores |
| `say /anticheat` | Todos | Alias de `/ghg` |
| `say /obligar` | `ADMIN_KICK` | Menú para obligar o liberar a un jugador |
| `ghg_mode <0\|1\|2>` | Consola del servidor | Cambia el modo |

## Cómo funciona la verificación

1. La app escribe `setinfo "ghg" "1"` en `cstrike/config.cfg` al iniciar.
2. Al entrar un jugador, el servidor lee ese valor con `get_user_info`.
3. También se conserva el método de `torneo.sma`: se envía `alias` al cliente y se escucha `ghg_verify` en `client_command`.
4. Si no verificó:
   - modo `1`: expulsa;
   - modo `2`: avisa a todos y recuerda al jugador;
   - si está obligado con `/obligar`, se expulsa sin importar el modo.
5. Los jugadores No-Steam se omiten del filtro (pasan libres).

La lista de obligados se guarda en `amxmodx/logs/ghg_obligados.log`.

## Cómo funciona el reporte en vivo

- Cada **45 segundos** el plugin envía un `POST` HTTP a `/api/v1/servers/players` con:
  `address`, `hostname`, `map`, `maxPlayers` y la lista `{ name, frags }`.
- También envía un reporte **2 segundos después** de que alguien entra o sale.
- No abre puertos en el servidor de juego: es una conexión saliente a Cloudflare por el puerto 80.
- La web consulta `/api/v1/servers` cada 15 segundos.
- Si el plugin no está configurado, la web muestra igual el conteo que obtiene el puente A2S.

## Compilar

Con el compilador de AMX Mod X 1.9.0 (`amxxpc.exe`):

```powershell
amxxpc.exe ghg_anticheat.sma
```

Los includes tienen que corresponder a AMX Mod X **1.9.0.5294**, que es la versión que corre el servidor. Un plugin compilado con 1.10 puede cargar mal o fallar en ejecución con errores como `Function is not present` o `TrieSetCell`.

## Límites de seguridad

- La verificación es de **presencia**, no criptográfica. Un cliente podría escribir el mismo `setinfo` sin usar la app.
- El análisis real lo hace `GHG.AntiCheat.exe` y lo reporta al backend.
- El plugin no puede detectar cheats por sí solo ni impedir que un jugador cierre el anticheat después de verificar.
- Para exigir que la app esté abierta en todo momento haría falta un canal dentro de `hl.exe`, con riesgo de VAC en Steam.

## Referencia

El flujo de verificación está inspirado en `torneo.sma` (`client_cmd(id, "alias")` + `client_command`), adaptado a GHG AntiCheat con menús, modo obligatorio, registro de obligados y reporte de jugadores en vivo.

