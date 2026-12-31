/*
 * GHG AntiCheat · Cloudflare Worker
 *
 * Endpoints:
 *   GET  /api/v1/health
 *   GET  /api/v1/servers
 *   POST /api/v1/servers/update   (X-GHG-Key)
 *   POST /api/v1/servers/players  (X-GHG-Key, plugin AMXX)
 *   POST /api/v1/need             (X-GHG-Key, plugin AMXX)
 *   GET  /api/v1/need/poll        (X-GHG-Key, plugin AMXX)
 *   POST /api/v1/mixes            (X-GHG-Key, plugin AMXX)
 *   GET  /api/v1/mixes
 *   GET  /api/v1/version/latest
 *   POST /api/v1/reports        (X-GHG-Key)
 *   POST /api/v1/heartbeat      (X-GHG-Key)
 *   GET  /api/v1/admin/overview        (Bearer ADMIN_KEY)
 *   GET  /api/v1/admin/clients         (Bearer ADMIN_KEY)
 *   GET  /api/v1/admin/reports         (Bearer ADMIN_KEY)
 *   GET  /api/v1/admin/reports/:id     (Bearer ADMIN_KEY)
 *   GET  /api/v1/admin/detections      (Bearer ADMIN_KEY)
 *   DELETE /api/v1/admin/detections/:id (Bearer ADMIN_KEY)
 *   POST /api/v1/admin/release         (Bearer ADMIN_KEY)
 */

const MAX_BODY_BYTES = 256 * 1024;
const MAX_EVENTS = 80;
const ONLINE_WINDOW_SECONDS = 240;
// Los clientes viejos siguen mandando heartbeat cada 60 s. Para no gastar
// rows_written de D1, el Worker solo actualiza clients si cambio algun dato
// relevante o si paso este intervalo (los clientes nuevos usan 180 s).
const HEARTBEAT_WRITE_INTERVAL_MS = 130 * 1000;
const MAX_STORED_EVENTS = 20;
const LEVELS = new Set(["CLEAN", "WARNING", "SUSPICIOUS", "DETECTED"]);
const SEVERITIES = new Set(["INFO", "WARNING", "SUSPICIOUS", "CRITICAL"]);

// Hooks firmados de antivirus que se inyectan legítimamente en todos los
// procesos. Clientes viejos (anteriores a 1.0.31) los reportaban como cheat.
const AV_PATH_FRAGMENTS = [
  "\\avg\\", "\\avast\\", "\\avast software\\", "\\avira\\", "\\bitdefender\\",
  "\\eset\\", "\\kaspersky", "\\malwarebytes\\", "\\mcafee\\", "\\norton\\",
  "\\symantec\\", "\\sophos\\", "\\trend micro\\", "\\g data\\", "\\f-secure\\",
  "\\crowdstrike\\", "\\sentinelone\\", "\\panda security\\", "\\webroot\\", "\\comodo\\",
];

const SERVER_LABELS = {
  "45.235.98.64:27015": "MIX 1 · RECOIL",
  "45.235.99.18:27043": "MIX 2 · NO RECOIL",
  "45.235.99.18:27016": "MIX 3 · NO RECOIL",
};

const NEED_SERVERS = Object.keys(SERVER_LABELS);

const CORS_HEADERS = {
  "Access-Control-Allow-Origin": "*",
  "Access-Control-Allow-Methods": "GET, POST, DELETE, OPTIONS",
  "Access-Control-Allow-Headers": "Content-Type, X-GHG-Key, Authorization",
  "Access-Control-Max-Age": "86400",
};

export default {
  async fetch(request, env) {
    if (request.method === "OPTIONS") {
      return new Response(null, { status: 204, headers: CORS_HEADERS });
    }

    try {
      return await route(request, env);
    } catch (error) {
      const status = Number(error?.status) || 500;
      if (status >= 500) console.error("ghg-api", error);
      return json(
        { ok: false, error: status >= 500 ? "internal_error" : String(error?.message ?? "error") },
        status
      );
    }
  },
};

async function route(request, env) {
  const url = new URL(request.url);
  const path = url.pathname.replace(/\/+$/, "") || "/";
  const method = request.method;

  if (method === "GET" && (path === "/" || path === "/api/v1/health")) {
    let database = "unknown";
    try {
      const row = await env.DB.prepare("SELECT 1 AS ok").first();
      database = row?.ok === 1 ? "ok" : "error";
    } catch {
      database = "error";
    }

    return json({
      ok: true,
      service: "ghg-anticheat-api",
      environment: env.ENVIRONMENT ?? "development",
      database,
      time: new Date().toISOString(),
    });
  }

  if (method === "GET" && path === "/api/v1/version/latest") {
    return latestRelease(env);
  }

  if (method === "GET" && path === "/api/v1/servers") {
    return serverStatus(env);
  }

  if (method === "GET" && path === "/api/v1/online") {
    return onlineUsers(env);
  }

  if (method === "GET" && path === "/api/v1/detections") {
    return publicDetections(env, url);
  }

  if (method === "POST" && path === "/api/v1/servers/update") {
    requireKey(request, env);
    return updateServerStatus(request, env);
  }

  if (method === "POST" && path === "/api/v1/servers/players") {
    requireKey(request, env);
    return receiveServerPlayers(request, env);
  }

  if (method === "POST" && path === "/api/v1/need") {
    requireKey(request, env);
    return sendNeed(request, env);
  }

  if (method === "POST" && path === "/api/v1/visit") {
    return trackVisit(request, env);
  }

  if (method === "GET" && path === "/api/v1/need/poll") {
    requireKey(request, env);
    return pollNeed(request, env);
  }

  if (method === "POST" && path === "/api/v1/mixes") {
    requireKey(request, env);
    return createMix(request, env);
  }

  if (method === "GET" && path === "/api/v1/mixes") {
    return listMixes(request, env);
  }

  const motdMatch = path.match(/^\/api\/v1\/mixes\/(\d+)\/motd$/);
  if (method === "GET" && motdMatch) {
    return mixMotd(env, Number(motdMatch[1]));
  }

  if ((method === "GET" || method === "HEAD") && path === "/api/v1/download") {
    return downloadClient(request, env);
  }

  if (method === "POST" && path === "/api/v1/reports") {
    requireKey(request, env);
    return receiveReport(request, env);
  }

  if (method === "POST" && path === "/api/v1/heartbeat") {
    requireKey(request, env);
    return receiveHeartbeat(request, env);
  }

  if (path.startsWith("/api/v1/admin/")) {
    const isDetections =
      path === "/api/v1/admin/detections" ||
      path.startsWith("/api/v1/admin/detections/") ||
      path === "/api/v1/admin/visits";

    if (isDetections) {
      requireDetectionsAdmin(request, env);
    } else {
      requireAdmin(request, env);
    }

    if (method === "GET" && path === "/api/v1/admin/overview") {
      return adminOverview(env);
    }

    if (method === "GET" && path === "/api/v1/admin/clients") {
      return adminClients(env, url);
    }

    if (method === "GET" && path === "/api/v1/admin/reports") {
      return adminReports(env, url);
    }

    if (method === "GET" && path === "/api/v1/admin/detections") {
      return adminDetections(env, url);
    }

    if (method === "GET" && path === "/api/v1/admin/visits") {
      return adminVisits(env, url);
    }

    const detectionMatch = path.match(/^\/api\/v1\/admin\/detections\/(\d+)$/);
    if (method === "DELETE" && detectionMatch) {
      return deleteDetection(env, Number(detectionMatch[1]));
    }

    const reportMatch = path.match(/^\/api\/v1\/admin\/reports\/(\d+)$/);
    if (method === "GET" && reportMatch) {
      return adminReportDetail(env, Number(reportMatch[1]));
    }

    if (method === "POST" && path === "/api/v1/admin/release") {
      return publishRelease(request, env);
    }
  }

  return json({ ok: false, error: "not_found" }, 404);
}

/* ------------------------------- Releases ------------------------------- */

async function onlineUsers(env) {
  if (!env.DB) return json({ ok: true, users: [], count: 0 });

  const cutoff = new Date(Date.now() - ONLINE_WINDOW_SECONDS * 1000).toISOString();

  let rows;
  try {
    const result = await env.DB.prepare(
      `SELECT install_id, player_name, steam_id, last_status, last_score,
              game_found, installation, client_version, last_seen
         FROM clients
        WHERE last_seen >= ? AND game_found = 1
        ORDER BY last_seen DESC
        LIMIT 200`
    ).bind(cutoff).all();
    rows = result.results ?? [];
  } catch {
    // Compatibilidad con bases sin la columna player_name.
    const result = await env.DB.prepare(
      `SELECT install_id, NULL AS player_name, steam_id, last_status, last_score,
              game_found, installation, client_version, last_seen
         FROM clients
        WHERE last_seen >= ? AND game_found = 1
        ORDER BY last_seen DESC
        LIMIT 200`
    ).bind(cutoff).all();
    rows = result.results ?? [];
  }

  const users = rows.map(row => {
    const status = String(row.last_status || "CLEAN").toUpperCase();
    return {
      name: row.player_name || "Jugador",
      steamId: row.steam_id ?? "",
      status: status === "DETECTED" ? "DETECTED" : "CLEAN",
      score: Number(row.last_score ?? 100),
      gameFound: row.game_found === 1,
      installation: row.installation ?? "",
      clientVersion: row.client_version ?? "",
      lastSeen: row.last_seen
    };
  });

  return json(
    { ok: true, users, count: users.length, onlineWindowSeconds: ONLINE_WINDOW_SECONDS },
    200,
    { "Cache-Control": "no-store" }
  );
}

