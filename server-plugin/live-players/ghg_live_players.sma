/*
 * GHG Live Players Ãƒâ€šÃ‚Â· plugin AMXX independiente
 *
 * Solo reporta nombres y frags de los jugadores al backend de GHG.
 * NO verifica anticheat, NO abre menus, NO kickea y NO toca
 * ghg_anticheat.amxx.
 *
 * El envio HTTP es NO BLOQUEANTE: se conecta a una IP numerica de
 * Cloudflare y el socket se atiende desde server_frame. Asi el servidor
 * nunca se queda esperando una conexion y los jugadores pueden entrar.
 *
 * Reporta al entrar/salir (con 3s de debounce) y cada 45 segundos.
 *
 * Cvars:
 *   ghg_live_enabled   1 = reportar Ãƒâ€šÃ‚Â· 0 = desactivado
 *   ghg_live_host      dominio para el header Host
 *   ghg_live_ip        IP de Cloudflare para conectar (sin DNS)
 *   ghg_live_port      puerto HTTP
 *   ghg_live_address   IP:puerto publica de ESTE servidor
 *   ghg_live_key       API key del backend
 */

#include <amxmodx>
#include <engine>
#include <sockets>

// El cuerpo del JSON y el request son grandes. En AMXX cada celda son
// 4 bytes: arrays locales de 3 KB se comen el stack y lo corrompen.
// Se usan globales y se amplia el stack/heap.
#pragma dynamic 32768

#define REPORT_PATH "/api/v1/servers/players"
#define REPORT_PERIOD 45.0
#define MAX_REPORT_PLAYERS 40
#define CONNECT_TIMEOUT 10.0
#define PLUGIN "GHG Live Players"

// IP anycast de Cloudflare para api.granhermanogaming.com.
// Se usa para conectar sin resolver DNS.
#if !defined GHG_API_IP
    #define GHG_API_IP "104.21.74.198"
#endif

#if !defined GHG_SERVER_ADDRESS
    #define GHG_SERVER_ADDRESS ""
#endif

#if !defined GHG_API_KEY
    #define GHG_API_KEY ""
#endif

new Float:g_lastReport
new bool:g_reportPending
new g_socket
new Float:g_socketStart
new g_request[3584]
new g_requestLen
new g_body[3072]
new g_scoreCT
new g_scoreTT
new bool:g_awaitResponse
new Float:g_responseStart
new g_response[512]

public plugin_init()
{
    register_plugin("GHG Live Players", "1.1.3", "Gran Hermano Gaming")

    register_cvar("ghg_live_enabled", "1")
    register_cvar("ghg_live_host", "api.granhermanogaming.com")
    register_cvar("ghg_live_ip", GHG_API_IP)
    register_cvar("ghg_live_port", "8080")
    register_cvar("ghg_live_address", GHG_SERVER_ADDRESS)
    register_cvar("ghg_live_key", GHG_API_KEY)

    register_srvcmd("ghg_live_send", "cmdSendReport")
    register_event("TeamScore", "EventTeamScore", "a")

    new address[64]
    new embedded[64] = GHG_SERVER_ADDRESS
    if (embedded[0])
        copy(address, charsmax(address), embedded)
    else
        get_cvar_string("ghg_live_address", address, charsmax(address))

    if (address[0])
        server_print("[GHG-LIVE] BUILD 1.1.3 | Servidor: %s | HTTP no bloqueante", address)
    else
        server_print("[GHG-LIVE] BUILD 1.1.3 | Servidor: SIN CONFIGURAR")

    new embeddedKey[96] = GHG_API_KEY
    if (embeddedKey[0])
        server_print("[GHG-LIVE] Key embebida: OK")
    else
        server_print("[GHG-LIVE] Key embebida: FALTA")
}

public plugin_cfg()
{
    if (is_plugin_loaded("Pause Plugins") != -1)
        server_cmd("amx_pausecfg add ^"%s^"", PLUGIN)
}

public server_frame()
{
    Tick()
}

// Refuerzo: si server_frame no se dispara en este hosting,
// client_PreThink hace el mismo trabajo mientras haya jugadores.
public client_PreThink(id)
{
    Tick()
}

