CREATE TABLE rooms (id TEXT PRIMARY KEY NOT NULL, owner BLOB NOT NULL, name TEXT NOT NULL, created_at INTEGER NOT NULL);
CREATE INDEX rooms_by_owner ON rooms (owner, created_at);