async function serverStatus(env) {
  if (!env.DB) return json({ ok: true, servers: [], stale: true });

  try {
    const result = await env.DB.prepare(
      `SELECT address, hostname, map, players, max_players, ping_ms, players_json,
              players_updated_at, score_ct, score_tt, updated_at
         FROM server_status
        ORDER BY address`
    ).all();

    const now = Date.now();
    const servers = (result.results ?? []).map(row => {
      let playerList = [];
      try {
        playerList = row.players_json ? JSON.parse(row.players_json) : [];
      } catch {
        playerList = [];
      }

      return {
        address: row.address,
        hostname: row.hostname ?? "",
        map: row.map ?? "",
        players: Number(row.players ?? 0),
        maxPlayers: Number(row.max_players ?? 0),
        ping: row.ping_ms === null || row.ping_ms === undefined ? null : Number(row.ping_ms),
        playerList: Array.isArray(playerList) ? playerList : [],
        playersUpdatedAt: row.players_updated_at ?? null,
        scoreCT: row.score_ct === null || row.score_ct === undefined ? null : Number(row.score_ct),
        scoreTT: row.score_tt === null || row.score_tt === undefined ? null : Number(row.score_tt),
        updatedAt: row.updated_at,
        stale: !row.updated_at || now - new Date(row.updated_at).getTime() > 120000
      };
    });

    return json(
      { ok: true, servers, count: servers.length },
      200,
      { "Cache-Control": "public, max-age=15" }
    );
  } catch (error) {
    return json({ ok: true, servers: [], stale: true, error: String(error?.message ?? "db_error") });
  }
}

async function updateServerStatus(request, env) {
  if (!env.DB) throw httpError(503, "database_not_configured");

  const body = await readJson(request);
  const rows = Array.isArray(body?.servers) ? body.servers : [];

  for (const row of rows.slice(0, 50)) {
    const address = clean(row?.address, 64);
    if (!address) continue;

    const players = clampInt(row?.players, 0, 255);
    const maxPlayers = clampInt(row?.maxPlayers ?? row?.max_players, 0, 255);
    const hostname = clean(row?.hostname, 128) ?? "";
    const map = clean(row?.map, 64) ?? "";
    const ping = Number.isFinite(Number(row?.ping)) ? clampInt(row.ping, 0, 9999) : null;
    const updatedAt = new Date().toISOString();
    // Si el plugin del servidor reportó nombres hace menos de 2 minutos,
    // su conteo manda (excluye bots y conoce la lista real).
    const freshSince = new Date(Date.now() - 120000).toISOString();

    await env.DB.prepare(
      `INSERT INTO server_status
         (address, hostname, map, players, max_players, ping_ms, updated_at)
       VALUES (?, ?, ?, ?, ?, ?, ?)
       ON CONFLICT(address) DO UPDATE SET
         hostname = excluded.hostname,
         map = excluded.map,
         players = CASE WHEN players_updated_at IS NOT NULL AND players_updated_at > ?
                        THEN players ELSE excluded.players END,
         max_players = excluded.max_players,
         ping_ms = excluded.ping_ms,
         updated_at = excluded.updated_at`
    ).bind(address, hostname, map, players, maxPlayers, ping, updatedAt, freshSince).run();
  }

  return json({ ok: true, updated: rows.length });
}

// Reporte del plugin AMXX: lista completa de jugadores (nombre + frags).
function parseHostnameScore(hostname) {
  if (typeof hostname !== "string") return null;

  const plain = hostname.replace(/\^\d/g, "");
  const match = plain.match(/\[TT\s+(\d+)\s*-\s*(\d+)\s*CT\]/i);
  if (!match) return null;

  const scoreTT = Number(match[1]);
  const scoreCT = Number(match[2]);
  if (!Number.isFinite(scoreTT) || !Number.isFinite(scoreCT)) return null;

  return { scoreCT, scoreTT };
}

async function receiveServerPlayers(request, env) {
  if (!env.DB) throw httpError(503, "database_not_configured");

  const body = await readJson(request);
  const address = clean(body?.address, 64);
  if (!address || !/^\d{1,3}(?:\.\d{1,3}){3}:\d{1,5}$/.test(address)) {
    throw httpError(400, "invalid_address");
  }

  const rawList = Array.isArray(body?.players) ? body.players : [];
  const players = [];
  const seen = new Set();

  for (const raw of rawList.slice(0, 64)) {
    const rawName = typeof raw === "string" ? raw : raw?.name;
    const name = clean(rawName, 32);
    if (!name) continue;
    const key = name.toLowerCase();
    if (seen.has(key)) continue;
    seen.add(key);

    const player = { name };

    if (raw && typeof raw === "object") {
      if (raw.frags !== undefined && raw.frags !== null) {
        player.frags = clampInt(raw.frags, -9999, 99999);
      }
      if (raw.deaths !== undefined && raw.deaths !== null) {
        player.deaths = clampInt(raw.deaths, 0, 99999);
      }
      const team = String(raw.team ?? "").toUpperCase();
      if (team === "CT" || team === "TT" || team === "SPEC") {
        player.team = team;
      }
    }

    players.push(player);
  }

  const hostname = clean(body?.hostname, 128) ?? "";
  const map = clean(body?.map, 64) ?? "";
  const maxPlayers = clampInt(body?.maxPlayers, 0, 64);

  // Competitive_Maker reinicia el score del juego en el cambio de lado.
  // El acumulado real esta en el hostname: [TT 13 - 13 CT].
  const hostScore = parseHostnameScore(hostname);
  const scoreCT = hostScore ? hostScore.scoreCT : clampInt(body?.scoreCT, 0, 999);
  const scoreTT = hostScore ? hostScore.scoreTT : clampInt(body?.scoreTT, 0, 999);
  const now = new Date().toISOString();

  await env.DB.prepare(
    `INSERT INTO server_status
       (address, hostname, map, players, max_players, players_json, players_updated_at,
        score_ct, score_tt, updated_at)
     VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
     ON CONFLICT(address) DO UPDATE SET
       hostname = CASE WHEN excluded.hostname <> '' THEN excluded.hostname ELSE hostname END,
       map = CASE WHEN excluded.map <> '' THEN excluded.map ELSE map END,
       max_players = CASE WHEN excluded.max_players > 0 THEN excluded.max_players ELSE max_players END,
       players = excluded.players,
       players_json = excluded.players_json,
       players_updated_at = excluded.players_updated_at,
       score_ct = excluded.score_ct,
       score_tt = excluded.score_tt,
       updated_at = excluded.updated_at`
  ).bind(
    address, hostname, map, players.length, maxPlayers,
    JSON.stringify(players), now, scoreCT, scoreTT, now
  ).run();

  return json({ ok: true, address, players: players.length, scoreCT, scoreTT });
}

// Pedido de jugadores entre servidores: /ghgneed
async function sendNeed(request, env) {
  if (!env.DB) throw httpError(503, "database_not_configured");

  const body = await readJson(request);
  const from = clean(body?.from, 64);
  if (!from || !NEED_SERVERS.includes(from)) throw httpError(400, "invalid_server");

  const player = clean(body?.player, 32);
  if (!player) throw httpError(400, "invalid_player");

  const players = clampInt(body?.players, 0, 64);
  const target = clampInt(body?.target, 1, 64);
  if (players >= target) throw httpError(400, "mix_full");

  const now = new Date().toISOString();
  const targets = NEED_SERVERS.filter((address) => address !== from);

  for (const targetAddress of targets) {
    await env.DB.prepare(
      `INSERT INTO need_messages
         (from_address, target_address, player_name, players, target, created_at)
       VALUES (?, ?, ?, ?, ?, ?)`
    ).bind(from, targetAddress, player, players, target, now).run();
  }

  // Limpieza de mensajes viejos.
  await env.DB.prepare(`DELETE FROM need_messages WHERE created_at < ?`)
    .bind(new Date(Date.now() - 24 * 60 * 60 * 1000).toISOString())
    .run();

  return json({ ok: true, from, sent: targets.length, players, target });
}

async function pollNeed(request, env) {
  if (!env.DB) throw httpError(503, "database_not_configured");

  const url = new URL(request.url);
  const server = clean(url.searchParams.get("server"), 64);
  if (!server || !NEED_SERVERS.includes(server)) throw httpError(400, "invalid_server");

  const cutoff = new Date(Date.now() - 10 * 60 * 1000).toISOString();
  const result = await env.DB.prepare(
    `SELECT id, from_address, players, target, player_name
       FROM need_messages
      WHERE target_address = ? AND delivered = 0 AND created_at > ?
      ORDER BY id ASC
      LIMIT 10`
  ).bind(server, cutoff).all();

  const rows = result.results ?? [];
  if (!rows.length) {
    return new Response("", {
      status: 200,
      headers: {
        "Content-Type": "text/plain; charset=utf-8",
        "Cache-Control": "no-store",
        "Access-Control-Allow-Origin": "*",
      },
    });
  }

  const messages = rows.map((row) => {
    const players = Number(row.players ?? 0);
    const target = Number(row.target ?? 0);
    const missing = Math.max(0, target - players);
    const fromAddress = String(row.from_address ?? "").trim();
    const fromLabel = (SERVER_LABELS[fromAddress] || fromAddress).replace(/\s*·\s*/g, " - ");
    const player = String(row.player_name ?? "")
      .replace(/[\r\n|^]/g, " ")
      .trim()
      .slice(0, 32);

    const verb = missing === 1 ? "FALTA" : "FALTAN";
    const noun = missing === 1 ? "JUGADOR" : "JUGADORES";

    return `[GHG-NEED] [${fromLabel}] ${verb} ${missing} ${noun} PARA EMPEZAR EL MIX (${players}/${target}) ENVIADO POR: "${player}"`;
  });

  const ids = rows.map((row) => Number(row.id)).filter((id) => Number.isFinite(id));
  if (ids.length) {
    const placeholders = ids.map(() => "?").join(",");
    await env.DB.prepare(
      `UPDATE need_messages SET delivered = 1 WHERE id IN (${placeholders})`
    ).bind(...ids).run();
  }

  return new Response(messages.join("\n"), {
    status: 200,
    headers: {
      "Content-Type": "text/plain; charset=utf-8",
      "Cache-Control": "no-store",
      "Access-Control-Allow-Origin": "*",
    },
  });
}

