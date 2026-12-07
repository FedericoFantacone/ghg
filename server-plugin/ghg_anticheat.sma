/*
 * GHG AntiCheat · plugin AMXX para Counter-Strike 1.6
 *
 * Verificación de presencia del cliente GHG en el servidor, inspirada en el
 * flujo de torneo.sma (client_cmd "alias" + respuesta del cliente). Es una
 * comprobación de presencia, NO una atestación criptográfica: el cliente de
 * escritorio GHG AntiCheat es el que realiza el análisis real y reporta al
 * backend (api.ghg.liminal-code.com).
 *
 * Cvars:
 *   ghg_mode            0 = desactivado · 1 = obligatorio · 2 = opcional
 *   ghg_download_url    URL de descarga mostrada a los jugadores
 *   ghg_enforce_nosteam 1 = exigir el chequeo también a No-Steam
 *   ghg_prefix          Etiqueta usada en los mensajes
 *
 * Comandos:
 *   say /ghg            Estado del anticheat en el servidor
 *   say /obligar        (ADMIN_KICK) Alternar obligatoriedad por jugador
 *   ghg_mode <0|1|2>    Cambiar el modo desde consola del servidor
 *
 * Compilar en: https://amxmodx.org/compiler.php o con el compilador local
 * (amxxpc). Copiar ghg_anticheat.amxx a cstrike/addons/amxmodx/plugins y
 * agregarlo a plugins.ini.
 */

#include <amxmodx>
#include <amxmisc>

#define PLUGIN_NAME    "GHG AntiCheat"
#define PLUGIN_VERSION "1.0.0"
#define PLUGIN_AUTHOR  "Gran Hermano Gaming"

new Trie:g_verified;
new g_mode;
new g_prefix[32];
new g_downloadUrl[192];

public plugin_init()
{
    register_plugin(PLUGIN_NAME, PLUGIN_VERSION, PLUGIN_AUTHOR);
    register_cvar("ghg_mode", "2");
    register_cvar("ghg_download_url", "https://ghg.liminal-code.com/#descargar");
    register_cvar("ghg_enforce_nosteam", "0");
    register_cvar("ghg_prefix", "[GHG]");

    // Comandos de verificación GHG
    register_clcmd("say /ghg_verify", "cmdGHGVerify");
    register_clcmd("say_team /ghg_verify", "cmdGHGVerify");
    register_clcmd("say /ghg", "cmdStatus");
    register_clcmd("say_team /ghg", "cmdStatus");
    register_clcmd("say /anticheat", "cmdStatus");
    register_clcmd("say_team /anticheat", "cmdStatus");
    register_clcmd("say /obligar", "cmdObligar");
    register_clcmd("say_team /obligar", "cmdObligar");
    register_srvcmd("ghg_mode", "cmdMode");

    g_verified = TrieCreate();

    g_mode = get_cvar_num("ghg_mode");
    get_cvar_string("ghg_prefix", g_prefix, charsmax(g_prefix));
    get_cvar_string("ghg_download_url", g_downloadUrl, charsmax(g_downloadUrl));

    server_print("%s v%s cargado | modo: %d", g_prefix, PLUGIN_VERSION, g_mode);
}

public plugin_end()
{
    TrieDestroy(g_verified);
}

public client_putinserver(id)
{
    if (is_user_bot(id) || is_user_hltv(id))
        return;

    new key[40];
    GetAuthKey(id, key, charsmax(key));
    TrieSetCell(g_verified, key, 0);

    set_task(2.0, "WelcomeMessage", id);
    set_task(4.0, "StartCheck", id);
}

public client_disconnected(id)
{
    new key[40];
    GetAuthKey(id, key, charsmax(key));

    if (TrieKeyExists(g_verified, key))
        TrieDeleteKey(g_verified, key);
}

public WelcomeMessage(id)
{
    if (!is_user_connected(id))
        return;

    client_print_color(id, print_team_default,
        "^4%s^1 Bienvenido a Gran Hermano Gaming.", g_prefix);

    client_print_color(id, print_team_default,
        "^1Usá ^4GHG AntiCheat^1 para proteger tu CS 1.6.");

    client_print_color(id, print_team_default,
        "^3Descarga:^4 %s", g_downloadUrl);
}

public StartCheck(id)
{
    if (!is_user_connected(id) || g_mode == 0)
        return;

    new key[40];
    GetAuthKey(id, key, charsmax(key));
    TrieSetCell(g_verified, key, 0);

    // Solicitud de verificación GHG
    client_cmd(id, "say /ghg_verify");

    set_task(8.0, "ProcessCheck", id);
}

public cmdGHGVerify(id)
{
    if (!is_user_connected(id))
        return PLUGIN_CONTINUE;

    new key[40];
    GetAuthKey(id, key, charsmax(key));
    TrieSetCell(g_verified, key, 1);

    return PLUGIN_HANDLED;
}

