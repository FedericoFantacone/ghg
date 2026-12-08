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