// MVP: mejor KDA (kills + asistencias / muertes) entre los jugadores activos.
function kdaValue(player) {
  const kills = Number(player?.kills) || 0;
  const assists = Number(player?.assists) || 0;
  const deaths = Number(player?.deaths) || 0;
  return deaths > 0 ? (kills + assists) / deaths : kills + assists;
}

function betterMvp(candidate, current) {
  const candidateKda = kdaValue(candidate);
  const currentKda = kdaValue(current);
  if (candidateKda !== currentKda) return candidateKda > currentKda;

  const candidateKills = Number(candidate?.kills) || 0;
  const currentKills = Number(current?.kills) || 0;
  if (candidateKills !== currentKills) return candidateKills > currentKills;

  const candidateAssists = Number(candidate?.assists) || 0;
  const currentAssists = Number(current?.assists) || 0;
  if (candidateAssists !== currentAssists) return candidateAssists > currentAssists;

  const candidateDeaths = Number(candidate?.deaths) || 0;
  const currentDeaths = Number(current?.deaths) || 0;
  if (candidateDeaths !== currentDeaths) return candidateDeaths < currentDeaths;

  return String(candidate?.name ?? "").localeCompare(String(current?.name ?? "")) < 0;
}

function pickMvp(players) {
  const active = players.filter(
    (player) => !player.left && (player.team === "CT" || player.team === "TT")
  );
  const pool = active.length ? active : players;
  if (!pool.length) return null;
  return pool.reduce((best, player) => (betterMvp(player, best) ? player : best), pool[0]);
}

// Historial de mixes: últimos 40 globales.
async function createMix(request, env) {
  if (!env.DB) throw httpError(503, "database_not_configured");

  const body = await readJson(request);
  const server = clean(body?.server, 64);
  if (!server || !SERVER_LABELS[server]) throw httpError(400, "invalid_server");

  const map = clean(body?.map, 64) ?? "";
  const startedAt = toIso(body?.startedAt) ?? new Date().toISOString();
  const endedAt = toIso(body?.endedAt) ?? new Date().toISOString();
  const scoreCT = clampInt(body?.scoreCT, 0, 99);
  const scoreTT = clampInt(body?.scoreTT, 0, 99);

  let duration = clampInt(body?.duration, 0, 86400);
  if (!duration) {
    duration = Math.max(0, Math.round((Date.parse(endedAt) - Date.parse(startedAt)) / 1000));
  }

  const rawPlayers = Array.isArray(body?.players) ? body.players : [];
  const seen = new Set();
  const players = [];

  for (const raw of rawPlayers.slice(0, 32)) {
    const name = clean(raw?.name, 32);
    if (!name) continue;

    const isLeft = Boolean(Number(raw?.left) || raw?.left === true);
    const steamid = clean(raw?.steamid, 64) ?? "";
    const key = `${(steamid || name).toLowerCase()}:${isLeft ? "left" : "active"}`;
    if (seen.has(key)) continue;
    seen.add(key);

    const teamRaw = String(raw?.team ?? "").toUpperCase();
    const team = teamRaw === "CT" || teamRaw === "TT" || teamRaw === "SPEC" ? teamRaw : null;
    const kills = clampInt(raw?.kills, 0, 9999);
    const deaths = clampInt(raw?.deaths, 0, 9999);
    const assists = clampInt(raw?.assists, 0, 9999);
    const hs = clampInt(raw?.hs, 0, 9999);
    const weightedKills = kills + assists;
    const kd = deaths > 0 ? weightedKills / deaths : weightedKills;

    players.push({
      name,
      steamid,
      team,
      left: isLeft,
      kills,
      deaths,
      assists,
      hs,
      kd: Math.round(kd * 100) / 100,
    });
  }

  if (!players.length) throw httpError(400, "no_players");

  const winner =
    scoreCT > scoreTT ? "CT" :
    scoreTT > scoreCT ? "TT" :
    null;

  const reasonRaw = String(body?.endReason ?? "").toLowerCase();
  const endReason = ["normal", "liquidated", "surrender", "interrupted"].includes(reasonRaw)
    ? reasonRaw
    : classifyMixEnd(scoreCT, scoreTT);

  const mvp = pickMvp(players);

  const now = new Date().toISOString();

  const result = await env.DB.prepare(
    `INSERT INTO mix_matches
       (server_address, server_label, map, started_at, ended_at, duration_seconds,
        score_ct, score_tt, winner, end_reason, mvp_name, mvp_kills, created_at)
     VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`
  ).bind(
    server, SERVER_LABELS[server], map, startedAt, endedAt, duration,
    scoreCT, scoreTT, winner, endReason, mvp.name, mvp.kills, now
  ).run();

  const matchId = Number(result.meta?.last_row_id ?? 0);
  if (!matchId) throw httpError(500, "insert_failed");

  for (const player of players) {
    await env.DB.prepare(
      `INSERT INTO mix_players
         (match_id, name, steamid, team, kills, deaths, assists, hs, kd, is_left)
       VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`
    ).bind(
      matchId, player.name, player.steamid, player.team,
      player.kills, player.deaths, player.assists, player.hs, player.kd,
      player.left ? 1 : 0
    ).run();
  }

  // Retención: solo los últimos 40 globales.
  const cutoff = await env.DB.prepare(
    `SELECT id FROM mix_matches ORDER BY id DESC LIMIT 1 OFFSET 1000`
  ).first();

  if (cutoff?.id) {
    await env.DB.prepare(`DELETE FROM mix_players WHERE match_id < ?`).bind(cutoff.id).run();
    await env.DB.prepare(`DELETE FROM mix_matches WHERE id < ?`).bind(cutoff.id).run();
  }

  return json({ ok: true, id: matchId, winner, endReason, mvp: mvp.name });
}

async function listMixes(request, env) {
  if (!env.DB) return json({ ok: true, mixes: [] });

  try {
    const url = new URL(request.url);
    const limit = Math.max(1, Math.min(50, Number(url.searchParams.get("limit")) || 10));
    const offset = Math.max(0, Math.round(Number(url.searchParams.get("offset")) || 0));
    const server = clean(url.searchParams.get("server"), 64);
    const date = clean(url.searchParams.get("date"), 10);

    const filters = [];
    const bindings = [];

    if (server && SERVER_LABELS[server]) {
      filters.push("server_address = ?");
      bindings.push(server);
    }

    if (date && /^\d{4}-\d{2}-\d{2}$/.test(date)) {
      filters.push("date(datetime(ended_at, '-3 hours')) = ?");
      bindings.push(date);
    }

    const where = filters.length ? `WHERE ${filters.join(" AND ")}` : "";

    const totalRow = await env.DB.prepare(
      `SELECT COUNT(*) AS total FROM mix_matches ${where}`
    ).bind(...bindings).first();
    const total = Number(totalRow?.total ?? 0);

    const result = await env.DB.prepare(
      `SELECT id, server_address, server_label, map, started_at, ended_at,
              duration_seconds, score_ct, score_tt, winner, end_reason,
              mvp_name, mvp_kills
         FROM mix_matches
         ${where}
        ORDER BY id DESC
        LIMIT ? OFFSET ?`
    ).bind(...bindings, limit, offset).all();

    const rows = result.results ?? [];
    const ids = rows.map((row) => Number(row.id));
    const playersByMatch = new Map();

    if (ids.length) {
      const placeholders = ids.map(() => "?").join(",");
      const playerResult = await env.DB.prepare(
        `SELECT match_id, name, steamid, team, kills, deaths, assists, hs, kd, is_left
           FROM mix_players
          WHERE match_id IN (${placeholders})
          ORDER BY kills DESC, assists DESC, deaths ASC`
      ).bind(...ids).all();

      for (const player of playerResult.results ?? []) {
        const matchId = Number(player.match_id);
        if (!playersByMatch.has(matchId)) playersByMatch.set(matchId, []);
        playersByMatch.get(matchId).push({
          name: player.name,
          steamid: player.steamid ?? "",
          team: player.team ?? "",
          left: Number(player.is_left ?? 0) === 1,
          kills: Number(player.kills ?? 0),
          deaths: Number(player.deaths ?? 0),
          assists: Number(player.assists ?? 0),
          hs: Number(player.hs ?? 0),
          kd: Number(player.kd ?? 0),
        });
      }
    }

    const mixes = rows.map((row) => {
      const players = playersByMatch.get(Number(row.id)) ?? [];
      const mvp = pickMvp(players);

      return {
        id: Number(row.id),
        server: row.server_address,
        serverLabel: row.server_label,
        map: row.map ?? "",
        startedAt: row.started_at,
        endedAt: row.ended_at,
        duration: Number(row.duration_seconds ?? 0),
        scoreCT: Number(row.score_ct ?? 0),
        scoreTT: Number(row.score_tt ?? 0),
        winner: row.winner ?? null,
        endReason: row.end_reason ?? "normal",
        mvpName: mvp?.name ?? row.mvp_name ?? "",
        mvpKills: mvp ? Number(mvp.kills) || 0 : Number(row.mvp_kills ?? 0),
        mvpKd: mvp ? Math.round(kdaValue(mvp) * 100) / 100 : 0,
        players,
      };
    });

    const totalPages = total > 0 ? Math.ceil(total / limit) : 0;
    const page = Math.floor(offset / limit) + 1;

    return json(
      {
        ok: true,
        mixes,
        count: mixes.length,
        total,
        limit,
        offset,
        page,
        totalPages,
      },
      200,
      { "Cache-Control": "public, max-age=15" }
    );
  } catch (error) {
    return json({ ok: true, mixes: [], error: String(error?.message ?? "db_error") });
  }
}

