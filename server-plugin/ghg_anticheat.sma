/*
 * GHG AntiCheat Ã‚Â· plugin AMXX para Counter-Strike 1.6
 *
 * Basado en torneo.sma. Verificacion de presencia:
 *  1) La app escribe "setinfo ghg 1" en el config del cliente y el servidor
 *     lo lee con get_user_info (metodo principal).
 *  2) Compatibilidad con el metodo original: el servidor ejecuta "alias" y
 *     escucha el comando de respuesta (ghg_verify) en client_command.
 *
 * Reporte de jugadores en vivo:
 *  Cada 45s (y al entrar/salir alguien) el plugin envia por HTTP la lista de
 *  jugadores al backend de GHG, para que la web muestre nombres y frags.
 *  No requiere abrir puertos en el servidor de juego.
 *
 * Cvars:
 *   ghg_mode            2 = opcional Ã‚Â· 1 = obligatorio Ã‚Â· 0 = desactivado
 *   ghg_download_url    URL de descarga
 *   ghg_prefix          Etiqueta de los mensajes
 *   ghg_status_report   1 = reportar jugadores Ã‚Â· 0 = desactivado
 *   ghg_status_host     host del backend (default api.ghg.liminal-code.com)
 *   ghg_status_port     puerto HTTP (default 80)
 *   ghg_status_address  IP:puerto publica de ESTE servidor (obligatorio)
 *   ghg_status_key      API key del backend (obligatoria para reportar)
 *
 * Comandos:
 *   say /anticheat   Estado y lista de jugadores
 *   say /ghg         Alias de /anticheat
 *   say /obligar     (ADMIN_KICK) Obligar jugador
 *   ghg_mode <0|1|2> Consola del servidor
 */

#include <amxmodx>
#include <amxmisc>
#include <sockets>

#define REPORT_PATH "/api/v1/servers/players"
#define REPORT_DELAY 3.0
#define REPORT_PERIOD 45.0
#define MAX_REPORT_PLAYERS 40

// La build de cada servidor inyecta estos dos valores al compilar.
// Si quedan vacios, se pueden configurar por cvar/archivo .cfg.
#if !defined GHG_SERVER_ADDRESS
    #define GHG_SERVER_ADDRESS ""
#endif

#if !defined GHG_API_KEY
    #define GHG_API_KEY ""
#endif

new Trie:g_tInfo
new bool:g_reportQueued

public plugin_init()
{
    register_plugin("GHG AntiCheat", "1.1.2", "Gran Hermano Gaming")

    g_tInfo = TrieCreate()

    register_cvar("ghg_mode", "2")
    register_cvar("ghg_download_url", "https://ghg.liminal-code.com/#descargar")
    register_cvar("ghg_prefix", "[GHG]")
    register_cvar("ghg_status_report", "1")
    register_cvar("ghg_status_host", "api.ghg.liminal-code.com")
    register_cvar("ghg_status_port", "80")
    register_cvar("ghg_status_address", GHG_SERVER_ADDRESS)
    register_cvar("ghg_status_key", GHG_API_KEY)

    register_clcmd("ghg_verify", "cmdVerify")
    register_clcmd("say /anticheat", "cmdAntiCheat")
    register_clcmd("say_team /anticheat", "cmdAntiCheat")
    register_clcmd("say /ghg", "cmdAntiCheat")
    register_clcmd("say_team /ghg", "cmdAntiCheat")
    register_clcmd("say /obligar", "cmdObligar")
    register_clcmd("say_team /obligar", "cmdObligar")
    register_srvcmd("ghg_mode", "cmdGGMode")

    // Se imprime antes de set_task para confirmar que la build nueva cargÃ³.
    new reportAddress[64]
    new embeddedAddress[64] = GHG_SERVER_ADDRESS
    if (embeddedAddress[0])
        copy(reportAddress, charsmax(reportAddress), embeddedAddress)
    else
        get_cvar_string("ghg_status_address", reportAddress, charsmax(reportAddress))

    if (reportAddress[0])
        server_print("[GHG] BUILD 1.1.2 | Modo: %d | Reporte: %s",
            get_cvar_num("ghg_mode"), reportAddress)
    else
        server_print("[GHG] BUILD 1.1.2 | Modo: %d | Reporte: SIN CONFIGURAR",
            get_cvar_num("ghg_mode"))

    // Primer reporte a los 20s y luego cada 45s.
    set_task(20.0, "TaskReport", 0)
    set_task(REPORT_PERIOD, "TaskReport", 0, "", 0, "b")
}

