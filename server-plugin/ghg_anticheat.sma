/*
 * GHG AntiCheat · plugin AMXX para Counter-Strike 1.6
 *
 * Verificacion de presencia inspirada en torneo.sma: el servidor envia
 * client_cmd(id, "alias") y el cliente responde, marcando al jugador como
 * verificado en client_command. Es una comprobacion de presencia, NO una
 * atestacion criptografica: un CS 1.6 normal tambien responde.
 *
 * Cvars:
 *   ghg_mode            0 = desactivado · 1 = obligatorio · 2 = opcional
 *   ghg_download_url    URL de descarga mostrada a los jugadores
 *   ghg_prefix          Etiqueta de los mensajes
 *
 * Comandos:
 *   say /ghg            Estado del anticheat y lista de jugadores
 *   say /anticheat      Alias de /ghg
 *   say /obligar        (ADMIN_KICK) Alternar obligatoriedad por jugador
 *   ghg_mode <0|1|2>    Cambiar el modo desde consola del servidor
 */

#include <amxmodx>
#include <amxmisc>

forward cmdObligar(id)
forward reopen_obligar(id)

stock SteamId(id)
{
    new authid[22]
    get_user_authid(id, authid, charsmax(authid))
    return authid
}

new Trie:g_tInfo
new g_prefix[32]
new g_downloadUrl[192]

public plugin_init()
{
    register_plugin("GHG AntiCheat", "1.0.0", "Gran Hermano Gaming")

    g_tInfo = TrieCreate()

    register_cvar("ghg_mode", "2")
    register_cvar("ghg_download_url", "https://ghg.liminal-code.com/#descargar")
    register_cvar("ghg_prefix", "[GHG]")

    register_clcmd("say /anticheat", "cmdAntiCheat")
    register_clcmd("say_team /anticheat", "cmdAntiCheat")
    register_clcmd("say /ghg", "cmdAntiCheat")
    register_clcmd("say_team /ghg", "cmdAntiCheat")
    register_clcmd("say /obligar", "cmdObligar")
    register_clcmd("say_team /obligar", "cmdObligar")
    register_srvcmd("ghg_mode", "cmdGGMode")

    get_cvar_string("ghg_prefix", g_prefix, charsmax(g_prefix))
    get_cvar_string("ghg_download_url", g_downloadUrl, charsmax(g_downloadUrl))

    server_print("[GHG] Plugin v1.0.0 cargado | Modo: %d", get_cvar_num("ghg_mode"))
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

    client_print_color(id, print_team_default,
        "^4%s^1 Bienvenido a Gran Hermano Gaming!", g_prefix)

    client_print_color(id, print_team_default,
        "^1Para una mejor experiencia y seguridad usa ^4GHG AntiCheat^1.")

    client_print_color(id, print_team_default,
        "^3Descarga: ^4%s^1", g_downloadUrl)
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

    client_cmd(id, "alias")
    client_cmd(id, "clear")

    set_task(10.0, "process_result", id)
}

public client_command(id)
{
    if (!is_user_connected(id) || is_user_bot(id) || is_user_hltv(id))
        return PLUGIN_CONTINUE

    new cmd[64]
    read_argv(0, cmd, charsmax(cmd))

    if (equal(cmd, "alias"))
        TrieSetCell(g_tInfo, SteamId(id), 1)

    return PLUGIN_CONTINUE
}

// Solo STEAM_0 es Steam real. Todo lo demas pasa libre.
stock bool:IsSteam(id)
{
    new authid[35]
    get_user_authid(id, authid, charsmax(authid))
    return contain(authid, "STEAM_0:") == 0
}

stock bool:IsValve(id)
{
    new authid[35]
    get_user_authid(id, authid, charsmax(authid))
    return contain(authid, "VALVE_") == 0
}