const MOTD_REASONS = {
  normal: "NORMAL",
  liquidated: "FULMINADO 10-0",
  surrender: "SURRENDER",
  interrupted: "INTERRUMPIDO",
};

function escapeHtml(value) {
  return String(value ?? "").replace(/[&<>"']/g, (char) => ({
    "&": "&amp;",
    "<": "&lt;",
    ">": "&gt;",
    '"': "&quot;",
    "'": "&#39;",
  }[char]));
}

function formatMotdDate(value) {
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return "";
  const parts = new Intl.DateTimeFormat("en-GB", {
    timeZone: "America/Argentina/Buenos_Aires",
    day: "2-digit",
    month: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
    hour12: false,
  }).formatToParts(date);
  const get = (type) => parts.find((part) => part.type === type)?.value ?? "";
  return `${get("day")}/${get("month")} · ${get("hour")}:${get("minute")}`;
}

function motdTeamTable(team, players, score, mvpName) {
  const rows = players.map((player) => {
    const kd = Number(player.kd) || 0;
    const tier = kd >= 2.1 ? "high" : kd < 1 ? "low" : "neutral";
    const isMvp = Boolean(mvpName) && player.name === mvpName;
    return `<tr${isMvp ? ' class="mvp"' : ""}>` +
      `<td class="name">${isMvp ? '<span class="star">★</span>' : ""}${escapeHtml(player.name)}</td>` +
      `<td class="num">${Number(player.kills) || 0}</td>` +
      `<td class="num">${Number(player.assists) || 0}</td>` +
      `<td class="num">${Number(player.deaths) || 0}</td>` +
      `<td class="kd ${tier}">${kd.toFixed(2)}</td>` +
      `</tr>`;
  }).join("");

  return `<table class="team">` +
    `<tr><th class="${team.toLowerCase()}">${team}</th><th class="score ${team.toLowerCase()}">${Number(score) || 0}</th></tr>` +
    `<tr class="cols"><th>Jugador</th><th class="r">K</th><th class="r">A</th><th class="r">D</th><th class="r">K/D</th></tr>` +
    rows +
    `</table>`;
}

function motdHtmlResponse(body, status = 200) {
  return new Response(
    `<!DOCTYPE html><html lang="es"><head><meta charset="utf-8"><title>Resultados · GHG</title></head>` +
    `<body style="margin:0;background:#08090b;color:#a6aab2;font-family:Arial,Helvetica,sans-serif;padding:30px;text-align:center">` +
    `<p>${body}</p></body></html>`,
    {
      status,
      headers: {
        "Content-Type": "text/html; charset=utf-8",
        "Cache-Control": "no-store",
        "X-Content-Type-Options": "nosniff",
      },
    }
  );
}

async function mixMotd(env, matchId) {
  if (!env.DB) return motdHtmlResponse("Base de datos no disponible.", 503);
  if (!Number.isFinite(matchId) || matchId <= 0) return motdHtmlResponse("Resultado inválido.", 404);

  const row = await env.DB.prepare(
    `SELECT id, server_label, map, ended_at, duration_seconds,
            score_ct, score_tt, winner, end_reason
       FROM mix_matches WHERE id = ?`
  ).bind(matchId).first();

  if (!row) return motdHtmlResponse("No se encontraron los resultados de este mix.", 404);

  const playerResult = await env.DB.prepare(
    `SELECT name, team, kills, deaths, assists, hs, kd, is_left
       FROM mix_players WHERE match_id = ?
      ORDER BY kills DESC, assists DESC, deaths ASC`
  ).bind(matchId).all();

  const players = (playerResult.results ?? []).map((player) => ({
    name: String(player.name ?? ""),
    team: String(player.team ?? "").toUpperCase(),
    left: Number(player.is_left ?? 0) === 1,
    kills: Number(player.kills ?? 0),
    deaths: Number(player.deaths ?? 0),
    assists: Number(player.assists ?? 0),
    hs: Number(player.hs ?? 0),
    kd: Number(player.kd ?? 0),
  }));

  const active = players.filter(
    (player) => !player.left && (player.team === "CT" || player.team === "TT")
  );
  const left = players.filter((player) => {
    if (!player.left) return false;
    return player.kills + player.deaths + player.assists > 0;
  });
  const mvp = pickMvp(players);
  const mvpName = mvp?.name ?? "";
  const totalPlayers = active.length + left.length;
  const scoreCT = Number(row.score_ct ?? 0);
  const scoreTT = Number(row.score_tt ?? 0);
  const winner = row.winner === "CT" || row.winner === "TT" ? row.winner : "";
  const reason = MOTD_REASONS[String(row.end_reason ?? "normal")] || "NORMAL";
  const duration = Math.max(0, Math.round(Number(row.duration_seconds ?? 0) / 60));

  const ctPlayers = active.filter((player) => player.team === "CT");
  const ttPlayers = active.filter((player) => player.team === "TT");

  const leftTable = left.length
    ? `<div class="left"><div class="cap">LEFT <span>Abandonaron el mix</span></div>` +
      `<table class="team"><tr class="cols"><th>Jugador</th><th class="r">K</th><th class="r">A</th><th class="r">D</th><th class="r">K/D</th></tr>` +
      left.map((player) => {
        const kd = Number(player.kd) || 0;
        const tier = kd >= 2.1 ? "high" : kd < 1 ? "low" : "neutral";
        return `<tr><td class="name">${escapeHtml(player.name)}</td>` +
          `<td class="num">${player.kills}</td><td class="num">${player.assists}</td><td class="num">${player.deaths}</td>` +
          `<td class="kd ${tier}">${kd.toFixed(2)}</td></tr>`;
      }).join("") +
      `</table></div>`
    : "";

  const winLabel = winner
    ? `<span class="win ${winner.toLowerCase()}">GANÓ ${winner}</span>`
    : "";

  const html = `<!DOCTYPE html>
<html lang="es">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Resultados · GHG</title>
<style>
  html, body { margin: 0; padding: 0; background: #08090b; color: #f1f2f4; font-family: Arial, Helvetica, sans-serif; }
  .wrap { max-width: 960px; margin: 0 auto; padding: 16px 16px 22px; }
  .brand { font-size: 11px; font-weight: bold; letter-spacing: 2px; color: #a78bfa; }
  .brand span { display: block; margin-top: 3px; color: #70757e; font-size: 9px; letter-spacing: 1.5px; font-weight: normal; }
  .head { margin: 12px 0 0; padding-bottom: 12px; border-bottom: 1px solid #34383f; }
  .head table { width: 100%; border-collapse: collapse; }
  .head td { vertical-align: bottom; }
  .server { font-size: 22px; font-weight: bold; letter-spacing: .5px; }
  .sub { margin-top: 4px; color: #a6aab2; font-size: 10px; letter-spacing: 1px; text-transform: uppercase; }
  .score { text-align: right; font-size: 30px; font-weight: bold; white-space: nowrap; }
  .score .ct, .ct { color: #60a5fa; }
  .score .tt, .tt { color: #f59e0b; }
  .score .sep { color: #70757e; font-size: 18px; }
  .meta { padding: 9px 0 12px; border-bottom: 1px solid #23262c; color: #a6aab2; font-size: 10px; letter-spacing: .6px; text-transform: uppercase; }
  .meta span { margin-right: 15px; white-space: nowrap; }
  .meta b { color: #a78bfa; }
  .win { font-weight: bold; }
  .win.ct { color: #60a5fa; }
  .win.tt { color: #f59e0b; }
  .tables { width: 100%; border-collapse: separate; border-spacing: 0; margin-top: 12px; }
  .tables > tbody > tr > td { width: 50%; vertical-align: top; padding: 0; }
  .tables > tbody > tr > td:first-child { padding-right: 6px; }
  .tables > tbody > tr > td:last-child { padding-left: 6px; }
  .team { width: 100%; border-collapse: collapse; background: #0a0c0f; border: 1px solid #23262c; }
  .team th { padding: 8px 10px; background: #0f1115; border-bottom: 1px solid #23262c; text-align: left; font-size: 10px; font-weight: bold; }
  .team th.score { text-align: right; font-size: 20px; }
  .team .cols th { padding: 4px 10px; background: #0b0d10; color: #70757e; font-size: 8px; letter-spacing: 1px; text-transform: uppercase; }
  .team td { padding: 5px 10px; border-top: 1px solid #1a1d22; font-size: 11px; }
  .team td.name { max-width: 160px; overflow: hidden; white-space: nowrap; text-overflow: ellipsis; }
  .team td.num, .team td.kd { text-align: right; font-family: Consolas, "Courier New", monospace; }
  .team td.num { color: #a6aab2; }
  .team td.kd { font-weight: bold; }
  .r { text-align: right; }
  .kd.high { color: #4ade80; }
  .kd.low { color: #d66a6a; }
  .kd.neutral { color: #f1f2f4; }
  .team tr.mvp td { background: #1d1530; color: #a78bfa; }
  .star { color: #a78bfa; margin-right: 5px; }
  .left { margin-top: 10px; border: 1px solid #23262c; background: #0a0c0f; }
  .left .cap { padding: 8px 10px; border-bottom: 1px solid #23262c; color: #f87171; font-size: 9px; font-weight: bold; letter-spacing: 1px; text-transform: uppercase; }
  .left .cap span { margin-left: 6px; color: #70757e; font-weight: normal; letter-spacing: 0; text-transform: none; }
  .left .team { border: 0; }
  .foot { margin-top: 16px; color: #70757e; font-size: 9px; letter-spacing: 1px; text-align: center; text-transform: uppercase; }
  @media (max-width: 700px) {
    .tables > tbody > tr > td { display: block; width: 100%; padding: 0 0 8px 0 !important; }
  }
</style>
</head>
<body>
<div class="wrap">
  <div class="brand">GRAN HERMANO GAMING<span>RESULTADOS DEL MIX</span></div>
  <div class="head">
    <table><tr>
      <td>
        <div class="server">${escapeHtml(row.server_label || "")}</div>
        <div class="sub">${escapeHtml(row.map || "")} · ${escapeHtml(formatMotdDate(row.ended_at))}</div>
      </td>
      <td class="score"><span class="ct">${scoreCT}</span><span class="sep"> : </span><span class="tt">${scoreTT}</span></td>
    </tr></table>
  </div>
  <div class="meta">
    ${mvpName ? `<span>★ MVP <b>${escapeHtml(mvpName)}</b></span>` : ""}
    ${winLabel}
    <span>${reason}</span>
    <span>${totalPlayers} JUGADORES</span>
    <span>${duration} MIN</span>
  </div>
  <table class="tables"><tr>
    <td>${motdTeamTable("CT", ctPlayers, scoreCT, mvpName)}</td>
    <td>${motdTeamTable("TT", ttPlayers, scoreTT, mvpName)}</td>
  </tr></table>
  ${leftTable}
  <div class="foot">granhermanogaming.com · historial completo</div>
</div>
</body>
</html>`;

  return new Response(html, {
    status: 200,
    headers: {
      "Content-Type": "text/html; charset=utf-8",
      "Cache-Control": "public, max-age=60",
      "X-Content-Type-Options": "nosniff",
    },
  });
}