public plugin_end()
{
    if (g_tInfo != Invalid_Trie)
        TrieDestroy(g_tInfo)
}

public client_putinserver(id)
{
    if (is_user_bot(id) || is_user_hltv(id))
        return PLUGIN_CONTINUE

    SetPlayerState(id, 0)

    set_task(2.0, "welcome_message", id)
    set_task(4.0, "check", id)
    QueueReport()

    return PLUGIN_CONTINUE
}

public client_disconnected(id)
{
    new authid[35]
    get_user_authid(id, authid, charsmax(authid))
    if (g_tInfo != Invalid_Trie && IsUsableAuthId(authid) && TrieKeyExists(g_tInfo, authid))
        TrieDeleteKey(g_tInfo, authid)

    if (!is_user_bot(id) && !is_user_hltv(id))
        QueueReport()
}

public welcome_message(id)
{
    if (!is_user_connected(id))
        return

    new url[192]
    get_cvar_string("ghg_download_url", url, charsmax(url))

    client_print_color(id, print_team_default,
        "^4[GHG]^1 Bienvenido al servidor!")
    client_print_color(id, print_team_default,
        "^1Para una mejor experiencia y seguridad usa ^4GHG AntiCheat^1.")
    client_print_color(id, print_team_default,
        "^3Descarga: ^4%s^1", url)
}

public check(id)
{
    if (!is_user_connected(id))
        return

    // Metodo principal: la app escribe setinfo "ghg" "1" en config.cfg.
    new ghg[4]
    get_user_info(id, "ghg", ghg, charsmax(ghg))
    if (equal(ghg, "1"))
        SetPlayerState(id, 1)

    // Compatibilidad con el metodo alias de torneo.sma.
    client_cmd(id, "alias")

    set_task(10.0, "process_result", id)
}

public cmdVerify(id)
{
    if (is_user_connected(id) && !is_user_bot(id) && !is_user_hltv(id))
        SetPlayerState(id, 1)

    return PLUGIN_CONTINUE
}

public client_command(id)
{
    if (!is_user_connected(id) || is_user_bot(id) || is_user_hltv(id))
        return PLUGIN_CONTINUE

    new cmd[64]
    read_argv(0, cmd, charsmax(cmd))

    if (equal(cmd, "ghg_verify"))
        SetPlayerState(id, 1)

    return PLUGIN_CONTINUE
}

stock bool:IsSteam(id)
{
    new authid[35]
    get_user_authid(id, authid, charsmax(authid))
    return contain(authid, "STEAM_0:") == 0
}

public process_result(id)
{
    if (!is_user_connected(id))
        return

    new result = GetPlayerState(id)
    new name[32]
    new mode = get_cvar_num("ghg_mode")
    new url[192]
    get_cvar_string("ghg_download_url", url, charsmax(url))

    get_user_name(id, name, charsmax(name))

    new authid[35]
    get_user_authid(id, authid, charsmax(authid))
    new bool:obligado = IsUsableAuthId(authid) && IsPlayerObligated(authid)

    if (obligado && result == 0)
    {
        client_print_color(id, print_team_default,
            "^4[GHG]^1 Tenes que usar ^4GHG AntiCheat^1 para ingresar.")
        client_print_color(id, print_team_default,
            "^3Descarga: ^4%s^1", url)
        server_cmd("kick #%d ^"[GHG] AntiCheat obligatorio - Descarga: %s^"",
            get_user_userid(id), url)
        return
    }

    if (!IsSteam(id))
    {
        client_print_color(0, id,
            "^4[GHG]^1 %s ingreso como ^3No-Steam^1 (sin verificacion).", name)
        return
    }

    if (mode == 1 && result == 0)
    {
        server_cmd("kick #%d ^"[GHG] AntiCheat requerido - Descarga: %s^"",
            get_user_userid(id), url)
        client_print_color(0, print_team_default,
            "^4[GHG]^1 %s fue kickeado por no usar el anticheat.", name)
        return
    }

    if (result == 1)
    {
        client_print_color(0, id,
            "^4[GHG]^1 %s se conecto usando ^4[GHG AntiCheat]^3 ON", name)
    }
    else
    {
        if (mode == 1)
            return

        client_print_color(0, id,
            "^4[GHG]^1 %s se conecto ^1sin ^3[GHG AntiCheat]^1 ^2OFF", name)

        if (mode == 2)
            set_task(8.0, "reminder_no_ac", id)
    }
}

