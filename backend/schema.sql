-- GHG AntiCheat · esquema D1 (SQLite)
-- Ejecutar con:
--   wrangler d1 execute ghg-anticheat --remote --file=schema.sql

PRAGMA foreign_keys = ON;

CREATE TABLE IF NOT EXISTS clients (
  install_id      TEXT PRIMARY KEY,
  machine_hash    TEXT NOT NULL,
  steam_id        TEXT,
  player_name     TEXT,
  first_seen      TEXT NOT NULL,
  last_seen       TEXT NOT NULL,
  client_version  TEXT,
  last_status     TEXT,
  last_score      INTEGER,
  game_found      INTEGER NOT NULL DEFAULT 0,
  game_pid        INTEGER,
  game_process    TEXT,
  game_path       TEXT,
  installation    TEXT,
  windows_user    TEXT,
  windows_version TEXT,
  is_elevated     INTEGER NOT NULL DEFAULT 0,
  total_reports   INTEGER NOT NULL DEFAULT 0,
  last_country    TEXT
);

CREATE INDEX IF NOT EXISTS idx_clients_last_seen ON clients(last_seen DESC);
CREATE INDEX IF NOT EXISTS idx_clients_status ON clients(last_status);

CREATE TABLE IF NOT EXISTS reports (
  id             INTEGER PRIMARY KEY AUTOINCREMENT,
  install_id     TEXT NOT NULL,
  machine_hash   TEXT NOT NULL,
  steam_id       TEXT,
  received_at    TEXT NOT NULL,
  client_version TEXT,
  status         TEXT NOT NULL,
  score          INTEGER NOT NULL,
  summary        TEXT,
  game_found     INTEGER NOT NULL DEFAULT 0,
  game_pid       INTEGER,
  game_process   TEXT,
  game_path      TEXT,
  installation   TEXT,
  event_count    INTEGER NOT NULL DEFAULT 0,
  finding_count  INTEGER NOT NULL DEFAULT 0,
  country        TEXT,
  payload_json   TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS idx_reports_received ON reports(received_at DESC);
CREATE INDEX IF NOT EXISTS idx_reports_install ON reports(install_id, received_at DESC);
CREATE INDEX IF NOT EXISTS idx_reports_status ON reports(status);

CREATE TABLE IF NOT EXISTS events (
  id          INTEGER PRIMARY KEY AUTOINCREMENT,
  report_id   INTEGER NOT NULL,
  install_id  TEXT NOT NULL,
  occurred_at TEXT NOT NULL,
  severity    TEXT NOT NULL,
  category    TEXT NOT NULL,
  message     TEXT NOT NULL,
  detail      TEXT,
  FOREIGN KEY (report_id) REFERENCES reports(id) ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS idx_events_report ON events(report_id);
CREATE INDEX IF NOT EXISTS idx_events_install ON events(install_id, occurred_at DESC);

-- Detecciones evidentes (cheat confirmado) para la vista privada /detectados
CREATE TABLE IF NOT EXISTS detections (
  id             INTEGER PRIMARY KEY AUTOINCREMENT,
  report_id      INTEGER NOT NULL UNIQUE,
  detected_at    TEXT NOT NULL,
  install_id     TEXT NOT NULL,
  machine_hash   TEXT,
  steam_id       TEXT,
  player_name    TEXT,
  game_process   TEXT,
  game_path      TEXT,
  installation   TEXT,
  client_version TEXT,
  status         TEXT NOT NULL,
  score          INTEGER NOT NULL,
  summary        TEXT,
  finding_code   TEXT,
  finding_title  TEXT,
  finding_detail TEXT,
  findings_json  TEXT,
  country        TEXT
);

CREATE INDEX IF NOT EXISTS idx_detections_detected ON detections(detected_at DESC);
CREATE INDEX IF NOT EXISTS idx_detections_install ON detections(install_id, detected_at DESC);

-- Estado en vivo de los servidores (lo publica backend/server-status-bridge.js)
CREATE TABLE IF NOT EXISTS server_status (
  address     TEXT PRIMARY KEY,
  hostname    TEXT,
  map         TEXT,
  players     INTEGER NOT NULL DEFAULT 0,
  max_players INTEGER NOT NULL DEFAULT 0,
  ping_ms     INTEGER,
  players_json TEXT,
  players_updated_at TEXT,
  score_ct    INTEGER,
  score_tt    INTEGER,
  updated_at  TEXT NOT NULL
);

-- Historial de mixes (últimos 40 globales)
CREATE TABLE IF NOT EXISTS mix_matches (
  id               INTEGER PRIMARY KEY AUTOINCREMENT,
  server_address   TEXT NOT NULL,
  server_label     TEXT NOT NULL,
  map              TEXT,
  started_at       TEXT,
  ended_at         TEXT NOT NULL,
  duration_seconds INTEGER NOT NULL DEFAULT 0,
  score_ct         INTEGER NOT NULL DEFAULT 0,
  score_tt         INTEGER NOT NULL DEFAULT 0,
  winner           TEXT,
  end_reason       TEXT NOT NULL DEFAULT 'normal',
  mvp_name         TEXT,
  mvp_kills        INTEGER,
  created_at       TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS idx_mix_created ON mix_matches(id DESC);

CREATE TABLE IF NOT EXISTS mix_players (
  id         INTEGER PRIMARY KEY AUTOINCREMENT,
  match_id   INTEGER NOT NULL,
  name       TEXT NOT NULL,
  steamid    TEXT,
  team       TEXT,
  is_left    INTEGER NOT NULL DEFAULT 0,
  kills      INTEGER NOT NULL DEFAULT 0,
  deaths     INTEGER NOT NULL DEFAULT 0,
  assists    INTEGER NOT NULL DEFAULT 0,
  hs         INTEGER NOT NULL DEFAULT 0,
  kd         REAL NOT NULL DEFAULT 0
);

CREATE INDEX IF NOT EXISTS idx_mix_players_match ON mix_players(match_id);

-- Pedidos de jugadores entre servidores (/ghgneed)
CREATE TABLE IF NOT EXISTS need_messages (
  id             INTEGER PRIMARY KEY AUTOINCREMENT,
  from_address   TEXT NOT NULL,
  target_address TEXT NOT NULL,
  player_name    TEXT NOT NULL,
  players        INTEGER NOT NULL,
  target         INTEGER NOT NULL,
  created_at     TEXT NOT NULL,
  delivered      INTEGER NOT NULL DEFAULT 0
);

CREATE INDEX IF NOT EXISTS idx_need_target ON need_messages(target_address, delivered);

CREATE TABLE IF NOT EXISTS releases (
  version      TEXT PRIMARY KEY,
  url          TEXT NOT NULL,
  sha256       TEXT NOT NULL,
  size         INTEGER,
  notes        TEXT,
  published_at TEXT NOT NULL,
  active       INTEGER NOT NULL DEFAULT 1
);

-- Publicación inicial. Los valores corresponden al ejecutable publicado.
INSERT OR IGNORE INTO releases (version, url, sha256, size, notes, published_at, active)
VALUES (
  '1.0.0',
  'https://github.com/FedericoFantacone/ghg/releases/download/v1.0.0/GHG-AntiCheat.exe',
  '65c77cf92dc3058162af181e59474449a25b5be32aa9349112ed38fd0d662fdf',
  61420174,
  'Primera versión pública de GHG AntiCheat.',
  '2026-12-06T00:00:00Z',
  1
);

CREATE TABLE IF NOT EXISTS banned_installs (
  install_id TEXT PRIMARY KEY,
  reason     TEXT,
  created_at TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS web_visits (
  id          INTEGER PRIMARY KEY AUTOINCREMENT,
  visited_at  TEXT NOT NULL,
  ip          TEXT,
  country     TEXT,
  city        TEXT,
  path        TEXT,
  referrer    TEXT,
  user_agent  TEXT
);

CREATE INDEX IF NOT EXISTS idx_web_visits_date ON web_visits(visited_at);
CREATE INDEX IF NOT EXISTS idx_web_visits_ip ON web_visits(ip);
