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