public reminder_no_ac(id)
{
    if (!is_user_connected(id)) return

    new url[192]
    get_cvar_string("ghg_download_url", url, charsmax(url))

    client_print_color(id, print_team_default,
        "^4[GHG]^3 Te recomendamos usar GHG AntiCheat para evitar problemas.")
    client_print_color(id, print_team_default,
        "^3Descarga: ^4%s^1", url)
}

public cmdGGMode(id)
{
    if (id != 0)
    {
        server_print("[GHG] Comando solo desde consola del servidor.")
        return PLUGIN_HANDLED
    }

    new arg[8]
    read_argv(1, arg, charsmax(arg))
    new mode = str_to_num(arg)

    if (mode < 0 || mode > 2)
    {
        server_print("[GHG] Uso: ghg_mode <0|1|2>")
        server_print("0 = Desactivado | 1 = Obligatorio | 2 = Opcional")
        return PLUGIN_HANDLED
    }

    set_cvar_num("ghg_mode", mode)
    server_print("[GHG] Modo cambiado a: %d", mode)
    client_print_color(0, print_team_default,
        "^4[GHG]^1 Modo cambiado a ^3%d^1", mode)

    return PLUGIN_HANDLED
}

public cmdAntiCheat(id)
{
    new mode = get_cvar_num("ghg_mode")
    new status[32]

    switch (mode)
    {
        case 0: copy(status, charsmax(status), "DESACTIVADO")
        case 1: copy(status, charsmax(status), "OBLIGATORIO")
        case 2: copy(status, charsmax(status), "OPCIONAL")
    }

    new title[128]
    formatex(title, charsmax(title),
        "\rGHG AntiCheat^n\wEstado: \y%s^n^n", status)

    new menu = menu_create(title, "menu_handler")
    new players[32], pnum
    get_players(players, pnum, "ch")

    client_print_color(id, print_team_default,
        "^4[GHG]^1 AntiCheat ^3%s^1 | %d conectados", status, pnum)

    for (new i = 0; i < pnum; i++)
    {
        new pid = players[i], result, name[32], item[128]
        get_user_name(pid, name, charsmax(name))
        result = GetPlayerState(pid)

        if (result == 1)
            formatex(item, charsmax(item), "\w%s \y[\gANTICHEAT ON\y]", name)
        else
            formatex(item, charsmax(item), "\w%s \y[\rANTICHEAT OFF\y]", name)

        menu_additem(menu, item)
    }

    menu_setprop(menu, MPROP_EXITNAME, "Salir")
    menu_display(id, menu, 0)
    return PLUGIN_HANDLED
}

public menu_handler(id, menu, item)
{
    menu_destroy(menu)
    return PLUGIN_HANDLED
}

stock GetObligadosLog(logfile[], len)
{
    get_localinfo("amxx_logs", logfile, len)
    add(logfile, len, "/ghg_obligados.log")
}

stock bool:IsPlayerObligated(const steamid[])
{
    if (!steamid[0])
        return false

    new logfile[256]
    GetObligadosLog(logfile, charsmax(logfile))
    if (!file_exists(logfile)) return false

    new file = fopen(logfile, "rt")
    if (!file) return false

    new line[256]
    while (!feof(file))
    {
        fgets(file, line, charsmax(line))
        if (line[0] == 0) continue
        if (contain(line, steamid) != -1)
        {
            fclose(file)
            return true
        }
    }
    fclose(file)
    return false
}

