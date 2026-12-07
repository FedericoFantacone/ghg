#!/usr/bin/env node
/*
 * GHG AntiCheat · puente de estado de servidores CS 1.6
 *
 * Cloudflare Workers no soporta UDP, y los servidores GoldSource solo
 * responden consultas A2S por UDP. Este script corre en una máquina con Node
 * (por ejemplo una de las PCs o un servidor), consulta los tres servers y
 * publica el resultado en el Worker, que lo guarda en D1 para la web.
 *
 * Uso:
 *   API_KEY=tu-clave node server-status-bridge.js
 *
 * Variables de entorno:
 *   API_URL   default https://api.ghg.liminal-code.com
 *   API_KEY   requerida (misma API_KEY del Worker)
 *   INTERVAL  default 30000 (ms)
 *   TIMEOUT   default 3000 (ms)
 */

const dgram = require("node:dgram");

const API_URL = (process.env.API_URL || "https://api.ghg.liminal-code.com").replace(/\/+$/, "");
const API_KEY = process.env.API_KEY || "";
const INTERVAL = Math.max(5000, Number(process.env.INTERVAL) || 30000);
const TIMEOUT = Math.max(500, Number(process.env.TIMEOUT) || 3000);

const SERVERS = [
  { address: "45.235.98.64:27015", host: "45.235.98.64", port: 27015 },
  { address: "45.235.99.18:27043", host: "45.235.99.18", port: 27043 },
  { address: "45.235.99.18:27016", host: "45.235.99.18", port: 27016 },
];

const REQUEST = Buffer.concat([
  Buffer.from([0xff, 0xff, 0xff, 0xff]),
  Buffer.from("TSource Engine Query\0", "ascii"),
]);

function queryA2s(server) {
  return new Promise(resolve => {
    const socket = dgram.createSocket("udp4");
    let settled = false;

    const finish = result => {
      if (settled) return;
      settled = true;
      socket.close();
      resolve(result);
    };

    socket.once("message", msg => finish(parseInfo(msg, server)));
    socket.once("error", err => finish({ address: server.address, error: err.code }));
    socket.send(REQUEST, server.port, server.host);
    setTimeout(() => finish({ address: server.address, error: "timeout" }), TIMEOUT);
  });
}

function readString(buf, offset) {
  const end = buf.indexOf(0, offset);
  if (end < 0) return { value: "", next: buf.length };
  return { value: buf.toString("ascii", offset, end), next: end + 1 };
}

function parseInfo(msg, server) {
  if (msg.length < 12 || msg[0] !== 0xff || msg[3] !== 0xff) {
    return { address: server.address, error: "invalid_response" };
  }

  let p = 4;
  const type = msg[p++];
  if (type !== 0x6d && type !== 0x49) {
    return { address: server.address, error: `unexpected_type_${type.toString(16)}` };
  }

  // GoldSource (type 'm') responde con 5 cadenas:
  //   address\0, hostname\0, map\0, gameDir\0, description\0
  // Source (type 'I') usa 4 cadenas + version + appid.
  const strings = [];
  const stringCount = type === 0x6d ? 5 : 4;
  for (let i = 0; i < stringCount; i++) {
    const value = readString(msg, p);
    strings.push(value.value);
    p = value.next;
  }

  const address = strings[0] || server.address;
  const name = type === 0x6d ? strings[1] : strings[0];
  const map = type === 0x6d ? strings[2] : strings[1];

  if (type === 0x49) p += 2; // appid

  // Buscar el par players/maxPlayers: números plausibles seguidos de
  // dedicado (D/L/P o d/l/p) o del protocolo (48 = 0x30).
  const dedicated = b => [0x44, 0x4c, 0x50, 0x64, 0x6c, 0x70, 0x30].includes(b);
  let players = 0;
  let maxPlayers = 0;

  for (let i = p; i < Math.min(p + 6, msg.length - 1); i++) {
    const a = msg[i];
    const b = msg[i + 1];
    if (a <= 128 && b >= a && b <= 128 && dedicated(msg[i + 2])) {
      players = a;
      maxPlayers = b;
      break;
    }
  }

  if (address && address.includes(":")) server.displayAddress = address;

  return {
    address: server.address,
    hostname: String(name).slice(0, 128),
    map: String(map).slice(0, 64),
    players,
    maxPlayers,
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
  const results = await Promise.all(SERVERS.map(queryA2s));
  const servers = results.filter(r => !r.error);

  for (const result of results) {
    if (result.error) console.warn(`[ghg] ${result.address}: ${result.error}`);
    else console.log(`[ghg] ${result.address}: ${result.players}/${result.maxPlayers} · ${result.map}`);
  }

  await publish(servers);
}

console.log("[ghg] puente de estado iniciado ·", SERVERS.map(s => s.address).join(", "));
tick();
setInterval(tick, INTERVAL);
