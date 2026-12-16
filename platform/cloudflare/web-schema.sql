-- Independent browser directory and permanent award ledger. Safe to replay.
CREATE TABLE IF NOT EXISTS web_rooms (
  id TEXT PRIMARY KEY NOT NULL CHECK (length(id) = 32 AND id NOT GLOB '*[^0-9a-f]*'),
  owner BLOB NOT NULL,
  name TEXT NOT NULL,
  created_at INTEGER NOT NULL,
  seed TEXT CHECK (
    seed IS NULL OR (
      length(seed) BETWEEN 1 AND 20 AND seed NOT GLOB '*[^0-9]*'
      AND (seed = '0' OR substr(seed, 1, 1) <> '0')
      AND (length(seed) < 20 OR seed <= '18446744073709551615')
    )
  )
);
CREATE INDEX IF NOT EXISTS web_rooms_by_owner ON web_rooms (owner, created_at);
CREATE TABLE IF NOT EXISTS web_trophies (
  room TEXT NOT NULL,
  run INTEGER NOT NULL,
  player BLOB NOT NULL,
  PRIMARY KEY (room, run, player)
) WITHOUT ROWID;