public cmdObligar(id)
{
    if (!(get_user_flags(id) & ADMIN_KICK))
        return PLUGIN_HANDLED

    new menu = menu_create("\rGHG^n\wJugadores conectados:", "obligar_handler")
    new players[32], pnum
    get_players(players, pnum, "ch")

    for (new i = 0; i < pnum; i++)
    {
        new pid = players[i], name[32], item[128], info[8], result
        get_user_name(pid, name, charsmax(name))
        result = GetPlayerState(pid)

        new authid[35]
        get_user_authid(pid, authid, charsmax(authid))
        new bool:obligado = IsUsableAuthId(authid) && IsPlayerObligated(authid)

        if (result == 1)
        {
            if (obligado)
                formatex(item, charsmax(item), "\w%s \y[ON] \r[OBLIGADO]", name)
            else
                formatex(item, charsmax(item), "\w%s \y[ON] \d[LIBRE]", name)
        }
        else
        {
            if (obligado)
                formatex(item, charsmax(item), "\w%s \r[OFF] \r[OBLIGADO]", name)
            else
                formatex(item, charsmax(item), "\w%s \r[OFF] \d[LIBRE]", name)
        }

        num_to_str(pid, info, charsmax(info))
        menu_additem(menu, item, info)
    }

    menu_setprop(menu, MPROP_EXITNAME, "Salir")
    menu_display(id, menu, 0)
    return PLUGIN_HANDLED
}

public obligar_handler(id, menu, item)
{
    if (item == MENU_EXIT)
    {
        menu_destroy(menu)
        return PLUGIN_HANDLED
    }

    new data[8], access, callback
    menu_item_getinfo(menu, item, access, data, charsmax(data), _, _, callback)
    menu_destroy(menu)

    new target = str_to_num(data)
    if (!is_user_connected(target))
        return PLUGIN_HANDLED

    new steamid[35], name[32], obligador[32], ip[32]
    get_user_authid(target, steamid, charsmax(steamid))
    get_user_name(target, name, charsmax(name))
    get_user_name(id, obligador, charsmax(obligador))
    get_user_ip(target, ip, charsmax(ip), 1)

    new url[192]
    get_cvar_string("ghg_download_url", url, charsmax(url))

    if (IsPlayerObligated(steamid))
    {
        RemovePlayerObligated(steamid)
        client_print_color(id, print_team_default,
            "^4[GHG]^1 %s ya no esta obligado a usar el anticheat.", name)
    }
    else
    {
        AddPlayerObligated(ip, name, steamid, obligador)
        client_print_color(id, print_team_default,
            "^4[GHG]^1 %s ahora esta obligado a usar GHG AntiCheat.", name)
        client_print_color(target, print_team_default,
            "^4[GHG]^1 Ahora estas obligado a usar GHG AntiCheat.")
        client_print_color(target, print_team_default,
            "^3Descarga: ^4%s^1", url)
    }

    set_task(0.1, "reopen_obligar", id)
    return PLUGIN_HANDLED
}

stock AddPlayerObligated(const ip[], const name[], const steamid[], const obligador[])
{
    new logfile[256]
    GetObligadosLog(logfile, charsmax(logfile))
    new file = fopen(logfile, "at")
    if (!file) return

    new line[256]
    formatex(line, charsmax(line),
        "%s | %s | %s | OBLIGADO POR: %s^n", ip, name, steamid, obligador)
    fputs(file, line)
    fclose(file)
}

stock bool:RemovePlayerObligated(const steamid[])
{
    new logfile[256], tempfile[256]
    GetObligadosLog(logfile, charsmax(logfile))
    formatex(tempfile, charsmax(tempfile), "%s.tmp", logfile)
    if (!file_exists(logfile)) return false

    new file = fopen(logfile, "rt")
    if (!file) return false
    new temp = fopen(tempfile, "wt")
    if (!temp)
    {
        fclose(file)
        return false
    }

    new line[256]
    while (!feof(file))
    {
        fgets(file, line, charsmax(line))
        if (line[0] == 0) continue
        if (contain(line, steamid) != -1) continue
        fputs(temp, line)
    }
    fclose(file)
    fclose(temp)
    delete_file(logfile)
    rename_file(tempfile, logfile, 1)
    return true
}