public client_command(id)
{
    if (!is_user_connected(id) || is_user_bot(id) || is_user_hltv(id))
        return PLUGIN_CONTINUE;

    new command[32];
    read_argv(0, command, charsmax(command));

    if (equal(command, "alias", false))
    {
        new key[40];
        GetAuthKey(id, key, charsmax(key));
        TrieSetCell(g_verified, key, 1);
    }

    return PLUGIN_CONTINUE;
}

public ProcessCheck(id)
{
    if (!is_user_connected(id))
        return;

    if (g_mode == 0)
        return;

    new name[32], authid[40], key[40];
    get_user_name(id, name, charsmax(name));
    get_user_authid(id, authid, charsmax(authid));
    GetAuthKey(id, key, charsmax(key));

    new result = 0;
    TrieGetCell(g_verified, key, result);

    new steam = IsSteamPlayer(id);

    if (!steam && !get_cvar_num("ghg_enforce_nosteam"))
    {
        if (g_mode == 2)
            client_print_color(0, print_team_default,
                "^4%s^1 %s ingresó como ^3No-Steam^1 (sin verificación).", g_prefix, name);

        return;
    }

    if (result == 0)
    {
        if (g_mode == 1)
        {
            client_print_color(id, print_team_default,
                "^4%s^1 Necesitás ^4GHG AntiCheat^1 para jugar.", g_prefix);

            client_print_color(id, print_team_default,
                "^3Descarga:^4 %s", g_downloadUrl);

            server_cmd("kick #%d ^"%s AntiCheat requerido - Descarga: %s^"",
                get_user_userid(id), g_prefix, g_downloadUrl);

            client_print_color(0, print_team_default,
                "^4%s^1 %s fue expulsado por no verificar el anticheat.", g_prefix, name);

            log_amx("Kick %s (%s): GHG AntiCheat no verificado", name, authid);
            return;
        }

        client_print_color(0, print_team_default,
            "^4%s^1 %s está conectado ^3sin verificación^1 de GHG.", g_prefix, name);

        set_task(10.0, "RemindClient", id);
        return;
    }

    client_print_color(0, print_team_default,
        "^4%s^1 %s verificó ^4GHG AntiCheat^1 correctamente.", g_prefix, name);
}

public RemindClient(id)
{
    if (!is_user_connected(id) || g_mode != 2)
        return;

    client_print_color(id, print_team_default,
        "^4%s^3 Te recomendamos usar GHG AntiCheat.", g_prefix);

    client_print_color(id, print_team_default,
        "^3Descarga:^4 %s", g_downloadUrl);
}

public cmdStatus(id)
{
    new modeText[32];

    switch (g_mode)
    {
        case 0: copy(modeText, charsmax(modeText), "DESACTIVADO");
        case 1: copy(modeText, charsmax(modeText), "OBLIGATORIO");
        default: copy(modeText, charsmax(modeText), "OPCIONAL");
    }

    client_print_color(id, print_team_default,
        "^4%s^1 Estado: ^3%s^1 · versión ^4%s", g_prefix, modeText, PLUGIN_VERSION);

    client_print_color(id, print_team_default,
        "^1Descarga: ^4%s", g_downloadUrl);

    new menu = menu_create("\rGHG AntiCheat^n\wJugadores conectados:", "StatusMenuHandler");
    new players[32], count;
    get_players(players, count, "ch");

    for (new index = 0; index < count; index++)
    {
        new player = players[index];
        new name[32], key[40], verified = 0, item[128];

        get_user_name(player, name, charsmax(name));
        GetAuthKey(player, key, charsmax(key));
        TrieGetCell(g_verified, key, verified);

        formatex(item, charsmax(item), "\w%s \y[%s]",
            name, verified == 1 ? "\gVERIFICADO" : "\rSIN VERIFICAR");

        menu_additem(menu, item);
    }

    menu_setprop(menu, MPROP_EXITNAME, "Salir");
    menu_display(id, menu, 0);

    return PLUGIN_HANDLED;
}

public StatusMenuHandler(id, menu, item)
{
    menu_destroy(menu);
    return PLUGIN_HANDLED;
}

public cmdMode(id)
{
    if (id != 0)
    {
        server_print("%s Este comando solo se ejecuta desde la consola del servidor.", g_prefix);
        return PLUGIN_HANDLED;
    }

    new argument[8];
    read_argv(1, argument, charsmax(argument));
    new mode = str_to_num(argument);

    if (mode < 0 || mode > 2)
    {
        server_print("%s Uso: ghg_mode <0|1|2>", g_prefix);
        server_print("0 = Desactivado | 1 = Obligatorio | 2 = Opcional");
        return PLUGIN_HANDLED;
    }

    g_mode = mode;
    set_cvar_num("ghg_mode", mode);

    server_print("%s Modo cambiado a %d.", g_prefix, mode);
    client_print_color(0, print_team_default,
        "^4%s^1 Modo cambiado a ^3%d^1.", g_prefix, mode);

    return PLUGIN_HANDLED;
}

/* ------------------------------------------------------------------ */
/* Obligatoriedad por jugador (/obligar)                              */
/* ------------------------------------------------------------------ */

