/*
 * GHG Mix Log · plugin AMXX independiente
 *
 * Detecta los mixes que maneja Competitive_Maker y guarda el resultado
 * en el backend de GHG para la sección "Últimos mixes" de la web.
 *
 * NO toca ghg_anticheat.amxx, ghg_live_players.amxx, ghg_need.amxx,
 * StatsX ni Competitive_Maker: solo observa.
 *
 * Detección:
 *  - Inicio: hostname con "[TT ... - ... CT]" y amx_statsx_mix = 1.
 *  - Fin: 16 con diferencia de 2, 17, fulminado 10-0, /surrender,
 *         amx_statsx_mix = 0 o el hostname pierde el sufijo.
 *
 * Stats:
 *  - Kills/deaths por DeathMsg.
 *  - Asistencias: daño >= 30 al mismo enemigo en la ronda, si no fue el killer.
 *  - HS, equipo, nombre y SteamID/IP.
 */

#include <amxmodx>
#include <engine>
#include <sockets>
#include <csx>

#pragma dynamic 32768

#define MIX_HOST "api.granhermanogaming.com"
#define MIX_PORT 8080
#define CHECK_PERIOD 1.0
#define CONNECT_TIMEOUT 10.0
#define RESPONSE_TIMEOUT 5.0
#define RETRY_PERIOD 5.0
#define ASSIST_DAMAGE_MIN 30
#define MAX_MIX_PLAYERS 32
#define MAX_BODY 5120
#define MAX_REQUEST 5632
#define END_GRACE 15.0
#define LEFT_GRACE 60
#define LAST_ROUNDS 2
#define PLUGIN "GHG Mix Log"

#if !defined GHG_API_IP
    #define GHG_API_IP "104.21.74.198"
#endif

#if !defined GHG_SERVER_ADDRESS
    #define GHG_SERVER_ADDRESS ""
#endif

#if !defined GHG_API_KEY
    #define GHG_API_KEY ""
#endif

enum _:eMixPlayer
{
    mp_key[64],
    mp_name[32],
    mp_team[4],
    mp_kills,
    mp_deaths,
    mp_assists,
    mp_hs,
    mp_lastRound,
    mp_roundsPlayed,
    mp_isLeft,
    mp_leftAt,
    mp_leftPending,
    mp_leftKills,
    mp_leftDeaths,
    mp_leftAssists,
    mp_leftHs
}

new g_players[MAX_MIX_PLAYERS][eMixPlayer]
new g_playerCount
new g_includedPlayers
new g_round
new g_dmg[MAX_MIX_PLAYERS][MAX_MIX_PLAYERS]

new bool:g_active
new bool:g_armed = true
new g_scoreCT
new g_scoreTT
new bool:g_hasHostScore
new bool:g_endPending
new Float:g_endSeenAt
new g_startTime
new g_endTime
new g_startCvar
new g_map[32]

new g_address[64]
new g_key[96]
new Float:g_lastCheck

new bool:g_pending
new g_pendingBody[MAX_BODY]
new g_sendAttempts
new Float:g_lastSendTry

new g_socket
new Float:g_socketStart
new bool:g_awaitResponse
new Float:g_responseStart
new g_request[MAX_REQUEST]
new g_requestLen
new g_response[768]
new g_responseLen
new g_chunk[512]

public plugin_init()
{
    register_plugin("GHG Mix Log", "1.0.6", "Gran Hermano Gaming")

    register_event("TeamScore", "OnTeamScore", "a")
    register_event("RoundTime", "OnRoundStart", "bc")
    register_event("DeathMsg", "OnDeathMsg", "a")
    register_event("30", "OnIntermission", "a")
    register_srvcmd("ghg_mix_status", "CmdMixStatus")

    new embedded[64] = GHG_SERVER_ADDRESS
    if (embedded[0])
        copy(g_address, charsmax(g_address), embedded)
    else
        get_cvar_string("ghg_mix_address", g_address, charsmax(g_address))

    new embeddedKey[96] = GHG_API_KEY
    if (embeddedKey[0])
        copy(g_key, charsmax(g_key), embeddedKey)
    else
        get_cvar_string("ghg_mix_key", g_key, charsmax(g_key))

    if (g_address[0])
        server_print("[GHG-MIX] BUILD 1.0.6 | Servidor: %s | Esperando mix", g_address)
    else
        server_print("[GHG-MIX] BUILD 1.0.6 | Servidor: SIN CONFIGURAR")
}