public reopen_obligar(id)
{
    if (is_user_connected(id))
        cmdObligar(id)
}

stock SteamId(id)
{
    new authid[35]
    get_user_authid(id, authid, charsmax(authid))
    return authid
}

stock bool:IsUsableAuthId(const authid[])
{
    if (!authid[0])
        return false

    if (equal(authid, "STEAM_ID_PENDING") || equal(authid, "VALVE_ID_PENDING"))
        return false

    return true
}

// Evita llamar a TrieSetCell con un handle o un authid invalido.
// Ese era el origen del "Run time error 10 (TrieSetCell)".
stock SetPlayerState(id, value)
{
    if (g_tInfo == Invalid_Trie)
        g_tInfo = TrieCreate()

    if (g_tInfo == Invalid_Trie)
        return

    new authid[35]
    get_user_authid(id, authid, charsmax(authid))
    if (!IsUsableAuthId(authid))
        return

    TrieSetCell(g_tInfo, authid, value)
}

stock GetPlayerState(id)
{
    if (g_tInfo == Invalid_Trie)
        return 0

    new authid[35]
    get_user_authid(id, authid, charsmax(authid))
    if (!IsUsableAuthId(authid))
        return 0

    new value
    TrieGetCell(g_tInfo, authid, value)
    return value
}

/* ============================ Reporte en vivo ============================ */

public TaskReport()
{
    g_reportQueued = false
    SendStatusReport()
}

stock QueueReport()
{
    if (g_reportQueued)
        return

    g_reportQueued = true
    set_task(REPORT_DELAY, "TaskReport")
}

stock SendStatusReport()
{
    if (!get_cvar_num("ghg_status_report"))
        return

    // La build de cada servidor trae la direccion y la key embebidas.
    // Si estan vacias, se leen de las cvars (modo configurable).
    new key[96]
    new embeddedKey[96] = GHG_API_KEY
    if (embeddedKey[0])
        copy(key, charsmax(key), embeddedKey)
    else
        get_cvar_string("ghg_status_key", key, charsmax(key))

    if (!key[0])
        return

    new host[96]
    get_cvar_string("ghg_status_host", host, charsmax(host))
    if (!host[0])
        return

    new address[64]
    new embeddedAddress[64] = GHG_SERVER_ADDRESS
    if (embeddedAddress[0])
        copy(address, charsmax(address), embeddedAddress)
    else
        get_cvar_string("ghg_status_address", address, charsmax(address))

    if (!address[0])
        BuildAddress(address, charsmax(address))
    if (!address[0])
    {
        log_amx("[GHG] Falta ghg_status_address; no se puede reportar la lista.")
        return
    }

    new body[3072]
    BuildReportBody(body, charsmax(body), address)
    if (!body[0])
        return

    new port = get_cvar_num("ghg_status_port")
    if (port <= 0 || port > 65535)
        port = 80

    new request[3584]
    formatex(request, charsmax(request),
        "POST %s HTTP/1.1^r^nHost: %s^r^nUser-Agent: GHG-AMXX/1.1^r^nAccept: */*^r^nContent-Type: application/json^r^nX-GHG-Key: %s^r^nContent-Length: %d^r^nConnection: close^r^n^r^n%s",
        REPORT_PATH, host, key, strlen(body), body)

    new error
    new socket = socket_open(host, port, SOCKET_TCP, error)
    if (socket <= 0)
    {
        log_amx("[GHG] No se pudo abrir conexion con %s (error %d).", host, error)
        return
    }

    new sent = socket_send(socket, request, strlen(request))
    socket_close(socket)

    if (sent < 0)
        log_amx("[GHG] Fallo el envio de la lista de jugadores.")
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