public cmdObligar(id)
{
    if (!(get_user_flags(id) & ADMIN_KICK))
        return PLUGIN_HANDLED;

    new menu = menu_create("\rGHG^n\wJugadores conectados:", "ObligarMenuHandler");
    new players[32], count;
    get_players(players, count, "ch");

    for (new index = 0; index < count; index++)
    {
        new player = players[index];
        new name[32], item[128], info[8];

        get_user_name(player, name, charsmax(name));

        formatex(item, charsmax(item), "\w%s \y[%s]",
            name, IsObligated(player) ? "\rOBLIGADO" : "\dLIBRE");

        num_to_str(player, info, charsmax(info));
        menu_additem(menu, item, info);
    }

    menu_setprop(menu, MPROP_EXITNAME, "Salir");
    menu_display(id, menu, 0);

    return PLUGIN_HANDLED;
}

public ObligarMenuHandler(id, menu, item)
{
    if (item == MENU_EXIT)
    {
        menu_destroy(menu);
        return PLUGIN_HANDLED;
    }

    new data[8], access, callback;
    menu_item_getinfo(menu, item, access, data, charsmax(data), _, _, callback);
    menu_destroy(menu);

    new target = str_to_num(data);
    if (!is_user_connected(target))
        return PLUGIN_HANDLED;

    new name[32], authid[40], adminName[32], ip[32];
    get_user_name(target, name, charsmax(name));
    get_user_authid(target, authid, charsmax(authid));
    get_user_name(id, adminName, charsmax(adminName));
    get_user_ip(target, ip, charsmax(ip), 1);

    if (IsObligated(target))
    {
        RemoveObligated(authid);
        client_print_color(id, print_team_default,
            "^4%s^1 %s ya no está obligado a usar el anticheat.", g_prefix, name);
    }
    else
    {
        AddObligated(ip, name, authid, adminName);
        client_print_color(id, print_team_default,
            "^4%s^1 %s ahora está obligado a usar GHG AntiCheat.", g_prefix, name);
        client_print_color(target, print_team_default,
            "^4%s^1 Ahora estás obligado a usar GHG AntiCheat.", g_prefix);
    }

    set_task(0.1, "ReopenObligar", id);
    return PLUGIN_HANDLED;
}

public ReopenObligar(id)
{
    if (is_user_connected(id))
        cmdObligar(id);
}

stock bool:IsObligated(player)
{
    new logFile[256];
    GetObligatedLog(logFile, charsmax(logFile));

    if (!file_exists(logFile))
        return false;

    new file = fopen(logFile, "rt");
    if (!file)
        return false;

    new authid[40], line[256];
    get_user_authid(player, authid, charsmax(authid));

    while (!feof(file))
    {
        fgets(file, line, charsmax(line));
        if (line[0] == 0)
            continue;

        if (contain(line, authid) != -1)
        {
            fclose(file);
            return true;
        }
    }

    fclose(file);
    return false;
}

stock AddObligated(const ip[], const name[], const authid[], const adminName[])
{
    new logFile[256];
    GetObligatedLog(logFile, charsmax(logFile));

    new file = fopen(logFile, "at");
    if (!file)
        return;

    new line[256];
    formatex(line, charsmax(line), "%s | %s | %s | OBLIGADO POR: %s^n",
        ip, name, authid, adminName);

    fputs(file, line);
    fclose(file);
}

stock RemoveObligated(const authid[])
{
    new logFile[256], tempFile[256];
    GetObligatedLog(logFile, charsmax(logFile));
    formatex(tempFile, charsmax(tempFile), "%s.tmp", logFile);

    if (!file_exists(logFile))
        return;

    new file = fopen(logFile, "rt");
    if (!file)
        return;

    new temp = fopen(tempFile, "wt");
    if (!temp)
    {
        fclose(file);
        return;
    }

    new line[256];
    while (!feof(file))
    {
        fgets(file, line, charsmax(line));
        if (line[0] == 0)
            continue;

        if (contain(line, authid) != -1)
            continue;

        fputs(temp, line);
    }

    fclose(file);
    fclose(temp);

    delete_file(logFile);
    rename_file(tempFile, logFile, 1);
}

stock GetObligatedLog(buffer[], length)
{
    get_localinfo("amxx_logs", buffer, length);
    add(buffer, length, "/ghg_obligados.log");
}

/* ------------------------------------------------------------------ */
/* Utilidades                                                         */
/* ------------------------------------------------------------------ */

stock GetAuthKey(id, buffer[], length)
{
    new authid[40];
    get_user_authid(id, authid, charsmax(authid));

    if (!authid[0] || equal(authid, "STEAM_ID_PENDING") || equal(authid, "UNKNOWN"))
    {
        new ip[32];
        get_user_ip(id, ip, charsmax(ip), 1);
        formatex(buffer, length, "ip:%s", ip);
        return;
    }

    copy(buffer, length, authid);
}

stock bool:IsSteamPlayer(id)
{
    new authid[40];
    get_user_authid(id, authid, charsmax(authid));
    return contain(authid, "STEAM_") == 0;
}
