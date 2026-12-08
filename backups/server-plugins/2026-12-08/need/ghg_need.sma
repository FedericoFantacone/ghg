/*
 * GHG Need ÃƒÆ’Ã¢â‚¬Å¡Ãƒâ€šÃ‚Â· plugin AMXX independiente
 *
 * Comando /ghgneed: avisa a los otros dos servidores que faltan
 * jugadores para completar el mix (5v5 = 10).
 *
 * NO toca ghg_anticheat.amxx ni ghg_live_players.amxx.
 *
 * Flujo:
 *  1. El jugador escribe /ghgneed.
 *  2. El plugin cuenta CT+TT (sin SPEC) y manda el pedido al Worker.
 *  3. El Worker encola el mensaje para los otros dos servidores.
 *  4. Cada plugin consulta su cola cada 5 segundos y lo muestra en chat.
 *
 * Cvars:
 *   ghg_need_target    10 = jugadores para el mix
 *   ghg_need_cooldown  60 = segundos entre pedidos por servidor
 *   ghg_need_admin     0 = todos ÃƒÆ’Ã¢â‚¬Å¡Ãƒâ€šÃ‚Â· 1 = solo ADMIN_KICK
 *
 * Comandos:
 *   say /ghgneed
 *   ghg_need_poll      (consola) fuerza una consulta
 */

#include <amxmodx>
#include <engine>
#include <sockets>

#pragma dynamic 32768

#define NEED_HOST "api.granhermanogaming.com"
#define NEED_PORT 8080
#define POLL_PERIOD 5.0
#define CONNECT_TIMEOUT 10.0
#define RESPONSE_TIMEOUT 5.0
#define PLUGIN "GHG Need"

#if !defined GHG_API_IP
    #define GHG_API_IP "104.21.74.198"
#endif

#if !defined GHG_SERVER_ADDRESS
    #define GHG_SERVER_ADDRESS ""
#endif

#if !defined GHG_API_KEY
    #define GHG_API_KEY ""
#endif

new Float:g_lastNeed = -1000.0
new Float:g_lastPoll
new Float:g_socketStart
new Float:g_responseStart

new g_socket
new bool:g_awaitResponse
new bool:g_isPoll
new bool:g_postPending

new g_address[64]
new g_key[96]

new g_request[1024]
new g_requestLen
new g_postBody[256]
new g_response[2048]
new g_responseLen
new g_chunk[512]

