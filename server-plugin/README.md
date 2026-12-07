# Plugin AMXX · GHG AntiCheat

Plugin de presencia para servidores de Counter-Strike 1.6 con AMX Mod X. Avisa a los jugadores, permite exigir el uso del cliente y expulsa a quien no verifique.

## Archivos

| Archivo | Descripción |
| --- | --- |
| `ghg_anticheat.sma` | Código fuente |
| `ghg_anticheat.amxx` | Compilado con AMX Mod X 1.10.0-git5490 |

## Instalación

1. Copiar `ghg_anticheat.amxx` a:

```text
cstrike/addons/amxmodx/plugins/ghg_anticheat.amxx
```

2. Agregar a `cstrike/addons/amxmodx/configs/plugins.ini`:

```text
ghg_anticheat.amxx
```

3. Reiniciar el servidor o ejecutar `amx_plugins` desde la consola.

## Cvars

| Cvar | Default | Descripción |
| --- | --- | --- |
| `ghg_mode` | `2` | `0` desactivado · `1` obligatorio · `2` opcional |
| `ghg_enforce_nosteam` | `0` | `1` para exigir también a No-Steam |
| `ghg_download_url` | `https://ghg.liminal-code.com/#descargar` | URL mostrada a los jugadores |
| `ghg_prefix` | `[GHG]` | Etiqueta de los mensajes |

Ejemplo en `amxmodx/configs/amxx.cfg`:

```cfg
ghg_mode 2
ghg_enforce_nosteam 0
ghg_download_url "https://ghg.liminal-code.com/#descargar"
ghg_prefix "[GHG]"
```

## Comandos

| Comando | Acceso | Descripción |
| --- | --- | --- |
| `say /ghg` | Todos | Estado del anticheat y lista de jugadores |
| `say /anticheat` | Todos | Alias de `/ghg` |
| `say /obligar` | `ADMIN_KICK` | Menú para obligar o liberar a un jugador |
| `ghg_mode <0\|1\|2>` | Consola del servidor | Cambia el modo |

## Cómo funciona

1. Al entrar un jugador, se registra su SteamID (o IP si no hay SteamID).
2. A los 2 s recibe la bienvenida con el enlace de descarga.
3. A los 4 s el plugin envía `alias` al cliente y espera 8 s.
4. `client_command` marca al jugador como verificado cuando responde.
5. Si no verificó:
   - modo `1`: expulsa;
   - modo `2`: avisa a todos y recuerda al jugador.
6. El aviso de ingreso indica si el jugador es **Steam** o **No-Steam** y si el anticheat está **ON** u **OFF**. En No-Steam solo cambia el mensaje; no se aplica el modo ni el kick.
7. Los jugadores No-Steam se omiten salvo que `ghg_enforce_nosteam` sea `1`.

La lista de obligados se guarda en `amxmodx/logs/ghg_obligados.log`.

## Compilar

Con el compilador de AMX Mod X (`amxxpc.exe`):

```powershell
amxxpc.exe ghg_anticheat.sma
```

El proyecto se compiló con `amxxpc` 1.10.0-git5490. También se puede usar el compilador online de AMX Mod X.

## Límites de seguridad

- La verificación es de **presencia**, no criptográfica. Un CS 1.6 normal también responde `alias`, aunque no tenga GHG instalado.
- El flujo es idéntico al de `torneo.sma`: `client_cmd(id, "alias")` y marca en `client_command`. Todo el plugin está adaptado a GHG: prefijo `[GHG]`, cvar `ghg_mode`, comandos `/ghg` y `/obligar`, URL `ghg.liminal-code.com` y log `ghg_obligados.log`.
- El análisis real lo hace `GHG.AntiCheat.exe` y lo reporta al backend.
- El plugin no puede detectar cheats por sí solo ni impedir que un jugador cierre el anticheat después de verificar.
- Para exigir que la app esté abierta haría falta un canal dentro de `hl.exe`, con riesgo de VAC en Steam.

## Referencia

El flujo de verificación está inspirado en `torneo.sma` (`client_cmd(id, "alias")` + `client_command`), adaptado a GHG AntiCheat con menús, modo obligatorio y registro de obligados.