function classifyMixEnd(scoreCT, scoreTT) {
  if ((scoreCT === 10 && scoreTT === 0) || (scoreTT === 10 && scoreCT === 0)) {
    return "liquidated";
  }
  if (scoreCT >= 16 || scoreTT >= 16) return "normal";
  return "surrender";
}

function toIso(value) {
  if (value === null || value === undefined || value === "") return null;

  if (typeof value === "number" || /^\d+$/.test(String(value))) {
    const seconds = Number(value);
    if (Number.isFinite(seconds) && seconds > 0) {
      return new Date(seconds * 1000).toISOString();
    }
  }

  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? null : date.toISOString();
}

function clampInt(value, min, max) {
  const num = Number(value);
  if (!Number.isFinite(num)) return min;
  return Math.max(min, Math.min(max, Math.round(num)));
}

async function latestRelease(env) {
  const row = await env.DB.prepare(
    `SELECT version, url, sha256, size, notes, published_at
       FROM releases
      WHERE active = 1
      ORDER BY published_at DESC
      LIMIT 1`
  ).first();

  const release = row
    ? {
        version: row.version,
        url: row.url,
        sha256: row.sha256 || "",
        size: row.size ?? 0,
        notes: row.notes ?? "",
        publishedAt: row.published_at,
      }
    : {
        version: "1.0.1",
        url: "https://github.com/FedericoFantacone/ghg/releases/download/v1.0.1/GHG-AntiCheat.exe",
        sha256: "000cc300490b5773f7cff980801540cebb800ffcdd1247e46677d50ae5a8a31d",
        size: 61334943,
        notes: "GHG AntiCheat 1.0.1",
        publishedAt: "2026-12-07T17:23:39.558Z",
      };

  return json(
    { release, ...release },
    200,
    { "Cache-Control": "public, max-age=300" }
  );
}

async function downloadClient(request, env) {
  const githubLatest = "https://github.com/FedericoFantacone/ghg/releases/latest/download/GHG-AntiCheat.exe";

  if (!env.BUCKET) {
    let target = githubLatest;

    try {
      const row = await env.DB.prepare(
        `SELECT url FROM releases
          WHERE active = 1
          ORDER BY published_at DESC
          LIMIT 1`
      ).first();

      const candidate = row && typeof row.url === "string" ? row.url.trim() : "";
      const isSelf = /\/api\/v1\/download\/?$/i.test(candidate);
      if (/^https:\/\//i.test(candidate) && !isSelf) {
        target = candidate;
      }
    } catch {
      // Sin D1 disponible, se usa el ultimo release de GitHub.
    }

    return Response.redirect(target, 302);
  }

  const key = env.DOWNLOAD_KEY || "GHG-AntiCheat.exe";
  const range = request.headers.get("Range");
  const object = await env.BUCKET.get(key, range ? { range: request.headers } : undefined);

  if (!object) {
    return Response.redirect(githubLatest, 302);
  }

  const headers = new Headers();
  object.writeHttpMetadata(headers);
  headers.set("Content-Type", "application/octet-stream");
  headers.set("Content-Disposition", `attachment; filename="${key}"`);
  headers.set("ETag", object.httpEtag);
  headers.set("Accept-Ranges", "bytes");
  headers.set("Cache-Control", "public, max-age=300");
  headers.set("Access-Control-Allow-Origin", "*");

  let status = 200;
  if (range && object.range && object.range.offset !== undefined) {
    const start = object.range.offset;
    const length = object.range.length ?? object.size - start;
    const end = start + length - 1;
    headers.set("Content-Range", `bytes ${start}-${end}/${object.size}`);
    headers.set("Content-Length", String(length));
    status = 206;
  } else {
    headers.set("Content-Length", String(object.size));
  }

  return new Response(request.method === "HEAD" ? null : object.body, { status, headers });
}

async function publishRelease(request, env) {  const body = await readJson(request);

  const version = clean(body.version, 32);
  const url = clean(body.url, 512);
  const sha256 = clean(body.sha256, 64)?.toLowerCase();
  const size = Number.isFinite(body.size) ? Math.max(0, Math.trunc(body.size)) : 0;
  const notes = clean(body.notes, 4000) ?? "";

  if (!version || !/^\d+(\.\d+){1,3}(-[A-Za-z0-9.-]+)?$/.test(version)) {
    throw httpError(400, "invalid_version");
  }
  if (!url || !/^https:\/\//i.test(url)) {
    throw httpError(400, "invalid_url");
  }
  if (!sha256 || !/^[a-f0-9]{64}$/.test(sha256)) {
    throw httpError(400, "invalid_sha256");
  }

  const publishedAt = new Date().toISOString();

  await env.DB.batch([
    env.DB.prepare("UPDATE releases SET active = 0 WHERE active = 1"),
    env.DB.prepare(
      `INSERT INTO releases (version, url, sha256, size, notes, published_at, active)
       VALUES (?, ?, ?, ?, ?, ?, 1)
       ON CONFLICT(version) DO UPDATE SET
         url = excluded.url,
         sha256 = excluded.sha256,
         size = excluded.size,
         notes = excluded.notes,
         published_at = excluded.published_at,
         active = 1`
    ).bind(version, url, sha256, size, notes, publishedAt),
  ]);

  return json({ ok: true, release: { version, url, sha256, size, notes, publishedAt } });
}

/* -------------------------------- Reports ------------------------------- */

async function receiveReport(request, env) {
  const body = await readJson(request);
  const report = validateReport(body);
  const now = new Date().toISOString();
  const country = request.cf?.country ? String(request.cf.country).slice(0, 2) : null;

  const highConfidenceCodes = new Set([
    "MEM_MANUAL_MAP",
    "MEM_IAT_HOOK",
    "MEM_DEBUGGER",
    "MEM_HW_BREAKPOINT",
    "MEM_UNBACKED_THREAD",
  ]);

  // Clientes viejos pueden seguir enviando falsos positivos que ya fueron
  // corregidos en versiones nuevas (antivirus, IAT de OpenGL, resolver).
  // Se descartan antes de clasificar el reporte para no ensuciar DETECTADOS.
  const filteredFindings = report.findings.filter(
    (finding) => !isKnownFalsePositive(finding, report.clientVersion)
  );

  const processFinding =
    filteredFindings.find(
      (finding) => finding.code.startsWith("PROC_") && finding.level !== "INFO"
    ) ?? null;

  const detectedFinding =
    filteredFindings.find((finding) => finding.level === "DETECTED") ??
    filteredFindings.find(
      (finding) => finding.level === "SUSPICIOUS" && highConfidenceCodes.has(finding.code)
    ) ??
    processFinding ??
    null;

  const effectiveStatus =
    report.status === "DETECTED" && detectedFinding === null ? "CLEAN" : report.status;
  const effectiveScore =
    effectiveStatus === "CLEAN" && report.status === "DETECTED" ? 100 : report.score;
  const effectiveSummary =
    effectiveStatus !== report.status ? "Falso positivo ignorado" : report.summary;

  // La tabla events es un indice de apoyo: el payload crudo ya queda en
  // reports.payload_json. No guardar eventos de reportes CLEAN (la mayoria)
  // y, en los demas, solo los relevantes. Esto corta miles de rows_written/dia.
  const storedEvents =
    effectiveStatus === "CLEAN"
      ? []
      : report.events
          .filter((event) => event.severity !== "INFO")
          .slice(0, MAX_STORED_EVENTS);

  const inserted = await env.DB.prepare(
    `INSERT INTO reports (
        install_id, machine_hash, steam_id, received_at, client_version,
        status, score, summary, game_found, game_pid, game_process, game_path,
        installation, event_count, finding_count, country, payload_json
     ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`
  )
    .bind(
      report.installId,
      report.machineHash,
      report.steamId,
      now,
      report.clientVersion,
      effectiveStatus,
      effectiveScore,
      effectiveSummary,
      report.game.found ? 1 : 0,
      report.game.pid,
      report.game.process,
      report.game.path,
      report.game.installation,
      storedEvents.length,
      report.findings.length,
      country,
      JSON.stringify(body).slice(0, MAX_BODY_BYTES)
    )
    .run();

  const reportId = inserted.meta.last_row_id;
  const statements = [];

  if (effectiveStatus === "DETECTED" || detectedFinding) {
    const primary = detectedFinding ?? filteredFindings[0] ?? null;
    const dedupeCode = primary?.code ?? "__unknown__";
    const dedupeWindowStart = new Date(Date.now() - 6 * 60 * 60 * 1000).toISOString();

    const duplicate = await env.DB.prepare(
      `SELECT id FROM detections
        WHERE install_id = ? AND finding_code = ? AND detected_at >= ?
        LIMIT 1`
    )
      .bind(report.installId, dedupeCode, dedupeWindowStart)
      .first();

    if (!duplicate) {
      statements.push(
        env.DB.prepare(
          `INSERT OR IGNORE INTO detections (
              report_id, detected_at, install_id, machine_hash, steam_id, player_name,
              game_process, game_path, installation, client_version, status, score,
              summary, finding_code, finding_title, finding_detail, findings_json, country
           ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`
        ).bind(
          reportId,
          now,
          report.installId,
          report.machineHash,
          report.steamId,
          report.playerName,
          report.game.process,
          report.game.path,
          report.game.installation,
          report.clientVersion,
          effectiveStatus,
          effectiveScore,
          effectiveSummary,
          primary?.code ?? null,
          primary?.title ?? null,
          primary?.detail ?? null,
          JSON.stringify(filteredFindings).slice(0, 8000),
          country
        )
      );
    }
  }

  const eventStatement = env.DB.prepare(
    `INSERT INTO events (report_id, install_id, occurred_at, severity, category, message, detail)
     VALUES (?, ?, ?, ?, ?, ?, ?)`
  );

  for (const event of storedEvents) {
    statements.push(
      eventStatement.bind(
        reportId,
        report.installId,
        event.timestamp,
        event.severity,
        event.category,
        event.message,
        event.detail
      )
    );
  }

  statements.push(
    env.DB.prepare(
      `INSERT INTO clients (
          install_id, machine_hash, steam_id, first_seen, last_seen, client_version,
          last_status, last_score, game_found, game_pid, game_process, game_path,
          installation, windows_user, windows_version, is_elevated, total_reports, last_country
       ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 1, ?)
       ON CONFLICT(install_id) DO UPDATE SET
          machine_hash = excluded.machine_hash,
          steam_id = COALESCE(excluded.steam_id, clients.steam_id),
          last_seen = excluded.last_seen,
          client_version = excluded.client_version,
          last_status = excluded.last_status,
          last_score = excluded.last_score,
          game_found = excluded.game_found,
          game_pid = excluded.game_pid,
          game_process = excluded.game_process,
          game_path = excluded.game_path,
          installation = excluded.installation,
          windows_user = excluded.windows_user,
          windows_version = excluded.windows_version,
          is_elevated = excluded.is_elevated,
          last_country = excluded.last_country,
          total_reports = clients.total_reports + 1`
    ).bind(
      report.installId,
      report.machineHash,
      report.steamId,
      now,
      now,
      report.clientVersion,
      report.status,
      report.score,
      report.game.found ? 1 : 0,
      report.game.pid,
      report.game.process,
      report.game.path,
      report.game.installation,
      report.player.windowsUser,
      report.player.windowsVersion,
      report.player.isElevated ? 1 : 0,
      country
    )
  );

  await env.DB.batch(statements);

  return json({ ok: true, reportId, receivedAt: now });
}

