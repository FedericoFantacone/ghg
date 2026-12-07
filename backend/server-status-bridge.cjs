#!/usr/bin/env node
/*
 * GHG AntiCheat · puente de estado de servidores CS 1.6
 *
 * Consulta los tres servidores por UDP (A2S_INFO + A2S_PLAYER) y publica
 * el resultado en el Worker, que lo guarda en D1 para la web.
 *
 * Uso:
 *   API_KEY=tu-clave node server-status-bridge.cjs
 *
 * Variables de entorno:
 *   API_URL   default https://api.granhermanogaming.com
 *   API_KEY   requerida (misma API_KEY del Worker)
 *   INTERVAL  default 30000 (ms)
 *   TIMEOUT   default 3000 (ms)
 *   MAXPLAYERS  límite de jugadores por server a publicar (default 32)
 */

const dgram = require("node:dgram");

const API_URL = (process.env.API_URL || "https://api.granhermanogaming.com").replace(/\/+$/, "");
const API_KEY = process.env.API_KEY || "";
const INTERVAL = Math.max(5000, Number(process.env.INTERVAL) || 30000);
const TIMEOUT = Math.max(500, Number(process.env.TIMEOUT) || 3000);
const MAX_PLAYERS = Math.max(1, Math.min(64, Number(process.env.MAXPLAYERS) || 32));

const SERVERS = [
  { address: "45.235.98.64:27015", host: "45.235.98.64", port: 27015 },
  { address: "45.235.99.18:27043", host: "45.235.99.18", port: 27043 },
  { address: "45.235.99.18:27016", host: "45.235.99.18", port: 27016 },
];

const INFO_REQUEST = Buffer.concat([
  Buffer.from([0xff, 0xff, 0xff, 0xff]),
  Buffer.from("TSource Engine Query\0", "ascii"),
]);

function udpQuery(host, port, request, expectedType, timeout) {
  return new Promise(resolve => {
    const socket = dgram.createSocket("udp4");
    let settled = false;
    let data = Buffer.alloc(0);
    const start = Date.now();

    const finish = result => {
      if (settled) return;
      settled = true;
      try { socket.close(); } catch {}
      resolve(result);
    };

    socket.on("message", msg => {
      data = Buffer.concat([data, msg]);
      if (expectedType !== null && data.length >= 5 && data[4] === expectedType) {
        finish({ ok: true, data, ping: Date.now() - start });
      } else if (expectedType === null) {
        finish({ ok: true, data, ping: Date.now() - start });
      }
    });
    socket.on("error", err => finish({ error: err.code }));
    socket.send(request, port, host);
    setTimeout(() => finish(data.length > 0
      ? { ok: true, data, ping: Date.now() - start }
      : { error: "timeout" }), timeout);
  });
}

function readString(buf, offset) {
  const end = buf.indexOf(0, offset);
  if (end < 0) return { value: "", next: buf.length };
  return { value: buf.toString("utf8", offset, end), next: end + 1 };
}

function parseInfo(msg, server) {
  if (msg.length < 12 || msg[0] !== 0xff || msg[3] !== 0xff) {
    return { address: server.address, error: "invalid_response" };
  }

  let p = 4;
  const type = msg[p++];
  let hostname = "";
  let map = "";
  let players = 0;
  let maxPlayers = 0;

  if (type === 0x6d) {
    // Formato viejo de GoldSrc (S2A_INFO_DETAILED): el que usan estos servidores.
    const address = readString(msg, p); p = address.next;
    const name = readString(msg, p); p = name.next;
    const mapName = readString(msg, p); p = mapName.next;
    p = readString(msg, p).next; // carpeta (cstrike)
    p = readString(msg, p).next; // juego (GHGAMING)

    hostname = name.value.slice(0, 128);
    map = mapName.value.slice(0, 64);
    players = msg[p++] ?? 0;
    maxPlayers = msg[p++] ?? 0;
    p += 4; // protocolo, tipo, entorno, visibilidad

    const mod = msg[p++] ?? 0;
    if (mod === 1) {
      p = readString(msg, p).next; // url
      p = readString(msg, p).next; // download
      p += 1 + 4 + 4 + 1 + 1;
    }
  } else if (type === 0x49) {
    // Formato Source moderno (por si el hosting actualiza ReHLDS).
    p++; // protocolo
    const name = readString(msg, p); p = name.next;
    const mapName = readString(msg, p); p = mapName.next;
    p = readString(msg, p).next; // carpeta
    p = readString(msg, p).next; // juego

    hostname = name.value.slice(0, 128);
    map = mapName.value.slice(0, 64);
    p += 2; // appid
    players = msg[p++] ?? 0;
    maxPlayers = msg[p++] ?? 0;
  } else {
    return { address: server.address, error: "unexpected_type_" + type.toString(16) };
  }

  const valid = maxPlayers > 0 && maxPlayers <= 128 && players >= 0 && players <= maxPlayers;
  if (!valid) {
    return {
      address: server.address,
      error: "invalid_counts_" + players + "_" + maxPlayers,
    };
  }

  return { address: server.address, hostname, map, players, maxPlayers };
}

