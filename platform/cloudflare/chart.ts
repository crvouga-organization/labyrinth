// A chart belongs to one room and never advances with the save generation.
// Keep only a bounded part in the Worker, including on ambiguous retries.
const partBytes = 512 * 1024;
const maxBytes = 64 * 1024 * 1024;
const status = (code: number) => new Response(null, { status: code });
type Metadata = { seed: string | null; bytes: number | null };

export class Chart {
  private readonly sql: SqlStorage;
  private uploading?: { epoch: number; size: number };

  constructor(sql: SqlStorage) {
    this.sql = sql;
    sql.exec("CREATE TABLE IF NOT EXISTS chart (id INTEGER PRIMARY KEY, seed TEXT, bytes INTEGER)");
    sql.exec("CREATE TABLE IF NOT EXISTS chart_parts (offset INTEGER PRIMARY KEY, body BLOB NOT NULL)");
  }

  private metadata() {
    return this.sql.exec<Metadata>("SELECT seed, bytes FROM chart WHERE id = 1").toArray()[0];
  }

  // Only a directory lookup supplies the seed. Pin the choice before starting
  // the authority. A null seed selects the installed collection.
  admit(seed: string | null) {
    const chart = this.metadata();
    if (chart) return chart.seed === seed;
    this.sql.exec("INSERT INTO chart VALUES (1, ?, NULL)", seed);
    return true;
  }

  pending() {
    const chart = this.metadata();
    return chart?.seed != null && chart.bytes === null;
  }

  clear() {
    this.sql.exec("DELETE FROM chart_parts");
    this.sql.exec("DELETE FROM chart");
  }

  read(current: () => boolean) {
    const bytes = this.metadata()?.bytes;
    if (bytes == null) return status(204);
    const { count, size } = this.sql.exec(
      "SELECT count(*) AS count, sum(length(body)) AS size FROM chart_parts",
    ).one();
    if (size !== bytes || count !== Math.ceil(bytes / partBytes)) return status(500);
    const stream = new FixedLengthStream(bytes);
    const writer = stream.writable.getWriter();
    const send = async () => {
      for (let offset = 0; offset < bytes; offset += partBytes) {
        if (!current()) throw new Error("Chart writer expired");
        const { body } = this.sql.exec<{ body: ArrayBuffer }>(
          "SELECT body FROM chart_parts WHERE offset = ?", offset,
        ).one();
        if (body.byteLength !== Math.min(partBytes, bytes - offset)) throw new Error("Invalid chart part");
        await writer.write(body);
      }
      await writer.close();
    };
    void send().catch(error => writer.abort(error)).catch(() => {});
    return new Response(stream.readable, {
      headers: { "Content-Type": "application/octet-stream", "Content-Length": String(bytes) },
    });
  }

  async write(epoch: number, request: Request, current: () => boolean) {
    const chart = this.metadata();
    if (chart?.seed == null) return status(409);
    const length = request.headers.get("Content-Length");
    if (length === null) return status(411);
    if (!/^(0|[1-9][0-9]*)$/.test(length)) return status(400);
    const size = Number(length);
    if (size > maxBytes) return status(413);
    if (!Number.isInteger(size) || size <= 0 || !request.body) return status(400);
    const retry = chart.bytes !== null;
    if (retry && size !== chart.bytes) return status(409);
    // A timed-out PUT may still be streaming. Retry only a possible match.
    // Once published, the ordinary comparison below checks every byte.
    if (this.uploading?.epoch === epoch) return status(size === this.uploading.size ? 503 : 409);

    // A failed upload has no published length. A fresh writer may discard
    // its staging rows, even after eviction or a Container replacement.
    this.uploading = { epoch, size };
    let published = retry;
    try {
      if (!retry) this.sql.exec("DELETE FROM chart_parts");
      let offset = 0;
      let filled = 0;
      const buffer = new Uint8Array(Math.min(partBytes, size));
      for await (const chunk of request.body) {
        if (!current()) return status(409);
        if (offset + filled + chunk.length > size) return status(413);
        for (let at = 0; at < chunk.length;) {
          const take = Math.min(chunk.length - at, buffer.length - filled);
          buffer.set(chunk.subarray(at, at + take), filled);
          at += take;
          filled += take;
          if (filled !== buffer.length && offset + filled !== size) continue;
          const part = buffer.subarray(0, filled);
          if (retry) {
            if (!this.sql.exec("SELECT 1 FROM chart_parts WHERE offset = ? AND body = ?", offset, part)
              .toArray().length) return status(409);
          } else {
            this.sql.exec("INSERT INTO chart_parts VALUES (?, ?)", offset, part);
          }
          offset += filled;
          filled = 0;
        }
      }
      if (!current()) return status(409);
      if (offset !== size) return status(400);
      // This single synchronous write makes all previously stored parts visible.
      if (!retry) this.sql.exec("UPDATE chart SET bytes = ? WHERE id = 1", size);
      published = true;
      return status(204);
    } finally {
      if (this.uploading?.epoch === epoch) {
        this.uploading = undefined;
        if (!published && current()) this.sql.exec("DELETE FROM chart_parts");
      }
    }
  }
}