stock Tick()
{
    PollSocket()

    if (!get_cvar_num("ghg_live_enabled"))
        return

    // Un solo envio a la vez.
    if (g_socket > 0)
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

public EventTeamScore()
{
    new team[16]
    read_data(1, team, charsmax(team))

    if (team[0] == 'C' || team[0] == 'c')
        g_scoreCT = read_data(2)
    else
        g_scoreTT = read_data(2)

    // Refresca la web apenas termina la ronda, sin esperar los 45s.
    g_reportPending = true
}

public cmdSendReport(id)
{
    if (g_socket > 0)
        g_reportPending = true
    else
        SendReport()

    server_print("[GHG-LIVE] Reporte solicitado.")
    return PLUGIN_HANDLED
}

stock PollSocket()
{
    if (g_socket <= 0)
        return

    // Esperando la respuesta HTTP de Cloudflare.
    if (g_awaitResponse)
    {
        if (get_gametime() - g_responseStart > 5.0)
        {
            socket_close(g_socket)
            g_socket = 0
            g_awaitResponse = false
            server_print("[GHG-LIVE] Sin respuesta de Cloudflare.")
            return
        }

        if (!socket_is_readable(g_socket, 0))
            return

        new len = socket_recv(g_socket, g_response, charsmax(g_response))
        if (len > 0)
        {
            new end
            while (end < len && g_response[end] != 13 && g_response[end] != 10)
                end++
            g_response[end] = 0
            server_print("[GHG-LIVE] Respuesta: %s", g_response)
        }
        else
        {
            server_print("[GHG-LIVE] Conexion cerrada sin respuesta.")
        }

        socket_close(g_socket)
        g_socket = 0
        g_awaitResponse = false
        return
    }

    if (get_gametime() - g_socketStart > CONNECT_TIMEOUT)
    {
        socket_close(g_socket)
        g_socket = 0
        server_print("[GHG-LIVE] Timeout de conexion con Cloudflare.")
        log_amx("[GHG-LIVE] Timeout de conexion con Cloudflare.")
        return
    }

    if (!socket_is_writable(g_socket, 0))
        return

    new sent = socket_send(g_socket, g_request, g_requestLen)
    if (sent <= 0)
    {
        socket_close(g_socket)
        g_socket = 0
        server_print("[GHG-LIVE] Fallo el envio de la lista.")
        log_amx("[GHG-LIVE] Fallo el envio de la lista de jugadores.")
        return
    }

    // En un socket no bloqueante el envio puede ser parcial.
    if (sent < g_requestLen)
    {
        for (new i = 0; i < g_requestLen - sent; i++)
            g_request[i] = g_request[i + sent]

        g_requestLen -= sent
        server_print("[GHG-LIVE] Envio parcial: %d bytes, quedan %d", sent, g_requestLen)
        return
    }

    server_print("[GHG-LIVE] Enviado: %d bytes, esperando respuesta", sent)
    g_awaitResponse = true
    g_responseStart = get_gametime()
}

stock SendReport()
{
    if (g_socket > 0)
        return

    g_lastReport = get_gametime()

    if (!get_cvar_num("ghg_live_enabled"))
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

    new ip[64]
    copy(ip, charsmax(ip), GHG_API_IP)

    new port = get_cvar_num("ghg_live_port")
    if (port <= 0 || port > 65535)
        port = 8080

    new total = BuildReportBody(g_body, charsmax(g_body), address)
    if (!g_body[0])
        return

    server_print("[GHG-LIVE] Reporte: %d jugadores -> %s:%d (Host: %s)", total, ip, port, host)

    formatex(g_request, charsmax(g_request),
        "POST %s HTTP/1.1^r^nHost: %s^r^nUser-Agent: GHG-LIVE-AMXX/1.0^r^nAccept: */*^r^nContent-Type: application/json^r^nX-GHG-Key: %s^r^nContent-Length: %d^r^nConnection: close^r^n^r^n%s",
        REPORT_PATH, host, key, strlen(g_body), g_body)
    g_requestLen = strlen(g_request)

    if (g_requestLen < 50)
    {
        server_print("[GHG-LIVE] Request invalido (%d bytes), no se envia.", g_requestLen)
        return
    }

    new error
    g_socket = socket_open(ip, port, SOCKET_TCP, error, SOCK_NON_BLOCKING)
    if (g_socket <= 0)
    {
        g_socket = 0
        log_amx("[GHG-LIVE] No se pudo crear el socket (error %d).", error)
        return
    }

    g_socketStart = get_gametime()
}

stock BuildReportBody(body[], len, const address[])
{
    new hostname[128], map[64]
    get_cvar_string("hostname", hostname, charsmax(hostname))
    get_mapname(map, charsmax(map))

    // Competitive_Maker reinicia el score del juego en el cambio de lado.
    // El acumulado real esta en el hostname: [TT 13 - 13 CT].
    new scoreCT = g_scoreCT
    new scoreTT = g_scoreTT
    new hostCT, hostTT
    if (ParseHostnameScore(hostname, hostCT, hostTT))
    {
        scoreCT = hostCT
        scoreTT = hostTT
    }

    new safeHost[256], safeMap[128]
    JsonEscape(hostname, safeHost, charsmax(safeHost))
    JsonEscape(map, safeMap, charsmax(safeMap))

    formatex(body, len,
        "{^"address^":^"%s^",^"hostname^":^"%s^",^"map^":^"%s^",^"maxPlayers^":%d,^"scoreCT^":%d,^"scoreTT^":%d,^"players^":[",
        address, safeHost, safeMap, get_maxplayers(), scoreCT, scoreTT)

    // Recorrer los slots directamente. En algunos hostings get_players()
    // devolvio 0 aunque hubiera jugadores reales conectados; esta misma
    // forma de recorrer ya funciona en Mix Log.
    new total
    new maxSlots = get_maxplayers()
    if (maxSlots <= 0) maxSlots = 32

    for (new id = 1; id <= maxSlots && total < MAX_REPORT_PLAYERS; id++)
    {
        if (!is_user_connected(id))
            continue
        if (is_user_bot(id) || is_user_hltv(id))
            continue

        new name[32]
        get_user_name(id, name, charsmax(name))
        if (!name[0])
            continue

        new team[8]
        GetTeamName(id, team, charsmax(team))

        new safeName[96], piece[256]
        JsonEscape(name, safeName, charsmax(safeName))
        formatex(piece, charsmax(piece),
            "%s{^"name^":^"%s^",^"frags^":%d,^"deaths^":%d,^"team^":^"%s^"}",
            total > 0 ? "," : "", safeName, get_user_frags(id), get_user_deaths(id), team)

        if (strlen(body) + strlen(piece) + 8 >= len)
            break

        add(body, len, piece)
        total++
    }

    add(body, len, "]}")
    return total
}

stock GetTeamName(id, out[], len)
{
    switch (get_user_team(id))
    {
        case 1: copy(out, len, "TT")
        case 2: copy(out, len, "CT")
        default: copy(out, len, "SPEC")
    }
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

// Competitive_Maker muestra el acumulado en el hostname:
//   "#2 ... [MIX NO RECOIL] [TT 13 - 13 CT]"
// El score del juego se reinicia al cambiar de lado, el hostname no.
stock bool:ParseHostnameScore(const hostname[], &scoreCT, &scoreTT)
{
    new found = -1

    for (new i = 0; hostname[i] != 0; i++)
    {
        if (hostname[i] == '[' &&
            hostname[i + 1] != 0 && hostname[i + 2] != 0 &&
            (hostname[i + 1] == 'T' || hostname[i + 1] == 't') &&
            (hostname[i + 2] == 'T' || hostname[i + 2] == 't'))
        {
            found = i
        }
    }

    if (found == -1)
        return false

    new index = found + 3
    new tt = ParseScoreNumber(hostname, index)
    if (tt < 0)
        return false

    SkipScoreNoise(hostname, index)
    if (hostname[index] != '-')
        return false
    index++

    new ct = ParseScoreNumber(hostname, index)
    if (ct < 0)
        return false

    SkipScoreNoise(hostname, index)
    if ((hostname[index] == 'C' || hostname[index] == 'c') &&
        hostname[index + 1] != 0 &&
        (hostname[index + 1] == 'T' || hostname[index + 1] == 't') &&
        hostname[index + 2] == ']')
    {
        scoreTT = tt
        scoreCT = ct
        return true
    }

    return false
}

stock ParseScoreNumber(const str[], &index)
{
    SkipScoreNoise(str, index)

    new value = 0
    new digits = 0

    while (str[index] >= '0' && str[index] <= '9')
    {
        value = value * 10 + (str[index] - '0')
        index++
        digits++
    }

    return digits > 0 ? value : -1
}

stock SkipScoreNoise(const str[], &index)
{
    while (str[index] == ' ' || (str[index] == '^^' && str[index + 1] >= '0' && str[index + 1] <= '9'))
    {
        if (str[index] == '^^')
            index += 2
        else
            index++
    }
}