async function queryPlayers(server, timeout) {
  const players = [];

  // 1) pedir challenge
  const challengeReq = Buffer.concat([Buffer.from([0xff, 0xff, 0xff, 0xff, 0x55, 0, 0, 0, 0])]);
  const challengeRes = await udpQuery(server.host, server.port, challengeReq, 0x41, timeout);
  if (!challengeRes.ok || !challengeRes.data || challengeRes.data.length < 9) return players;

  const challenge = challengeRes.data.subarray(5, 9);

  // 2) pedir la lista
  const playerReq = Buffer.concat([Buffer.from([0xff, 0xff, 0xff, 0xff, 0x55]), challenge]);
  const playerRes = await udpQuery(server.host, server.port, playerReq, 0x44, timeout);
  if (!playerRes.ok || !playerRes.data || playerRes.data[4] !== 0x44) return players;

  const buf = playerRes.data;
  const count = buf[5];
  let p = 6;
  for (let i = 0; i < count && p < buf.length && players.length < MAX_PLAYERS; i++) {
    p++; // index
    const name = readString(buf, p); p = name.next;
    if (p + 8 > buf.length) break;
    const score = buf.readInt32LE(p); p += 4;
    const duration = buf.readFloatLE(p); p += 4;
    if (name.value) players.push({ name: name.value.slice(0, 64), score, duration: Math.round(duration) });
  }

  return players;
}

async function queryServer(server) {
  const infoRes = await udpQuery(server.host, server.port, INFO_REQUEST, 0x6d, TIMEOUT);
  const info = infoRes.ok ? parseInfo(infoRes.data, server) : { address: server.address, error: infoRes.error || "timeout" };

  if (info.error) {
    return { address: server.address, error: info.error };
  }

  let players = [];
  try {
    players = await queryPlayers(server, TIMEOUT);
  } catch {
    players = [];
  }

  return {
    address: server.address,
    hostname: info.hostname,
    map: info.map,
    players: info.players,
    maxPlayers: info.maxPlayers,
    ping: infoRes.ping ?? null,
    playerList: players,
  };
}

async function publish(servers) {
  if (!API_KEY) {
    console.error("[ghg] API_KEY no configurada");
    return;
  }

  try {
    const response = await fetch(`${API_URL}/api/v1/servers/update`, {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
        "X-GHG-Key": API_KEY,
      },
      body: JSON.stringify({ servers }),
    });
    const text = await response.text();
    if (!response.ok) {
      console.error(`[ghg] publicación falló: ${response.status} ${text.slice(0, 200)}`);
      return;
    }
    console.log(`[ghg] ${new Date().toISOString()} · publicados ${servers.length} servidores`);
  } catch (error) {
    console.error(`[ghg] error de red: ${error.message}`);
  }
}

async function tick() {
  const results = await Promise.all(SERVERS.map(queryServer));
  const servers = [];

  for (const result of results) {
    if (result.error) {
      console.warn(`[ghg] ${result.address}: ${result.error}`);
      continue;
    }
    console.log(`[ghg] ${result.address}: ${result.players}/${result.maxPlayers} · ${result.map} · ${result.playerList.length} jugadores`);
    servers.push(result);
  }

  await publish(servers);
}

console.log("[ghg] puente de estado iniciado ·", SERVERS.map(s => s.address).join(", "));
tick();
setInterval(tick, INTERVAL);
