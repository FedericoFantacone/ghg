/*
 * GHG AntiCheat · plugin AMXX para Counter-Strike 1.6
 *
 * Basado en torneo.sma. Verificacion de presencia:
 * el servidor envia client_cmd(id, "alias") y espera respuesta en
 * client_command. La app GHG escribe ghg_verify.cfg en la carpeta del juego,
 * que redefine "alias" para enviar "ghg_verify" al servidor.
 *
 * Cvars:
 *   ghg_mode            2 = opcional · 1 = obligatorio · 0 = desactivado
 *   ghg_download_url    URL de descarga
 *   ghg_prefix          Etiqueta de los mensajes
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

new Trie:g_tInfo;
new g_statusEnabled;
new g_statusHost[64];
new g_statusPort;

public plugin_init()
{
    register_plugin("GHG AntiCheat", "1.0.1", "Gran Hermano Gaming")

    g_tInfo = TrieCreate()

    register_cvar("ghg_mode", "2")
    register_cvar("ghg_download_url", "www.granhermanogaming.com")
    register_cvar("ghg_prefix", "[GHG]")
    register_cvar("ghg_status_report", "1")
    register_cvar("ghg_status_host", "127.0.0.1")
    register_cvar("ghg_status_port", "27020")

    register_clcmd("ghg_verify", "cmdVerify")
    register_clcmd("say /anticheat", "cmdAntiCheat")
    register_clcmd("say_team /anticheat", "cmdAntiCheat")
    register_clcmd("say /ghg", "cmdAntiCheat")
    register_clcmd("say_team /ghg", "cmdAntiCheat")
    register_clcmd("say /obligar", "cmdObligar")
    register_clcmd("say_team /obligar", "cmdObligar")
    register_srvcmd("ghg_mode", "cmdGGMode")

    g_statusEnabled = get_cvar_num("ghg_status_report")
    get_cvar_string("ghg_status_host", g_statusHost, charsmax(g_statusHost))
    g_statusPort = get_cvar_num("ghg_status_port")

    set_task(60.0, "StatusSync", 0, _, _, "b")

    server_print("[GHG] Plugin v1.0.1 cargado | Modo: %d", get_cvar_num("ghg_mode"))
}

public plugin_end()
{
    TrieDestroy(g_tInfo)
}

public client_putinserver(id)
{
    if (is_user_bot(id) || is_user_hltv(id))
        return PLUGIN_CONTINUE

    TrieSetCell(g_tInfo, SteamId(id), 0)

    set_task(2.0, "welcome_message", id)
    set_task(4.0, "check", id)

    return PLUGIN_CONTINUE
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

public client_disconnected(id)
{
    if (TrieKeyExists(g_tInfo, SteamId(id)))
        TrieDeleteKey(g_tInfo, SteamId(id))
}

public check(id)
{
    if (!is_user_connected(id))
        return

    // La app escribe setinfo ghg 1 en el config del cliente.
    // Se lee con get_user_info (no requiere inyeccion).
    new ghg[4]
    get_user_info(id, "ghg", ghg, charsmax(ghg))
    server_print("[GHG] %d ghg=%s", id, ghg)

    if (equal(ghg, "1"))
        TrieSetCell(g_tInfo, SteamId(id), 1)

    set_task(10.0, "process_result", id)
}

public cmdVerify(id)
{
    return PLUGIN_CONTINUE
}

public client_command(id)
{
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

    new result
    new name[32]
    new mode = get_cvar_num("ghg_mode")
    new url[192]
    get_cvar_string("ghg_download_url", url, charsmax(url))

    TrieGetCell(g_tInfo, SteamId(id), result)
    get_user_name(id, name, charsmax(name))

    new bool:obligado = IsPlayerObligated(SteamId(id))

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
        if (result == 1)
            client_print_color(0, id,
                "^4[GHG]^1 %s ingreso como ^3No-Steam^1 - Anticheat ^4ON", name)
        else
            client_print_color(0, id,
                "^4[GHG]^1 %s ingreso como ^3No-Steam^1 - Anticheat ^2OFF", name)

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
            "^4[GHG]^1 %s ingreso como ^3Steam^1 - Anticheat ^4ON", name)
    }
    else
    {
        if (mode == 1)
            return

        client_print_color(0, id,
            "^4[GHG]^1 %s ingreso como ^3Steam^1 - Anticheat ^2OFF", name)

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

    for (new i = 0; i < pnum; i++)
    {
        new pid = players[i], result, name[32], item[128]
        get_user_name(pid, name, charsmax(name))
        TrieGetCell(g_tInfo, SteamId(pid), result)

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
        TrieGetCell(g_tInfo, SteamId(pid), result)

        new bool:obligado = IsPlayerObligated(SteamId(pid))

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
    new authid[22]
    get_user_authid(id, authid, charsmax(authid))
    return authid
}