public plugin_cfg()
{
    if (is_plugin_loaded("Pause Plugins") != -1)
        server_cmd("amx_pausecfg add ^"%s^"", PLUGIN)
}

public server_frame()
{
    TickHttp()

    if (get_gametime() - g_lastCheck < CHECK_PERIOD)
        return

    g_lastCheck = get_gametime()
    TickLeftPlayers()
    CheckMixState()
}

public client_putinserver(id)
{
    if (g_active && !is_user_bot(id) && !is_user_hltv(id))
        AddPlayer(id)
}

public client_disconnected(id)
{
    if (!g_active || is_user_bot(id) || is_user_hltv(id))
        return

    new key[64]
    GetPlayerKey(id, key, charsmax(key))
    if (!key[0])
        return

    new index = FindPlayerByKey(key)
    if (index < 0 || g_players[index][mp_isLeft])
        return

    if (g_players[index][mp_roundsPlayed] < 2)
    {
        // Entró de spec o jugó menos de dos rondas: no es un abandono de equipo.
        g_players[index][mp_lastRound] = 0
        return
    }

    g_players[index][mp_leftKills] = g_players[index][mp_kills]
    g_players[index][mp_leftDeaths] = g_players[index][mp_deaths]
    g_players[index][mp_leftAssists] = g_players[index][mp_assists]
    g_players[index][mp_leftHs] = g_players[index][mp_hs]
    g_players[index][mp_leftPending] = 1
    g_players[index][mp_leftAt] = get_systime()
}

public OnTeamScore()
{
    if (!g_active)
        return

    // Ultimo intento de capturar el acumulado antes de que cambie el mapa.
    RefreshHostnameScore()

    if (g_hasHostScore)
        return

    new team[16]
    read_data(1, team, charsmax(team))
    new score = read_data(2)

    if (team[0] == 'C' || team[0] == 'c')
        g_scoreCT = score
    else
        g_scoreTT = score
}

public OnRoundStart()
{
    ClearDamage()

    if (!g_active)
        return

    g_round++
    UpdateRoundRosters()
}

public OnDeathMsg()
{
    if (!g_active)
        return

    new killer = read_data(1)
    new victim = read_data(2)
    new hs = read_data(3)

    new victimIndex = FindPlayerBySlot(victim)
    if (victimIndex >= 0)
    {
        g_players[victimIndex][mp_deaths]++
        UpdatePlayerInfo(victimIndex, victim)
    }

    new killerIndex = -1
    if (killer > 0 && killer != victim)
    {
        killerIndex = FindPlayerBySlot(killer)
        if (killerIndex >= 0)
        {
            g_players[killerIndex][mp_kills]++
            if (hs)
                g_players[killerIndex][mp_hs]++
            UpdatePlayerInfo(killerIndex, killer)
        }
    }

    if (killer > 0 && victimIndex >= 0)
    {
        for (new i = 0; i < g_playerCount; i++)
        {
            if (i == killerIndex || i == victimIndex)
                continue
            if (g_dmg[i][victimIndex] >= ASSIST_DAMAGE_MIN)
                g_players[i][mp_assists]++
        }
    }
}

public client_damage(attacker, victim, damage, wpnindex, hitplace, TA)
{
    #pragma unused wpnindex, hitplace

    if (!g_active || !attacker || !victim || attacker == victim || TA)
        return

    if (!is_user_connected(attacker) || !is_user_connected(victim))
        return

    if (get_user_team(attacker) == get_user_team(victim))
        return

    new a = FindPlayerBySlot(attacker)
    new v = FindPlayerBySlot(victim)
    if (a < 0 || v < 0)
        return

    g_dmg[a][v] += damage
}

public OnIntermission()
{
    if (!g_active)
        return

    RefreshHostnameScore()

    if (IsMatchFinished())
        FinalizeMix("")
    else
        FinalizeMix("interrupted")
}

public CmdMixStatus()
{
    new hostname[128]
    get_cvar_string("hostname", hostname, charsmax(hostname))

    server_print("[GHG-MIX] activo=%d armado=%d score=%d-%d jugadores=%d pending=%d mixcvar=%d",
        g_active, g_armed, g_scoreCT, g_scoreTT, g_playerCount, g_pending,
        get_cvar_num("amx_statsx_mix"))
    server_print("[GHG-MIX] hostname=%s", hostname)
    return PLUGIN_HANDLED
}

