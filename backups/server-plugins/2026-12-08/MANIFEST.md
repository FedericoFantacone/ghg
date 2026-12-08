# Backup de plugins AMXX · 2026-12-08

Copia de los plugins propios del proyecto (`server-plugin/`). Incluye fuente `.sma` y binario `.amxx` de cada uno.

## Contenido

| Plugin | Versión | Archivos | Tamaño | SHA-256 |
| --- | --- | --- | --- | --- |
| GHG AntiCheat | 1.0.1 | `anticheat/ghg_anticheat.sma` | 12.039 B | `CB7C67D5DF43E3C8B148E3EEB9AAA47D033736A17C6902B8589B1E9ECD35E7DD` |
| GHG AntiCheat | 1.0.1 | `anticheat/ghg_anticheat.amxx` | 7.082 B | `E3C43FD55AFB34EAFD7DF746046CF30278FFCEA15904699946173B89C52872E2` |
| GHG Live Players | 1.1.2 | `live-players/ghg_live_players.sma` | 13.025 B | `4DE50B620C3C1301D25E489ADEF3AB6AEA475FC584974223296480CC7DB99C31` |
| GHG Live Players | 1.1.2 | `live-players/ghg_live_players.amxx` | 9.088 B | `79E773578C635695061E4BF003A408713347240D92E21750B9632EB10BC6C589` |
| GHG Mix Log | 1.0.6 | `mix-log/ghg_mix_log.sma` | 26.173 B | `92C8133F2BD5AAC2401A607E7ED0E1DDED02D6358D02DAA98ECDE30146EE519C` |
| GHG Mix Log | 1.0.6 | `mix-log/ghg_mix_log.amxx` | 13.391 B | `95FEECEB663A90F99768BA849F8F9AB3A7D0AD08C83EA0F9E58D02A9DE633FFF` |
| GHG Need | 1.0.5 | `need/ghg_need.sma` | 12.553 B | `1B0C3AD667EFDBDF682F4E6A51956786D716AF93B5FDA0AC3F7912B53013AE7A` |
| GHG Need | 1.0.5 | `need/ghg_need.amxx` | 8.408 B | `398A8FC2D50F88B0861FDC255201E4FA5B8CEEF8F123B1B2249E664CA5BD1C26` |

## Restaurar

1. Copiar el `.amxx` del plugin a:

```text
cstrike/addons/amxmodx/plugins/<nombre>.amxx
```

2. Verificar que esté en `cstrike/addons/amxmodx/configs/plugins.ini`.
3. Cambiar de mapa o reiniciar el servidor.
4. Para recompilar, usar el `.sma` con `amxxpc.exe` y las mismas definiciones de build (`GHG_SERVER_ADDRESS`, `GHG_API_KEY`) si es una build por servidor.

## Notas

- Los `.amxx` de `server-plugin/` son builds genéricas. Las builds por servidor con IP/API key embebidas viven en los paquetes locales, no en este repo.
- Este backup cubre los plugins propios. Plugins de terceros o específicos del servidor (Competitive_Maker, StatsX personalizado, etc.) se respaldan por separado en el servidor.
- No commitear API keys ni paquetes con claves embebidas.