async function receiveHeartbeat(request, env) {
  const body = await readJson(request);
  const installId = requireInstallId(body.installId);
  const machineHash = clean(body.machineHash, 64) ?? "";
  const status = normalizeLevel(body.status);
  const score = clampScore(body.score);
  const now = new Date().toISOString();
  const country = request.cf?.country ? String(request.cf.country).slice(0, 2) : null;

  const steamId = clean(body.steamId, 24);
  const playerName = clean(body.playerName, 64);
  const gameFound = body.gameFound ? 1 : 0;
  const gamePid = Number.isFinite(body.gamePid) ? Math.trunc(body.gamePid) : null;
  const gameProcess = clean(body.gameProcess, 64);
  const gamePath = clean(body.gamePath, 1024);
  const installation = clean(body.installation, 32);
  const windowsVersion = clean(body.windowsVersion, 160);
  const isElevated = body.isElevated ? 1 : 0;
  const clientVersion = clean(body.clientVersion, 32);

  // Leer antes de escribir: si el heartbeat no cambio nada y el ultimo
  // registro es reciente, evitar el UPSERT (cada heartbeat de un cliente
  // viejo costaba 1 row_written por minuto).
  let existing = null;
  try {
    existing = await env.DB.prepare(
      "SELECT * FROM clients WHERE install_id = ? LIMIT 1"
    ).bind(installId).first();
  } catch {
    existing = null;
  }

  if (existing) {
    const lastSeenMs = Date.parse(existing.last_seen ?? "");
    const unchanged =
      (existing.machine_hash ?? "") === machineHash &&
      (steamId === null || String(existing.steam_id ?? "") === steamId) &&
      (playerName === null || String(existing.player_name ?? "") === playerName) &&
      (existing.client_version ?? "") === (clientVersion ?? "") &&
      String(existing.last_status ?? "CLEAN").toUpperCase() === status &&
      Number(existing.last_score ?? 100) === score &&
      Number(existing.game_found ?? 0) === gameFound &&
      String(existing.game_pid ?? "") === String(gamePid ?? "") &&
      (existing.game_process ?? "") === (gameProcess ?? "") &&
      (existing.game_path ?? "") === (gamePath ?? "") &&
      (existing.installation ?? "") === (installation ?? "") &&
      (windowsVersion === null || String(existing.windows_version ?? "") === windowsVersion) &&
      Number(existing.is_elevated ?? 0) === isElevated &&
      (existing.last_country ?? "") === (country ?? "");

    if (unchanged && Number.isFinite(lastSeenMs) &&
        Date.now() - lastSeenMs < HEARTBEAT_WRITE_INTERVAL_MS) {
      return json({ ok: true, serverTime: now, throttled: true });
    }
  }

  try {
    await env.DB.prepare(
      `INSERT INTO clients (
          install_id, machine_hash, steam_id, player_name, first_seen, last_seen, client_version,
          last_status, last_score, game_found, game_pid, game_process, game_path,
          installation, windows_user, windows_version, is_elevated, total_reports, last_country
       ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 0, ?)
       ON CONFLICT(install_id) DO UPDATE SET
          machine_hash = excluded.machine_hash,
          steam_id = COALESCE(excluded.steam_id, clients.steam_id),
          player_name = COALESCE(excluded.player_name, clients.player_name),
          last_seen = excluded.last_seen,
          client_version = excluded.client_version,
          last_status = excluded.last_status,
          last_score = excluded.last_score,
          game_found = excluded.game_found,
          game_pid = excluded.game_pid,
          game_process = excluded.game_process,
          game_path = excluded.game_path,
          installation = excluded.installation,
          windows_version = excluded.windows_version,
          is_elevated = excluded.is_elevated,
          last_country = excluded.last_country`
    )
      .bind(
        installId, machineHash, steamId, playerName, now, now, clientVersion,
        status, score, gameFound, gamePid, gameProcess, gamePath,
        installation, null, windowsVersion, isElevated, country
      )
      .run();
  } catch (error) {
    // Bases creadas antes de agregar player_name: reintentar sin esa columna.
    if (!String(error?.message ?? "").includes("player_name")) throw error;

    await env.DB.prepare(
      `INSERT INTO clients (
          install_id, machine_hash, steam_id, first_seen, last_seen, client_version,
          last_status, last_score, game_found, game_pid, game_process, game_path,
          installation, windows_user, windows_version, is_elevated, total_reports, last_country
       ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 0, ?)
       ON CONFLICT(install_id) DO UPDATE SET
          machine_hash = excluded.machine_hash,
          steam_id = COALESCE(excluded.steam_id, clients.steam_id),
          last_seen = excluded.last_seen,
          client_version = excluded.client_version,
          last_status = excluded.last_status,
          last_score = excluded.last_score,
          game_found = excluded.game_found,
          game_pid = excluded.game_pid,
          game_process = excluded.game_process,
          game_path = excluded.game_path,
          installation = excluded.installation,
          windows_version = excluded.windows_version,
          is_elevated = excluded.is_elevated,
          last_country = excluded.last_country`
    )
      .bind(
        installId, machineHash, steamId, now, now, clientVersion,
        status, score, gameFound, gamePid, gameProcess, gamePath,
        installation, null, windowsVersion, isElevated, country
      )
      .run();
  }

  return json({ ok: true, serverTime: now });
}

/* --------------------------------- Admin -------------------------------- */

async function adminOverview(env) {
  const dayAgo = new Date(Date.now() - 24 * 60 * 60 * 1000).toISOString();

  const [clients, active, reports, detections, latest] = await Promise.all([
    env.DB.prepare("SELECT COUNT(*) AS count FROM clients").first(),
    env.DB.prepare("SELECT COUNT(*) AS count FROM clients WHERE last_seen >= ?").bind(dayAgo).first(),
    env.DB.prepare("SELECT COUNT(*) AS count FROM reports").first(),
    env.DB.prepare(
      "SELECT COUNT(*) AS count FROM reports WHERE status IN ('SUSPICIOUS','DETECTED') AND received_at >= ?"
    )
      .bind(dayAgo)
      .first(),
    env.DB.prepare(
      "SELECT id, install_id, status, score, received_at FROM reports ORDER BY id DESC LIMIT 1"
    ).first(),
  ]);

  return json({
    ok: true,
    clients: clients?.count ?? 0,
    active24h: active?.count ?? 0,
    reports: reports?.count ?? 0,
    detections24h: detections?.count ?? 0,
    latestReport: latest ?? null,
  });
}