stock bool:RefreshHostnameScore()
{
    new hostname[128]
    get_cvar_string("hostname", hostname, charsmax(hostname))

    new hostCT, hostTT
    if (!ParseHostnameScore(hostname, hostCT, hostTT))
        return false

    g_scoreCT = hostCT
    g_scoreTT = hostTT
    g_hasHostScore = true
    return true
}

stock bool:IsMatchFinished()
{
    if (g_scoreCT >= 17 || g_scoreTT >= 17)
        return true

    if ((g_scoreCT >= 16 && g_scoreTT <= 14) ||
        (g_scoreTT >= 16 && g_scoreCT <= 14))
        return true

    return false
}

stock CheckMixState()
{
    new hostname[128]
    get_cvar_string("hostname", hostname, charsmax(hostname))

    new bool:hasSuffix = (containi(hostname, "[TT") != -1 && containi(hostname, "CT]") != -1)
    new mixCvar = get_cvar_num("amx_statsx_mix")

    if (!g_active)
    {
        if (!g_armed)
        {
            // Rearma cuando el hostname vuelve a 0-0 o se limpia el mix.
            if (mixCvar == 0 || !hasSuffix ||
                (hasSuffix && mixCvar == 1 && contain(hostname, "0 - 0") != -1))
                g_armed = true
            return
        }

        if (hasSuffix && mixCvar == 1)
            StartMix()
        return
    }

    if (hasSuffix)
        RefreshHostnameScore()

    new total = g_scoreCT + g_scoreTT

    if (get_cvar_num("cmaker_liquidated_enable") &&
        ((g_scoreCT == 10 && g_scoreTT == 0) || (g_scoreTT == 10 && g_scoreCT == 0)))
    {
        FinalizeMix("liquidated")
        return
    }

    if (IsMatchFinished())
    {
        FinalizeMix("")
        return
    }

    if ((g_startCvar == 1 && mixCvar == 0) || !hasSuffix)
    {
        // El restart del cambio de lado suele sacar el sufijo por unos segundos.
        // Si el marcador esta en overtime, esperamos mas para no cerrar en 16.
        if (total <= 0 && !g_hasHostScore)
        {
            ResetMix()
            return
        }

        new Float:grace = END_GRACE
        if (g_hasHostScore && g_scoreCT >= 15 && g_scoreTT >= 15 && !IsMatchFinished())
            grace = 60.0

        if (!g_endPending)
        {
            g_endPending = true
            g_endSeenAt = get_gametime()
        }
        else if (get_gametime() - g_endSeenAt >= grace)
        {
            FinalizeMix("")
        }
    }
    else
    {
        g_endPending = false
    }
}

stock StartMix()
{
    g_active = true
    g_armed = true
    g_scoreCT = 0
    g_scoreTT = 0
    g_hasHostScore = false
    g_endPending = false
    g_startTime = get_systime()
    g_endTime = 0
    g_startCvar = get_cvar_num("amx_statsx_mix")
    g_playerCount = 0
    g_includedPlayers = 0
    g_round = 0
    g_sendAttempts = 0
    g_pending = false

    get_mapname(g_map, charsmax(g_map))
    ClearDamage()

    for (new i = 0; i < MAX_MIX_PLAYERS; i++)
    {
        g_players[i][mp_key][0] = 0
        g_players[i][mp_name][0] = 0
        g_players[i][mp_team][0] = 0
        g_players[i][mp_kills] = 0
        g_players[i][mp_deaths] = 0
        g_players[i][mp_assists] = 0
        g_players[i][mp_hs] = 0
        g_players[i][mp_lastRound] = 0
        g_players[i][mp_roundsPlayed] = 0
        g_players[i][mp_isLeft] = 0
        g_players[i][mp_leftAt] = 0
        g_players[i][mp_leftPending] = 0
        g_players[i][mp_leftKills] = 0
        g_players[i][mp_leftDeaths] = 0
        g_players[i][mp_leftAssists] = 0
        g_players[i][mp_leftHs] = 0
    }

    new players[32], count
    get_players(players, count, "ch")
    for (new i = 0; i < count; i++)
    {
        new id = players[i]
        if (is_user_bot(id) || is_user_hltv(id))
            continue
        AddPlayer(id)
    }

    server_print("[GHG-MIX] INICIO | %s | %d jugadores", g_map, g_playerCount)
}