public plugin_init()
{
    register_plugin("GHG Need", "1.0.5", "Gran Hermano Gaming")

    register_cvar("ghg_need_target", "10")
    register_cvar("ghg_need_cooldown", "60")
    register_cvar("ghg_need_admin", "0")
    register_cvar("ghg_need_address", GHG_SERVER_ADDRESS)
    register_cvar("ghg_need_key", GHG_API_KEY)

    register_clcmd("say /ghgneed", "cmdNeed")
    register_clcmd("say_team /ghgneed", "cmdNeed")
    register_srvcmd("ghg_need_poll", "cmdForcePoll")
    register_srvcmd("ghg_need_test", "cmdNeedTest")

    new embedded[64] = GHG_SERVER_ADDRESS
    if (embedded[0])
        copy(g_address, charsmax(g_address), embedded)
    else
        get_cvar_string("ghg_need_address", g_address, charsmax(g_address))

    new embeddedKey[96] = GHG_API_KEY
    if (embeddedKey[0])
        copy(g_key, charsmax(g_key), embeddedKey)
    else
        get_cvar_string("ghg_need_key", g_key, charsmax(g_key))

    if (g_address[0])
        server_print("[GHG-NEED] BUILD 1.0.5 | Servidor: %s | Cola cada 5s", g_address)
    else
        server_print("[GHG-NEED] BUILD 1.0.5 | Servidor: SIN CONFIGURAR")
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

public client_PreThink(id)
{
    Tick()
}

public cmdForcePoll(id)
{
    g_lastPoll = 0.0
    TraceStep("consulta forzada desde consola")
    return PLUGIN_HANDLED
}

public cmdNeedTest(id)
{
    if (!g_address[0] || !g_key[0])
    {
        server_print("[GHG-NEED] El plugin no esta configurado.")
        return PLUGIN_HANDLED
    }

    new target = get_cvar_num("ghg_need_target")
    if (target < 2)
        target = 10

    new count = CountMixPlayers()
    if (count >= target)
        count = target - 1

    formatex(g_postBody, charsmax(g_postBody),
        "{^"from^":^"%s^",^"player^":^"TEST^",^"players^":%d,^"target^":%d}",
        g_address, count, target)

    g_lastNeed = get_gametime()
    g_postPending = true

    server_print("[GHG-NEED] Prueba encolada: %d/%d. Los otros servidores deben mostrar el mensaje en 5-10s.", count, target)
    return PLUGIN_HANDLED
}

stock Tick()
{
    PollSocket()

    if (g_socket > 0)
        return

    if (g_postPending)
    {
        g_postPending = false
        StartPost()
        return
    }

    if (get_gametime() - g_lastPoll >= POLL_PERIOD)
    {
        g_lastPoll = get_gametime()
        BuildPollRequest()
        StartRequest(true)
    }
}

public cmdNeed(id)
{
    if (get_cvar_num("ghg_need_admin") && !(get_user_flags(id) & ADMIN_KICK))
    {
        client_print_color(id, print_team_default, "^4[GHG-NEED]^1 No tenes permiso para usar este comando.")
        return PLUGIN_HANDLED
    }

    new cooldown = get_cvar_num("ghg_need_cooldown")
    if (cooldown < 10)
        cooldown = 10

    if (g_lastNeed > 0.0 && get_gametime() - g_lastNeed < cooldown)
    {
        client_print_color(id, print_team_default, "^4[GHG-NEED]^1 Espera unos segundos antes de volver a pedir.")
        return PLUGIN_HANDLED
    }

    if (!g_address[0] || !g_key[0])
    {
        client_print_color(id, print_team_default, "^4[GHG-NEED]^1 El plugin no esta configurado.")
        return PLUGIN_HANDLED
    }

    new target = get_cvar_num("ghg_need_target")
    if (target < 2)
        target = 10

    new count = CountMixPlayers()
    if (count >= target)
    {
        client_print_color(id, print_team_default,
            "^4[GHG-NEED]^1 El mix ya esta completo ^4(%d/%d)^1.", count, target)
        return PLUGIN_HANDLED
    }

    new name[32]
    get_user_name(id, name, charsmax(name))

    // Evita que un nombre con ^ inyecte codigos de color.
    for (new i = 0; name[i] != 0; i++)
        if (name[i] == 94)
            name[i] = ' ';

    new safeName[96]
    JsonEscape(name, safeName, charsmax(safeName))

    formatex(g_postBody, charsmax(g_postBody),
        "{^"from^":^"%s^",^"player^":^"%s^",^"players^":%d,^"target^":%d}",
        g_address, safeName, count, target)

    g_lastNeed = get_gametime()
    g_postPending = true

    new missing = target - count

    // Confirmacion para todo el servidor que lo envia (3 veces, igual que el aviso).
    if (missing == 1)
    {
        for (new repeat = 0; repeat < 3; repeat++)
            client_print_color(0, print_team_default,
                "^4[GHG-NEED]^1 ^4^"%s^"^1 PIDIO JUGADORES A LOS OTROS SERVIDORES. FALTA ^4 1^1 PARA EL MIX ^4(%d/%d)^1.",
                name, count, target)
    }
    else
    {
        for (new repeat = 0; repeat < 3; repeat++)
            client_print_color(0, print_team_default,
                "^4[GHG-NEED]^1 ^4^"%s^"^1 PIDIO JUGADORES A LOS OTROS SERVIDORES. FALTAN ^4 %d^1 PARA EL MIX ^4(%d/%d)^1.",
                name, missing, count, target)
    }

    return PLUGIN_HANDLED
}

stock CountMixPlayers()
{
    new players[32], count, total
    get_players(players, count, "ch")

    for (new i = 0; i < count; i++)
    {
        new id = players[i]
        if (is_user_bot(id) || is_user_hltv(id))
            continue

        // Cuentan CT, TT y SPEC: los que esperan en spec tambien suman.
        total++
    }

    return total
}

stock StartPost()
{
    formatex(g_request, charsmax(g_request),
        "POST /api/v1/need HTTP/1.1^r^nHost: %s^r^nUser-Agent: GHG-NEED-AMXX/1.0^r^nAccept: */*^r^nContent-Type: application/json^r^nX-GHG-Key: %s^r^nContent-Length: %d^r^nConnection: close^r^n^r^n%s",
        NEED_HOST, g_key, strlen(g_postBody), g_postBody)

    StartRequest(false)
}

stock BuildPollRequest()
{
    formatex(g_request, charsmax(g_request),
        "GET /api/v1/need/poll?server=%s HTTP/1.1^r^nHost: %s^r^nUser-Agent: GHG-NEED-AMXX/1.0^r^nAccept: */*^r^nX-GHG-Key: %s^r^nConnection: close^r^n^r^n",
        g_address, NEED_HOST, g_key)
}

stock StartRequest(bool:isPoll)
{
    g_isPoll = isPoll
    g_requestLen = strlen(g_request)
    g_responseLen = 0
    g_response[0] = 0
    g_awaitResponse = false

    if (g_requestLen < 10)
        return

    new error
    g_socket = socket_open(GHG_API_IP, NEED_PORT, SOCKET_TCP, error, SOCK_NON_BLOCKING)
    if (g_socket <= 0)
    {
        g_socket = 0
        log_amx("[GHG-NEED] No se pudo crear el socket (error %d).", error)
        return
    }

    g_socketStart = get_gametime()
}

stock PollSocket()
{
    if (g_socket <= 0)
        return

    if (g_awaitResponse)
    {
        if (get_gametime() - g_responseStart > RESPONSE_TIMEOUT)
        {
            HandleResponse()
            socket_close(g_socket)
            g_socket = 0
            g_awaitResponse = false
            return
        }

        if (!socket_is_readable(g_socket, 0))
            return

        new len = socket_recv(g_socket, g_chunk, charsmax(g_chunk))
        if (len > 0)
        {
            if (g_responseLen + len < charsmax(g_response))
            {
                for (new i = 0; i < len; i++)
                    g_response[g_responseLen + i] = g_chunk[i]
                g_responseLen += len
                g_response[g_responseLen] = 0
            }
            return
        }

        // El servidor cerro la conexion: ya tenemos la respuesta completa.
        HandleResponse()
        socket_close(g_socket)
        g_socket = 0
        g_awaitResponse = false
        return
    }

    if (get_gametime() - g_socketStart > CONNECT_TIMEOUT)
    {
        socket_close(g_socket)
        g_socket = 0
        log_amx("[GHG-NEED] Timeout de conexion con Cloudflare.")
        return
    }

    if (!socket_is_writable(g_socket, 0))
        return

    new sent = socket_send(g_socket, g_request, g_requestLen)
    if (sent <= 0)
    {
        socket_close(g_socket)
        g_socket = 0
        log_amx("[GHG-NEED] Fallo el envio.")
        return
    }

    if (sent < g_requestLen)
    {
        for (new i = 0; i < g_requestLen - sent; i++)
            g_request[i] = g_request[i + sent]

        g_requestLen -= sent
        return
    }

    g_awaitResponse = true
    g_responseStart = get_gametime()
}

stock HandleResponse()
{
    if (g_responseLen <= 0)
        return

    if (!g_isPoll)
    {
        server_print("[GHG-NEED] Pedido enviado al backend.")
        return
    }

    new bodyStart = -1
    for (new i = 0; i <= g_responseLen - 4; i++)
    {
        if (g_response[i] == 13 && g_response[i + 1] == 10 &&
            g_response[i + 2] == 13 && g_response[i + 3] == 10)
        {
            bodyStart = i + 4
            break
        }
    }

    if (bodyStart < 0)
        return

    new body[1024]
    copy(body, charsmax(body), g_response[bodyStart])
    if (!body[0])
        return

    new offset
    new line[256]
    new bodyLen = strlen(body)

    while (offset < bodyLen)
    {
        new next = split_string(body[offset], "^n", line, charsmax(line))
        if (next == -1)
        {
            copy(line, charsmax(line), body[offset])
            offset = bodyLen
        }
        else
        {
            offset += next
        }

        new lineLen = strlen(line)
        if (lineLen > 0 && line[lineLen - 1] == 13)
            line[lineLen - 1] = 0

        if (line[0])
        {
            ShowNeedLine(line)
            server_print("[GHG-NEED] Recibido: %s", line)
        }
    }
}

stock ShowNeedLine(const line[])
{
    new tagStart = -1
    new tagEnd = -1
    new seenClose = 0

    for (new i = 0; line[i] != 0; i++)
    {
        if (line[i] == ']')
        {
            seenClose++
            if (seenClose == 2)
            {
                tagEnd = i
                break
            }
        }
        else if (line[i] == '[' && seenClose == 1 && tagStart == -1)
        {
            tagStart = i
        }
    }

    new tag[64]
    new rest[192]

    if (tagStart > 0 && tagEnd > tagStart)
    {
        new j
        for (new i = tagStart; i <= tagEnd && j < charsmax(tag) - 1; i++)
            tag[j++] = line[i]
        tag[j] = 0

        new k
        for (new i = tagEnd + 1; line[i] != 0 && k < charsmax(rest) - 1; i++)
            rest[k++] = line[i]
        rest[k] = 0

        new p = 0
        while (rest[p] == ' ')
            p++

        for (new repeat = 0; repeat < 3; repeat++)
            client_print_color(0, print_team_default, "^4[GHG-NEED]^1 ^4%s^1 %s", tag, rest[p])
    }
    else
    {
        for (new repeat = 0; repeat < 3; repeat++)
            client_print_color(0, print_team_default, "%s", line)
    }
}

stock TraceStep(const text[])
{
    server_print("[GHG-NEED] %s", text)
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




