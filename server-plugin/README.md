# Plugin AMXX · GHG AntiCheat

Plugin para servidores de Counter-Strike 1.6 con AMX Mod X. Hace tres cosas:

1. Verifica la presencia del cliente GHG AntiCheat.
2. Permite exigir el anticheat y expulsar a quien no lo tenga (`/obligar`, modos).
3. Publica la lista de jugadores en vivo (nombre y frags) para la web de GHG.

## Archivos

| Archivo | Descripción |
| --- | --- |
| `ghg_anticheat.sma` | Código fuente |
| `ghg_anticheat.amxx` | Compilado con AMX Mod X 1.10.0-git5467 |

## Instalación

El plugin ya está cargado en los servidores de GHG (`ghg_anticheat.amxx` en `plugins.ini`). Para actualizarlo:

1. Reemplazar el archivo:

```text
cstrike/addons/amxmodx/plugins/ghg_anticheat.amxx
```

2. Crear `cstrike/addons/amxmodx/configs/ghg_status.cfg`:

```cfg
ghg_status_report 1
ghg_status_host "api.ghg.liminal-code.com"
ghg_status_port 80
ghg_status_address "45.235.98.64:27015"
ghg_status_key "TU_API_KEY"
ghg_mode 2
ghg_download_url "https://ghg.liminal-code.com/#descargar"
```

`ghg_status_address` tiene que ser la IP:puerto pública de **ese** servidor. El mismo plugin se usa en las tres salas; solo cambia este archivo.

3. Ejecutar el archivo desde `amxx.cfg` (una sola línea al final):

```cfg
exec addons/amxmodx/configs/ghg_status.cfg
```

4. Reiniciar el servidor o cambiar de mapa. En consola tiene que aparecer:

```text
[GHG] Plugin v1.1.0 cargado | Modo: 2
```

5. Verificar en la web: el servidor debe mostrar la lista de jugadores con sus frags.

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

Con el compilador de AMX Mod X 1.10 (`amxxpc.exe`):

```powershell
amxxpc.exe ghg_anticheat.sma
```

Los includes deben corresponder a AMX Mod X 1.10.0. El proyecto se compiló con `amxxpc` 1.10.0.5467.

## Límites de seguridad

- La verificación es de **presencia**, no criptográfica. Un cliente podría escribir el mismo `setinfo` sin usar la app.
- El análisis real lo hace `GHG.AntiCheat.exe` y lo reporta al backend.
- El plugin no puede detectar cheats por sí solo ni impedir que un jugador cierre el anticheat después de verificar.
- Para exigir que la app esté abierta en todo momento haría falta un canal dentro de `hl.exe`, con riesgo de VAC en Steam.

## Referencia

El flujo de verificación está inspirado en `torneo.sma` (`client_cmd(id, "alias")` + `client_command`), adaptado a GHG AntiCheat con menús, modo obligatorio, registro de obligados y reporte de jugadores en vivo.