async function adminClients(env, url) {
  const limit = clampLimit(url.searchParams.get("limit"));
  const status = normalizeLevel(url.searchParams.get("status"), null);
  const search = clean(url.searchParams.get("q"), 64);

  let sql = "SELECT * FROM clients";
  const filters = [];
  const values = [];

  if (status) {
    filters.push("last_status = ?");
    values.push(status);
  }
  if (search) {
    filters.push("(install_id LIKE ? OR steam_id LIKE ? OR windows_user LIKE ?)");
    const term = `%${search}%`;
    values.push(term, term, term);
  }
  if (filters.length) sql += ` WHERE ${filters.join(" AND ")}`;
  sql += " ORDER BY last_seen DESC LIMIT ?";
  values.push(limit);

  const result = await env.DB.prepare(sql).bind(...values).all();
  return json({ ok: true, clients: result.results ?? [] });
}

async function adminReports(env, url) {
  const limit = clampLimit(url.searchParams.get("limit"));
  const status = normalizeLevel(url.searchParams.get("status"), null);
  const installId = clean(url.searchParams.get("installId"), 64);

  let sql = `SELECT id, install_id, machine_hash, steam_id, received_at, client_version,
                    status, score, summary, game_found, game_pid, game_process, game_path,
                    installation, event_count, finding_count, country
               FROM reports`;
  const filters = [];
  const values = [];

  if (status) {
    filters.push("status = ?");
    values.push(status);
  }
  if (installId) {
    filters.push("install_id = ?");
    values.push(installId);
  }
  if (filters.length) sql += ` WHERE ${filters.join(" AND ")}`;
  sql += " ORDER BY id DESC LIMIT ?";
  values.push(limit);

  const result = await env.DB.prepare(sql).bind(...values).all();
  return json({ ok: true, reports: result.results ?? [] });
}

async function trackVisit(request, env) {
  if (!env.DB) return json({ ok: true });

  try {
    let body = {};
    try {
      body = await readJson(request);
    } catch {
      body = {};
    }

    const rawPath = clean(body?.path, 256) ?? "/";
    const path = rawPath.split("?")[0].split("#")[0].slice(0, 128) || "/";
    const referrer = clean(body?.referrer, 512) ?? "";
    const ip = clean(
      request.headers.get("CF-Connecting-IP") ||
        request.headers.get("X-Forwarded-For")?.split(",")[0] ||
        "unknown",
      64
    ) ?? "unknown";
    const cf = request.cf ?? {};
    const country = clean(cf.country || request.headers.get("CF-IPCountry"), 8) ?? "";
    const city = clean(cf.city, 64) ?? "";
    const userAgent = clean(request.headers.get("User-Agent"), 256) ?? "";
    const now = new Date().toISOString();

    await env.DB.prepare(
      `INSERT INTO web_visits (visited_at, ip, country, city, path, referrer, user_agent)
       VALUES (?, ?, ?, ?, ?, ?, ?)`
    ).bind(now, ip, country, city, path, referrer, userAgent).run();

    if (Math.random() < 0.02) {
      await env.DB.prepare(`DELETE FROM web_visits WHERE datetime(visited_at) < datetime('now', '-180 days')`).run();
    }

    return json({ ok: true });
  } catch {
    return json({ ok: true });
  }
}

async function adminVisits(env, url) {
  if (!env.DB) {
    return json({ ok: true, visits: [], summary: { today: 0, todayUniques: 0, week: 0, weekUniques: 0, top: [] } });
  }

  try {
    const limit = Math.max(1, Math.min(200, Number(url.searchParams.get("limit")) || 100));
    const recent = await env.DB.prepare(
      `SELECT id, visited_at, ip, country, city, path, referrer, user_agent
         FROM web_visits
        ORDER BY id DESC
        LIMIT ?`
    ).bind(limit).all();

    const today = await env.DB.prepare(
      `SELECT COUNT(*) AS count, COUNT(DISTINCT ip) AS uniques
         FROM web_visits
        WHERE date(datetime(visited_at, '-3 hours')) = date(datetime('now', '-3 hours'))`
    ).first();

    const week = await env.DB.prepare(
      `SELECT COUNT(*) AS count, COUNT(DISTINCT ip) AS uniques
         FROM web_visits
        WHERE datetime(visited_at) >= datetime('now', '-7 days')`
    ).first();

    const top = await env.DB.prepare(
      `SELECT path, COUNT(*) AS count
         FROM web_visits
        WHERE datetime(visited_at) >= datetime('now', '-7 days')
        GROUP BY path
        ORDER BY count DESC
        LIMIT 5`
    ).all();

    return json({
      ok: true,
      visits: recent.results ?? [],
      summary: {
        today: Number(today?.count ?? 0),
        todayUniques: Number(today?.uniques ?? 0),
        week: Number(week?.count ?? 0),
        weekUniques: Number(week?.uniques ?? 0),
        top: top.results ?? [],
      },
    });
  } catch (error) {
    return json({
      ok: false,
      visits: [],
      summary: { today: 0, todayUniques: 0, week: 0, weekUniques: 0, top: [] },
      error: String(error?.message ?? "db_error"),
    });
  }
}

async function publicDetections(env, url) {
  if (!env.DB) return json({ ok: true, detections: [], total: 0 });

  const limit = Math.max(1, Math.min(50, Number(url.searchParams.get("limit")) || 50));
  const offset = Math.max(0, Math.round(Number(url.searchParams.get("offset")) || 0));
  const search = clean(url.searchParams.get("q"), 64);

  const filters = ["d.status = 'DETECTED'"];
  const values = [];

  if (search) {
    filters.push("(d.player_name LIKE ? OR c.player_name LIKE ? OR d.steam_id LIKE ?)");
    const term = `%${search}%`;
    values.push(term, term, term);
  }

  const where = filters.length ? `WHERE ${filters.join(" AND ")}` : "";

  const [total, result] = await Promise.all([
    env.DB.prepare(
      `SELECT COUNT(*) AS total
         FROM detections d
         LEFT JOIN clients c ON c.install_id = d.install_id
         ${where}`
    )
      .bind(...values)
      .first(),
    env.DB.prepare(
      `SELECT d.id, d.detected_at,
              COALESCE(d.player_name, c.player_name, 'Jugador') AS player_name,
              d.steam_id, d.status, d.score, d.summary,
              d.finding_code, d.finding_title, d.finding_detail,
              d.game_process, d.installation, d.client_version, d.country
         FROM detections d
         LEFT JOIN clients c ON c.install_id = d.install_id
         ${where}
        ORDER BY d.id DESC
        LIMIT ? OFFSET ?`
    )
      .bind(...values, limit, offset)
      .all(),
  ]);

  return json({
    ok: true,
    detections: result.results ?? [],
    total: Number(total?.total ?? 0),
    limit,
    offset,
  });
}

async function adminDetections(env, url) {
  const limit = clampLimit(url.searchParams.get("limit"));
  const offset = Math.max(0, Math.round(Number(url.searchParams.get("offset")) || 0));
  const search = clean(url.searchParams.get("q"), 64);

  const filters = [];
  const values = [];

  if (search) {
    filters.push(
      "(d.player_name LIKE ? OR c.player_name LIKE ? OR d.steam_id LIKE ? OR d.machine_hash LIKE ? OR d.install_id LIKE ?)"
    );
    const term = `%${search}%`;
    values.push(term, term, term, term, term);
  }

  const where = filters.length ? `WHERE ${filters.join(" AND ")}` : "";

  const [total, result] = await Promise.all([
    env.DB.prepare(
      `SELECT COUNT(*) AS total
         FROM detections d
         LEFT JOIN clients c ON c.install_id = d.install_id
         ${where}`
    )
      .bind(...values)
      .first(),
    env.DB.prepare(
      `SELECT d.id, d.report_id, d.detected_at,
              COALESCE(d.player_name, c.player_name, 'Jugador') AS player_name,
              d.steam_id, d.machine_hash, d.install_id,
              d.game_process, d.game_path, d.installation,
              d.client_version, d.status, d.score, d.summary,
              d.finding_code, d.finding_title, d.finding_detail,
              d.findings_json, d.country
         FROM detections d
         LEFT JOIN clients c ON c.install_id = d.install_id
         ${where}
        ORDER BY d.id DESC
        LIMIT ? OFFSET ?`
    )
      .bind(...values, limit, offset)
      .all(),
  ]);

  return json({
    ok: true,
    detections: result.results ?? [],
    total: Number(total?.total ?? 0),
    limit,
    offset,
  });
}

async function deleteDetection(env, id) {
  const result = await env.DB.prepare("DELETE FROM detections WHERE id = ?").bind(id).run();
  return json({ ok: true, deleted: Number(result.meta?.changes ?? 0) });
}

async function adminReportDetail(env, id) {
  const report = await env.DB.prepare("SELECT * FROM reports WHERE id = ?").bind(id).first();
  if (!report) return json({ ok: false, error: "not_found" }, 404);

  const events = await env.DB.prepare(
    "SELECT occurred_at, severity, category, message, detail FROM events WHERE report_id = ? ORDER BY id ASC"
  )
    .bind(id)
    .all();

  let payload = null;
  try {
    payload = JSON.parse(report.payload_json);
  } catch {
    payload = null;
  }

  return json({ ok: true, report, events: events.results ?? [], payload });
}

/* ------------------------------- Validation ----------------------------- */

