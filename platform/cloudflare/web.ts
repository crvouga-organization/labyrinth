// Unity requests its normal compressed URLs. Only the short manifests and
// content-addressed parts are static assets, all within Workers' 25 MiB limit.
const partSize = 8 * 1024 * 1024;
const build = /^\/play\/[a-f0-9]{64}\/Build\/[A-Za-z0-9_-]{1,64}\.(wasm|data|framework\.js)(\.gz|\.br)?$/;
const ingredients = /^\/play\/[a-f0-9]{64}\/StreamingAssets\/Ingredients\/[a-f0-9]{64}\.ingredient$/;
const missing = (status = 404) => new Response(null, { status });

export async function player(request: Request, path: string, assets?: Fetcher) {
  const file = build.exec(path);
  if (!assets || (!file && !ingredients.test(path))) return missing();
  if (request.method !== "GET" && request.method !== "HEAD") return missing(405);

  // Only fixed paths inside this Worker version's binding. No cookies, Range,
  // remote hostnames, redirect targets or other client headers reach the store.
  const recipe = await assets.fetch("https://assets.local" + path + ".parts.json");
  if (recipe.status !== 200) return missing();
  const plan = await recipe.json<{ length: number; chunks: string[] }>().catch(() => null);
  if (!plan || !Number.isSafeInteger(plan.length) || plan.length <= 0 || !Array.isArray(plan.chunks) ||
      plan.chunks.length > 48 || plan.chunks.length !== Math.ceil(plan.length / partSize) ||
      plan.chunks.some(id => typeof id !== "string" || !/^[0-9a-f]{64}$/.test(id))) return missing(502);

  const headers = new Headers({
    "Content-Type": file?.[1] === "wasm" ? "application/wasm" :
      file?.[1] === "framework.js" ? "application/javascript" : "application/octet-stream",
    "Content-Length": String(plan.length),
    "X-Content-Type-Options": "nosniff",
    "Cache-Control": "public, max-age=31536000, immutable, no-transform",
    "Cross-Origin-Resource-Policy": "same-origin",
  });
  if (file?.[2]) headers.set("Content-Encoding", file[2] === ".gz" ? "gzip" : "br");
  if (request.method === "HEAD") return new Response(null, { headers, encodeBody: "manual" });

  let index = 0;
  const stream = new ReadableStream<Uint8Array>({
    async pull(controller) {
      const digest = plan.chunks[index];
      const expected = Math.min(partSize, plan.length - index * partSize);
      const part = await assets.fetch("https://assets.local/play/parts/" + digest + ".bin");
      if (part.status !== 200) throw new Error("Missing player part");
      const data = await part.arrayBuffer();
      const hash = new Uint8Array(await crypto.subtle.digest("SHA-256", data));
      if (data.byteLength !== expected ||
          Array.from(hash, b => b.toString(16).padStart(2, "0")).join("") !== digest)
        throw new Error("Damaged player part");
      controller.enqueue(new Uint8Array(data));
      if (++index === plan.chunks.length) controller.close();
    },
  }, { highWaterMark: 0 });
  // FixedLengthStream keeps native download progress available and aborts a
  // partial response if a later part is missing or invalid.
  const output = new FixedLengthStream(plan.length);
  void stream.pipeTo(output.writable).catch(() => {});
  return new Response(output.readable, { headers, encodeBody: "manual" });
}