public process_result(id)
{
    if (!is_user_connected(id))
        return

    new result
    new name[32]
    new mode = get_cvar_num("ghg_mode")

    TrieGetCell(g_tInfo, SteamId(id), result)
    get_user_name(id, name, charsmax(name))

    new bool:steam = IsSteam(id)
    new bool:obligado = IsPlayerObligated(SteamId(id))

    if (obligado && result == 0)
    {
        client_print_color(id, print_team_default,
            "^4%s^1 Tenes que utilizar ^4GHG AntiCheat^1 para ingresar.", g_prefix)
        client_print_color(id, print_team_default,
            "^3Descarga: ^4%s^1", g_downloadUrl)
        server_cmd("kick #%d ^"[GHG] AntiCheat obligatorio - Descarga: %s^"",
            get_user_userid(id), g_downloadUrl)
        return
    }

    if (!steam)
    {
        client_print_color(0, id,
            "^4%s^1 %s ingreso como ^3No-Steam^1 (sin verificacion).", g_prefix, name)
        return
    }

    if (mode == 1 && result == 0)
    {
        server_cmd("kick #%d ^"[GHG] AntiCheat requerido - Descarga: %s^"",
            get_user_userid(id), g_downloadUrl)
        client_print_color(0, print_team_default,
            "^4%s^1 %s fue kickeado por no usar el anticheat.", g_prefix, name)
        return
    }

    if (result == 1)
    {
        client_print_color(0, id,
            "^4%s^1 %s se conecto utilizando ^4[GHG AntiCheat]^3 ON", g_prefix, name)
    }
    else
    {
        if (mode == 1)
            return

        client_print_color(0, id,
            "^4%s^1 %s se conecto ^1sin ^3[GHG AntiCheat]^1 ^2OFF", g_prefix, name)

        if (mode == 2)
            set_task(8.0, "reminder_no_ac", id)
    }
}

public reminder_no_ac(id)
{
    if (!is_user_connected(id)) return

    client_print_color(id, print_team_default,
        "^4%s^3 Te recomendamos usar GHG AntiCheat para evitar problemas.", g_prefix)
    client_print_color(id, print_team_default,
        "^3Descarga rapida: ^4%s^1", g_downloadUrl)
}

public cmdGGMode(id)
{
    if (id != 0)
    {
        server_print("[GHG] Comando solo disponible desde consola del servidor.")
        return PLUGIN_HANDLED
    }

    new arg[8]
    read_argv(1, arg, charsmax(arg))
    new mode = str_to_num(arg)

    if (mode < 0 || mode > 2)
    {
        server_print("[GHG] Uso: ghg_mode <0|1|2>")
        server_print("0 = Desactivado | 1 = Activo | 2 = Opcional")
        return PLUGIN_HANDLED
    }

    set_cvar_num("ghg_mode", mode)
    server_print("[GHG] Modo cambiado correctamente a: %d", mode)
    client_print_color(0, print_team_default,
        "^4%s^1 Modo cambiado a ^3%d^1", g_prefix, mode)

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
        "\rGHG AntiCheat^n\wEstado actual: \y%s^n^n",
        status)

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

// Sistema /obligar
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
        new pid = players[i]
        new name[32], item[128], info[8], result
        get_user_name(pid, name, charsmax(name))
        TrieGetCell(g_tInfo, SteamId(pid), result)

        new bool:obligado = IsPlayerObligated(SteamId(pid))

        if (result == 1)
        {
            if (obligado)
                formatex(item, charsmax(item), "\w%s \y[ANTICHEAT ON] \r[OBLIGADO]", name)
            else
                formatex(item, charsmax(item), "\w%s \y[ANTICHEAT ON] \d[LIBRE]", name)
        }
        else
        {
            if (obligado)
                formatex(item, charsmax(item), "\w%s \r[ANTICHEAT OFF] \r[OBLIGADO]", name)
            else
                formatex(item, charsmax(item), "\w%s \r[ANTICHEAT OFF] \d[LIBRE]", name)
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

    if (IsPlayerObligated(steamid))
    {
        RemovePlayerObligated(steamid)
        client_print_color(id, print_team_default,
            "^4%s^1 %s ya no esta obligado a utilizar el anticheat.", g_prefix, name)
    }
    else
    {
        AddPlayerObligated(ip, name, steamid, obligador)
        client_print_color(id, print_team_default,
            "^4%s^1 %s ahora esta obligado a utilizar GHG AntiCheat.", g_prefix, name)
        client_print_color(target, print_team_default,
            "^4%s^1 Ahora estas obligado a utilizar GHG AntiCheat.", g_prefix)
        client_print_color(target, print_team_default,
            "^3Descarga: ^4%s^1", g_downloadUrl)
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