function validateReport(body) {
  if (!body || typeof body !== "object") throw httpError(400, "invalid_body");
  if (body.schema !== undefined && body.schema !== 1) throw httpError(400, "unsupported_schema");

  const installId = requireInstallId(body.installId);
  const machineHash = clean(body.machineHash, 64);
  if (!machineHash) throw httpError(400, "invalid_machine_hash");

  const security = body.security ?? {};
  const status = normalizeLevel(security.level);
  const score = clampScore(security.score);
  const game = body.game ?? {};
  const player = body.player ?? {};

  const events = Array.isArray(body.events)
    ? body.events
        .slice(0, MAX_EVENTS)
        .map((event) => ({
          timestamp: normalizeTimestamp(event?.timestamp),
          severity: normalizeSeverity(event?.severity),
          category: clean(event?.category, 48) ?? "general",
          message: clean(event?.message, 500) ?? "Evento",
          detail: clean(event?.detail, 2000),
        }))
    : [];

  const findings = Array.isArray(security.findings)
    ? security.findings.slice(0, MAX_EVENTS).map((finding) => ({
        code: clean(finding?.code, 48) ?? "UNKNOWN",
        title: clean(finding?.title, 200) ?? "",
        level: normalizeLevel(finding?.level),
        detail: clean(finding?.detail, 1000) ?? "",
      }))
    : [];

  return {
    installId,
    machineHash,
    steamId: clean(body.steamId, 24),
    playerName: clean(body.playerName, 64),
    clientVersion: clean(body.clientVersion, 32) ?? "unknown",
    status,
    score,
    summary: clean(security.summary, 300) ?? "",
    findings,
    events,
    player: {
      windowsUser: clean(player.windowsUser, 64),
      windowsVersion: clean(player.windowsVersion, 160),
      architecture: clean(player.architecture, 32),
      isElevated: player.isElevated === true,
    },
    game: {
      found: game.found === true,
      pid: Number.isFinite(game.pid) ? Math.trunc(game.pid) : null,
      process: clean(game.process, 64),
      path: clean(game.path, 1024),
      installation: clean(game.installation, 32),
    },
  };
}

function requireInstallId(value) {
  const installId = clean(value, 64)?.toLowerCase();
  if (!installId || !/^[a-z0-9-]{8,64}$/.test(installId)) {
    throw httpError(400, "invalid_install_id");
  }
  return installId;
}

function normalizeLevel(value, fallback = "CLEAN") {
  if (typeof value !== "string") return fallback;
  const level = value.toUpperCase();
  return LEVELS.has(level) ? level : fallback;
}

function isKnownFalsePositive(finding, clientVersion) {
  const code = String(finding?.code ?? "").toUpperCase();
  const detail = String(finding?.detail ?? "").toLowerCase();

  // Módulos de antivirus dentro de Program Files / ProgramData.
  if (code.startsWith("MODULE_")) {
    const inSystemFolder =
      detail.includes("\\program files") || detail.includes("\\programdata\\");
    if (inSystemFolder && AV_PATH_FRAGMENTS.some((fragment) => detail.includes(fragment))) {
      return true;
    }
  }

  // Excepción puntual: EasyCheatDetector contiene "cheat" en el nombre pero
  // es una herramienta legítima. Solo ese nombre exacto.
    // EasyAntiCheat_EOS es un anticheat legítimo: contiene "cheat" en el
    // nombre. Solo se excluyen nombres exactos, no otros que contengan cheat.
    if (code.startsWith("PROC_")) {
    if (
      detail.startsWith("easycheatdetector.exe") ||
      detail.includes("\\easycheatdetector.exe")
    ) {
      return true;
    }

    if (
      detail.startsWith("easyanticheat_eos.exe") ||
      detail.startsWith("easyanticheat.exe") ||
      detail.includes("\\easyanticheat_eos\\easyanticheat_eos.exe") ||
      detail.includes("\\easyanticheat\\easyanticheat.exe")
    ) {
      return true;
    }

    // Bonjour (Apple) usa mDNSResponder.exe; "esp" aparece dentro de
    // "Responder" y clientes anteriores a 1.0.45 lo marcaban por error.
    if (detail.includes("mdnsresponder.exe") && detail.includes("\\bonjour\\")) {
      return true;
    }
  }

  if (code.startsWith("DRV_")) {
    if (
      detail.startsWith("easyanticheat_eos.sys") ||
      detail.startsWith("easyanticheat.sys")
    ) {
      return true;
    }
  }

  // No-Steam: vgui.dll importa la tabla completa de stubs del emulador
  // Steam.dll. Si todas las entradas son de ese tipo, no es un hook de cheat.
  if (code === "MEM_IAT_HOOK") {
    const arrows = (detail.match(/ -> /g) ?? []).length;
    const steamStubs = (detail.match(/vgui\.dll -> steam\.dll/g) ?? []).length;
    if (arrows > 0 && arrows === steamStubs) return true;

    // Steam/overlay/wrappers legacy pueden redirigir DirectDrawCreate
    // (hw.dll o sw.dll -> DDRAW.dll) a un stub privado. Solo se ignora si
    // todas las entradas reportadas son de ese tipo.
    const legacyDdraw = (detail.match(/(?:hw|sw)\.dll -> ddraw\.dll/g) ?? []).length;
    if (arrows > 0 && arrows === legacyDdraw) return true;
  }

  // OpenGL/DDRAW: falso positivo corregido en el cliente 1.0.32.
  if (code === "MEM_IAT_HOOK" && versionLessThan(clientVersion, "1.0.32")) {
    if (
      detail.includes("hw.dll -> opengl32.dll") ||
      detail.includes("sw.dll -> ddraw.dll")
    ) {
      return true;
    }
  }

  // Arranque temprano de CS: hw.dll todavía muestra la IAT de OpenGL con
  // direcciones bajas transitorias (0x0012Bxxx). Se corrigió en 1.0.47
  // esperando a que el juego termine de cargar módulos.
  if (code === "MEM_IAT_HOOK" && versionLessThan(clientVersion, "1.0.47")) {
    const arrows = (detail.match(/ -> /g) ?? []).length;
    const opengl = (detail.match(/hw\.dll -> opengl32\.dll/g) ?? []).length;
    if (arrows > 0 && arrows === opengl && /0x0012b[0-9a-f]{3}/i.test(detail)) {
      return true;
    }
  }

  // rsDNSResolver: falso positivo corregido en el cliente 1.0.33.
  if (code.startsWith("PROC_") && versionLessThan(clientVersion, "1.0.33")) {
    if (
      detail.includes("rsdnsresolver.exe") ||
      detail.includes("\\reasonlabs\\dns\\")
    ) {
      return true;
    }
  }

  return false;
}

function versionLessThan(version, target) {
  const left = String(version ?? "")
    .split(/[^0-9]+/)
    .filter(Boolean)
    .map(Number);
  const right = String(target ?? "")
    .split(/[^0-9]+/)
    .filter(Boolean)
    .map(Number);

  if (left.length === 0) return false;

  const length = Math.max(left.length, right.length);
  for (let index = 0; index < length; index += 1) {
    const a = left[index] ?? 0;
    const b = right[index] ?? 0;
    if (a < b) return true;
    if (a > b) return false;
  }

  return false;
}

function normalizeSeverity(value) {
  if (typeof value !== "string") return "INFO";
  const severity = value.toUpperCase();
  return SEVERITIES.has(severity) ? severity : "INFO";
}

function normalizeTimestamp(value) {
  if (typeof value === "string") {
    const parsed = Date.parse(value);
    if (!Number.isNaN(parsed)) return new Date(parsed).toISOString();
  }
  return new Date().toISOString();
}

function clampScore(value) {
  const number = Number(value);
  if (!Number.isFinite(number)) return 100;
  return Math.max(0, Math.min(100, Math.trunc(number)));
}

function clampLimit(value) {
  const number = Number(value);
  if (!Number.isFinite(number)) return 50;
  return Math.max(1, Math.min(200, Math.trunc(number)));
}

function clean(value, maxLength) {
  if (value === null || value === undefined) return null;
  const text = String(value).replace(/[\u0000-\u001F\u007F]/g, " ").trim();
  if (!text) return null;
  return text.slice(0, maxLength);
}

/* --------------------------------- Utils -------------------------------- */

function requireKey(request, env) {
  if (!env.API_KEY) throw httpError(503, "api_key_not_configured");
  const provided = request.headers.get("X-GHG-Key") ?? "";
  if (!safeEqual(provided, env.API_KEY)) throw httpError(401, "unauthorized");
}

function requireDetectionsAdmin(request, env) {
  const provided = (request.headers.get("Authorization") ?? "")
    .replace(/^Bearer\s+/i, "")
    .trim();

  const adminKey = env.ADMIN_KEY ?? "";
  const pagePassword = env.DETECTADOS_PASSWORD ?? "";

  if (!adminKey && !pagePassword) {
    throw httpError(503, "admin_key_not_configured");
  }

  const valid =
    (adminKey && safeEqual(provided, adminKey)) ||
    (pagePassword && safeEqual(provided, pagePassword));

  if (!valid) throw httpError(401, "unauthorized");
}

function requireAdmin(request, env) {
  if (!env.ADMIN_KEY) throw httpError(503, "admin_key_not_configured");
  const header = request.headers.get("Authorization") ?? "";
  const provided = header.startsWith("Bearer ") ? header.slice(7) : "";
  if (!safeEqual(provided, env.ADMIN_KEY)) throw httpError(401, "unauthorized");
}

function safeEqual(a, b) {
  const left = String(a);
  const right = String(b);
  if (left.length !== right.length) return false;

  let diff = 0;
  for (let index = 0; index < left.length; index += 1) {
    diff |= left.charCodeAt(index) ^ right.charCodeAt(index);
  }
  return diff === 0;
}

async function readJson(request) {
  const length = Number(request.headers.get("Content-Length") ?? "0");
  if (length > MAX_BODY_BYTES) throw httpError(413, "body_too_large");

  const text = await request.text();
  if (text.length > MAX_BODY_BYTES) throw httpError(413, "body_too_large");
  if (!text) throw httpError(400, "empty_body");

  try {
    return JSON.parse(text);
  } catch {
    throw httpError(400, "invalid_json");
  }
}

function json(data, status = 200, extraHeaders = {}) {
  return new Response(JSON.stringify(data), {
    status,
    headers: {
      "Content-Type": "application/json; charset=utf-8",
      "Cache-Control": "no-store",
      ...CORS_HEADERS,
      ...extraHeaders,
    },
  });
}

function httpError(status, code) {
  const error = new Error(code);
  error.status = status;
  return error;
}
