CREATE TABLE trophies (
  room TEXT NOT NULL,
  run INTEGER NOT NULL,
  player BLOB NOT NULL,
  PRIMARY KEY (room, run, player)
) WITHOUT ROWID;
