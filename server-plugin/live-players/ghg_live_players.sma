/*
 * GHG Live Players · plugin AMXX independiente
 *
 * Solo reporta nombres y frags de los jugadores al backend de GHG.
 * NO verifica anticheat, NO abre menus, NO kickea y NO toca
 * ghg_anticheat.amxx. Se puede cargar y descargar sin afectar el
 * plugin de anticheat.
 *
 * Reporta:
 *  - al entrar un jugador
 *  - al salir un jugador
 *  - cada 45 segundos (server_frame), incluso con el servidor vacio
 *
 * No usa set_task ni Trie: evita los errores de AMXX 1.9.
 *
 * Cvars:
 *   ghg_live_enabled   1 = reportar · 0 = desactivado
 *   ghg_live_host      host del backend
 *   ghg_live_port      puerto HTTP
 *   ghg_live_address   IP:puerto publica de ESTE servidor
 *   ghg_live_key       API key del backend
 */

#include <amxmodx>
#include <engine>
#include <sockets>

#define REPORT_PATH "/api/v1/servers/players"
#define REPORT_PERIOD 45.0
#define MAX_REPORT_PLAYERS 40

#if !defined GHG_SERVER_ADDRESS
    #define GHG_SERVER_ADDRESS ""
#endif

#if !defined GHG_API_KEY
    #define GHG_API_KEY ""
#endif

new Float:g_lastReport
new g_sending
new bool:g_reportPending

public plugin_init()
{
    register_plugin("GHG Live Players", "1.0.0", "Gran Hermano Gaming")

    register_cvar("ghg_live_enabled", "1")
    register_cvar("ghg_live_host", "api.ghg.liminal-code.com")
    register_cvar("ghg_live_port", "80")
    register_cvar("ghg_live_address", GHG_SERVER_ADDRESS)
    register_cvar("ghg_live_key", GHG_API_KEY)

    register_srvcmd("ghg_live_send", "cmdSendReport")

    new address[64]
    new embedded[64] = GHG_SERVER_ADDRESS
    if (embedded[0])
        copy(address, charsmax(address), embedded)
    else
        get_cvar_string("ghg_live_address", address, charsmax(address))

    if (address[0])
        server_print("[GHG-LIVE] BUILD 1.0.0 | Servidor: %s", address)
    else
        server_print("[GHG-LIVE] BUILD 1.0.0 | Servidor: SIN CONFIGURAR")
}

public server_frame()
{
    if (!get_cvar_num("ghg_live_enabled"))
        return

    // Junta varios join/leave seguidos y manda uno solo 3 segundos despues.
    if (g_reportPending && get_gametime() - g_lastReport >= 3.0)
    {
        g_reportPending = false
        SendReport()
        return
    }

    if (get_gametime() - g_lastReport >= REPORT_PERIOD)
        SendReport()
}

public client_putinserver(id)
{
    if (is_user_bot(id) || is_user_hltv(id))
        return PLUGIN_CONTINUE

    g_reportPending = true
    return PLUGIN_CONTINUE
}

public client_disconnected(id)
{
    g_reportPending = true
}

public cmdSendReport(id)
{
    SendReport()
    server_print("[GHG-LIVE] Reporte enviado manualmente.")
    return PLUGIN_HANDLED
}

stock SendReport()
{
    g_lastReport = get_gametime()

    if (!get_cvar_num("ghg_live_enabled"))
        return

    if (g_sending)
        return

    new key[96]
    new embeddedKey[96] = GHG_API_KEY
    if (embeddedKey[0])
        copy(key, charsmax(key), embeddedKey)
    else
        get_cvar_string("ghg_live_key", key, charsmax(key))

    if (!key[0])
        return

    new host[96]
    get_cvar_string("ghg_live_host", host, charsmax(host))
    if (!host[0])
        return

    new address[64]
    new embeddedAddress[64] = GHG_SERVER_ADDRESS
    if (embeddedAddress[0])
        copy(address, charsmax(address), embeddedAddress)
    else
        get_cvar_string("ghg_live_address", address, charsmax(address))

    if (!address[0])
        BuildAddress(address, charsmax(address))
    if (!address[0])
        return

    new port = get_cvar_num("ghg_live_port")
    if (port <= 0 || port > 65535)
        port = 80

    new body[3072]
    BuildReportBody(body, charsmax(body), address)
    if (!body[0])
        return

    new request[3584]
    formatex(request, charsmax(request),
        "POST %s HTTP/1.1^r^nHost: %s^r^nUser-Agent: GHG-LIVE-AMXX/1.0^r^nAccept: */*^r^nContent-Type: application/json^r^nX-GHG-Key: %s^r^nContent-Length: %d^r^nConnection: close^r^n^r^n%s",
        REPORT_PATH, host, key, strlen(body), body)

    g_sending = 1

    new error
    new socket = socket_open(host, port, SOCKET_TCP, error)
    if (socket <= 0)
    {
        g_sending = 0
        log_amx("[GHG-LIVE] No se pudo abrir conexion con %s (error %d).", host, error)
        return
    }

    new sent = socket_send(socket, request, strlen(request))
    socket_close(socket)
    g_sending = 0

    if (sent < 0)
        log_amx("[GHG-LIVE] Fallo el envio de la lista de jugadores.")
}

stock BuildReportBody(body[], len, const address[])
{
    new hostname[128], map[64]
    get_cvar_string("hostname", hostname, charsmax(hostname))
    get_mapname(map, charsmax(map))

    new safeHost[256], safeMap[128]
    JsonEscape(hostname, safeHost, charsmax(safeHost))
    JsonEscape(map, safeMap, charsmax(safeMap))

    formatex(body, len,
        "{^"address^":^"%s^",^"hostname^":^"%s^",^"map^":^"%s^",^"maxPlayers^":%d,^"players^":[",
        address, safeHost, safeMap, get_maxplayers())

    new players[32], count
    get_players(players, count, "ch")

    new total
    for (new i = 0; i < count && total < MAX_REPORT_PLAYERS; i++)
    {
        new id = players[i]
        if (is_user_bot(id) || is_user_hltv(id))
            continue

        new name[32]
        get_user_name(id, name, charsmax(name))
        if (!name[0])
            continue

        new safeName[96], piece[160]
        JsonEscape(name, safeName, charsmax(safeName))
        formatex(piece, charsmax(piece), "%s{^"name^":^"%s^",^"frags^":%d}",
            total > 0 ? "," : "", safeName, get_user_frags(id))

        if (strlen(body) + strlen(piece) + 8 >= len)
            break

        add(body, len, piece)
        total++
    }

    add(body, len, "]}")
    return total
}

stock BuildAddress(out[], len)
{
    new ip[32], port[8]
    get_cvar_string("ip", ip, charsmax(ip))
    get_cvar_string("port", port, charsmax(port))

    if (!ip[0] || equal(ip, "0.0.0.0") || !port[0])
    {
        copy(out, len, "")
        return
    }

    formatex(out, len, "%s:%s", ip, port)
}

stock JsonEscape(const src[], dest[], len)
{
    new j
    for (new i = 0; src[i] != 0 && j < len - 2; i++)
    {
        new c = src[i]

        if (c == 34 || c == 92)
        {
            dest[j++] = 92
            dest[j++] = c
        }
        else if (c < 32)
        {
            dest[j++] = ' '
        }
        else
        {
            dest[j++] = c
        }
    }
    dest[j] = 0
}