stock ResetMix()
{
    g_active = false
    g_armed = false
    g_scoreCT = 0
    g_scoreTT = 0
    g_hasHostScore = false
    g_endPending = false
    g_playerCount = 0
    g_includedPlayers = 0
    g_round = 0
    g_pending = false
    ClearDamage()
}

stock FinalizeMix(const forcedReason[])
{
    if (!g_active)
        return

    g_active = false
    g_armed = false
    g_endPending = false
    g_endTime = get_systime()

    new total = g_scoreCT + g_scoreTT
    if (total <= 0 || g_playerCount <= 0)
    {
        ResetMix()
        return
    }

    new reason[16]
    if (forcedReason[0])
    {
        copy(reason, charsmax(reason), forcedReason)
    }
    else if ((g_scoreCT == 10 && g_scoreTT == 0) || (g_scoreTT == 10 && g_scoreCT == 0))
    {
        copy(reason, charsmax(reason), "liquidated")
    }
    else if (IsMatchFinished())
    {
        copy(reason, charsmax(reason), "normal")
    }
    else
    {
        copy(reason, charsmax(reason), "surrender")
    }

    UpdateConnectedPlayers()
    BuildMatchBody(reason)

    if (g_includedPlayers <= 0)
    {
        ResetMix()
        return
    }

    g_pending = true
    g_sendAttempts = 0
    g_lastSendTry = 0.0

    server_print("[GHG-MIX] FIN | %d-%d | %s | %d min | %d jugadores",
        g_scoreCT, g_scoreTT, reason,
        (g_endTime - g_startTime) / 60, g_includedPlayers)
}

stock UpdateConnectedPlayers()
{
    for (new i = 0; i < g_playerCount; i++)
    {
        if (g_players[i][mp_isLeft])
            continue

        for (new id = 1; id <= MaxClients; id++)
        {
            if (!is_user_connected(id) || is_user_bot(id) || is_user_hltv(id))
                continue

            new key[64]
            GetPlayerKey(id, key, charsmax(key))
            if (equal(key, g_players[i][mp_key]))
            {
                new team = get_user_team(id)
                if (team == 1 || team == 2)
                    g_players[i][mp_lastRound] = g_round

                UpdatePlayerInfo(i, id)
                break
            }
        }
    }
}

stock BuildMatchBody(const reason[])
{
    new winner[4]
    if (g_scoreCT > g_scoreTT)
        copy(winner, charsmax(winner), "CT")
    else if (g_scoreTT > g_scoreCT)
        copy(winner, charsmax(winner), "TT")
    else
        copy(winner, charsmax(winner), "")

    new duration = g_endTime - g_startTime
    if (duration < 0)
        duration = 0

    new safeMap[128]
    JsonEscape(g_map, safeMap, charsmax(safeMap))

    formatex(g_pendingBody, charsmax(g_pendingBody),
        "{^"server^":^"%s^",^"map^":^"%s^",^"startedAt^":%d,^"endedAt^":%d,^"duration^":%d,^"scoreCT^":%d,^"scoreTT^":%d,^"winner^":^"%s^",^"endReason^":^"%s^",^"players^":[",
        g_address, safeMap, g_startTime, g_endTime, duration,
        g_scoreCT, g_scoreTT, winner, reason)

    new total
    new minRound = (g_round > 1) ? g_round - 1 : 0

    for (new i = 0; i < g_playerCount; i++)
    {
        if (!g_players[i][mp_name][0])
            continue

        new bool:left = (g_players[i][mp_isLeft] || g_players[i][mp_leftPending]) ? true : false
        new team[4]
        copy(team, 3, g_players[i][mp_team])

        if (!left)
        {
            if (team[0] != 'C' && team[0] != 'T')
                continue
            if (g_players[i][mp_lastRound] < minRound)
                continue
        }

        new kills = g_players[i][mp_kills]
        new deaths = g_players[i][mp_deaths]
        new assists = g_players[i][mp_assists]
        new hs = g_players[i][mp_hs]

        if (left)
        {
            kills = g_players[i][mp_leftKills]
            deaths = g_players[i][mp_leftDeaths]
            assists = g_players[i][mp_leftAssists]
            hs = g_players[i][mp_leftHs]
        }

        new safeName[96], safeKey[128], piece[256]
        JsonEscape(g_players[i][mp_name], safeName, charsmax(safeName))
        JsonEscape(g_players[i][mp_key], safeKey, charsmax(safeKey))

        formatex(piece, charsmax(piece),
            "%s{^"name^":^"%s^",^"steamid^":^"%s^",^"team^":^"%s^",^"left^":%d,^"kills^":%d,^"deaths^":%d,^"assists^":%d,^"hs^":%d}",
            total > 0 ? "," : "", safeName, safeKey, team, left ? 1 : 0,
            kills, deaths, assists, hs)

        if (strlen(g_pendingBody) + strlen(piece) + 8 >= charsmax(g_pendingBody))
            break

        add(g_pendingBody, charsmax(g_pendingBody), piece)
        total++
    }

    add(g_pendingBody, charsmax(g_pendingBody), "]}")
    g_includedPlayers = total
}

stock AddPlayer(id)
{
    new key[64], name[32]
    GetPlayerKey(id, key, charsmax(key))
    get_user_name(id, name, charsmax(name))

    new now = get_systime()

    if (key[0])
    {
        for (new i = 0; i < g_playerCount; i++)
        {
            if (!equal(g_players[i][mp_key], key))
                continue

            if (g_players[i][mp_isLeft])
                continue

            if (g_players[i][mp_leftPending])
            {
                if (now - g_players[i][mp_leftAt] <= LEFT_GRACE)
                {
                    g_players[i][mp_leftPending] = 0
                    g_players[i][mp_leftAt] = 0
                    copy(g_players[i][mp_name], 31, name)
                    GetTeamName(id, g_players[i][mp_team], 3)
                    return
                }

                g_players[i][mp_leftPending] = 0
                g_players[i][mp_isLeft] = 1
                continue
            }

            copy(g_players[i][mp_name], 31, name)
            GetTeamName(id, g_players[i][mp_team], 3)
            return
        }
    }

    if (g_playerCount >= MAX_MIX_PLAYERS)
        return

    new index = g_playerCount
    copy(g_players[index][mp_key], 63, key)
    copy(g_players[index][mp_name], 31, name)
    GetTeamName(id, g_players[index][mp_team], 3)
    g_players[index][mp_kills] = 0
    g_players[index][mp_deaths] = 0
    g_players[index][mp_assists] = 0
    g_players[index][mp_hs] = 0
    g_players[index][mp_lastRound] = 0
    g_players[index][mp_roundsPlayed] = 0
    g_players[index][mp_isLeft] = 0
    g_players[index][mp_leftAt] = 0
    g_players[index][mp_leftPending] = 0
    g_players[index][mp_leftKills] = 0
    g_players[index][mp_leftDeaths] = 0
    g_players[index][mp_leftAssists] = 0
    g_players[index][mp_leftHs] = 0
    g_playerCount++
}

stock UpdatePlayerInfo(index, id)
{
    if (index < 0 || index >= g_playerCount)
        return

    new name[32]
    get_user_name(id, name, charsmax(name))
    if (name[0])
        copy(g_players[index][mp_name], 31, name)

    GetTeamName(id, g_players[index][mp_team], 3)
}

stock FindPlayerBySlot(id)
{
    if (id <= 0 || id > MaxClients || !is_user_connected(id))
        return -1

    new key[64]
    GetPlayerKey(id, key, charsmax(key))
    if (!key[0])
        return -1

    for (new i = g_playerCount - 1; i >= 0; i--)
    {
        if (!g_players[i][mp_isLeft] && equal(g_players[i][mp_key], key))
            return i
    }

    return -1
}

stock FindPlayerByKey(const key[])
{
    for (new i = g_playerCount - 1; i >= 0; i--)
    {
        if (!g_players[i][mp_isLeft] && equal(g_players[i][mp_key], key))
            return i
    }

    return -1
}

stock TickLeftPlayers()
{
    if (!g_active)
        return

    new now = get_systime()
    for (new i = 0; i < g_playerCount; i++)
    {
        if (g_players[i][mp_leftPending] && now - g_players[i][mp_leftAt] >= LEFT_GRACE)
        {
            g_players[i][mp_leftPending] = 0
            g_players[i][mp_isLeft] = 1
        }
    }
}

stock UpdateRoundRosters()
{
    for (new id = 1; id <= MaxClients; id++)
    {
        if (!is_user_connected(id) || is_user_bot(id) || is_user_hltv(id))
            continue

        new team = get_user_team(id)
        if (team != 1 && team != 2)
            continue

        new index = FindPlayerBySlot(id)
        if (index < 0)
        {
            AddPlayer(id)
            index = FindPlayerBySlot(id)
            if (index < 0)
                continue
        }

        GetTeamName(id, g_players[index][mp_team], 3)
        g_players[index][mp_lastRound] = g_round
        g_players[index][mp_roundsPlayed]++
        g_players[index][mp_isLeft] = 0
        g_players[index][mp_leftPending] = 0
        g_players[index][mp_leftAt] = 0
    }
}

stock GetPlayerKey(id, out[], len)
{
    new authid[35]
    get_user_authid(id, authid, charsmax(authid))

    if (authid[0] && !equal(authid, "STEAM_ID_PENDING") && !equal(authid, "VALVE_ID_PENDING"))
    {
        copy(out, len, authid)
        return
    }

    get_user_ip(id, out, len, 1)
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

stock ClearDamage()
{
    for (new i = 0; i < MAX_MIX_PLAYERS; i++)
    {
        for (new j = 0; j < MAX_MIX_PLAYERS; j++)
            g_dmg[i][j] = 0
    }
}

/* ============================ HTTP ============================ */

stock TickHttp()
{
    if (!g_pending || g_socket > 0)
    {
        PollSocket()
        return
    }

    if (g_lastSendTry > 0.0 && get_gametime() - g_lastSendTry < RETRY_PERIOD)
        return

    g_lastSendTry = get_gametime()
    SendPending()
}

stock SendPending()
{
    if (g_sendAttempts >= 6)
    {
        g_pending = false
        server_print("[GHG-MIX] No se pudo guardar el mix despues de 6 intentos.")
        return
    }

    g_sendAttempts++
    g_responseLen = 0
    g_response[0] = 0

    formatex(g_request, charsmax(g_request),
        "POST /api/v1/mixes HTTP/1.1^r^nHost: %s^r^nUser-Agent: GHG-MIX-AMXX/1.0^r^nAccept: */*^r^nContent-Type: application/json^r^nX-GHG-Key: %s^r^nContent-Length: %d^r^nConnection: close^r^n^r^n%s",
        MIX_HOST, g_key, strlen(g_pendingBody), g_pendingBody)

    g_requestLen = strlen(g_request)
    if (g_requestLen < 50)
    {
        g_pending = false
        return
    }

    new error
    g_socket = socket_open(GHG_API_IP, MIX_PORT, SOCKET_TCP, error, SOCK_NON_BLOCKING)
    if (g_socket <= 0)
    {
        g_socket = 0
        server_print("[GHG-MIX] No se pudo crear el socket (error %d).", error)
        return
    }

    g_socketStart = get_gametime()
    g_awaitResponse = false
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
        server_print("[GHG-MIX] Timeout de conexion con Cloudflare.")
        return
    }

    if (!socket_is_writable(g_socket, 0))
        return

    new sent = socket_send(g_socket, g_request, g_requestLen)
    if (sent <= 0)
    {
        socket_close(g_socket)
        g_socket = 0
        server_print("[GHG-MIX] Fallo el envio al backend.")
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

    if (contain(g_response, "200") != -1)
    {
        g_pending = false
        g_sendAttempts = 0
        server_print("[GHG-MIX] Mix guardado en el backend. (%d-%d)", g_scoreCT, g_scoreTT)
        ShowResultsMotd()
    }
    else
    {
        g_pending = false
        server_print("[GHG-MIX] El backend rechazo el mix.")
    }
}

stock ParseMatchId()
{
    new pos = contain(g_response, "^"id^":")
    if (pos < 0)
        return 0

    pos += 5
    while (g_response[pos] == ' ')
        pos++

    new id = 0
    while (g_response[pos] >= '0' && g_response[pos] <= '9')
    {
        id = id * 10 + (g_response[pos] - '0')
        pos++
    }

    return id
}

stock ShowResultsMotd()
{
    new id = ParseMatchId()
    if (id <= 0)
        return

    new url[128]
    formatex(url, charsmax(url), "https://api.granhermanogaming.com/api/v1/mixes/%d/motd", id)
    client_print_color(0, print_team_default, "^4Resultado (%d-%d)^1 ESTADISTICAS DISPONIBLES EN: ^4WWW.GRANHERMANOGAMING.COM", g_scoreCT, g_scoreTT)
    show_motd(0, url, "GRAN HERMANO GAMING - RESULTADOS")
    server_print("[GHG-MIX] Resultados: %s", url)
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
