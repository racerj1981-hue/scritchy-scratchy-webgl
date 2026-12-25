// Local static server for the Scritchy Scratchy full-game web build.
// Run: PORT=8093 "$FREEBUFF_BUN" run serve.ts
import { join, extname, normalize, relative, isAbsolute } from "path";

const root = normalize(import.meta.dir);
const port = Number(process.env.PORT) || 8093;

const mime: Record<string, string> = {
  ".html": "text/html; charset=utf-8",
  ".js": "text/javascript; charset=utf-8",
  ".mjs": "text/javascript; charset=utf-8",
  ".css": "text/css; charset=utf-8",
  ".json": "application/json; charset=utf-8",
  ".wasm": "application/wasm",
  ".data": "application/octet-stream",
  ".bundle": "application/octet-stream",
  ".bin": "application/octet-stream",
  ".png": "image/png",
  ".jpg": "image/jpeg",
  ".jpeg": "image/jpeg",
  ".svg": "image/svg+xml",
  ".ico": "image/x-icon",
  ".txt": "text/plain; charset=utf-8",
  ".xml": "application/xml; charset=utf-8",
};

Bun.serve({
  hostname: "127.0.0.1",
  port,
  async fetch(req) {
    if (req.method !== "GET" && req.method !== "HEAD") {
      return new Response("Method not allowed", { status: 405, headers: { Allow: "GET, HEAD" } });
    }

    const url = new URL(req.url);
    let rel: string;
    try {
      rel = decodeURIComponent(url.pathname);
    } catch {
      return new Response("Bad request", { status: 400 });
    }

    if (rel.endsWith("/")) rel += "index.html";
    rel = rel.replace(/^\/+/, "");

    const path = normalize(join(root, rel));
    const inside = relative(root, path);
    if (inside.startsWith("..") || isAbsolute(inside)) {
      return new Response("Forbidden", { status: 403 });
    }

    const original = Bun.file(path);
    if (!(await original.exists())) {
      return new Response("Not found", { status: 404, headers: { "Content-Type": "text/plain; charset=utf-8" } });
    }

    // Serve a precompressed Brotli sidecar (<file>.br) when the client accepts br.
    // Unity's loader sees the decoded bytes transparently. The sidecars are built with
    // quality 11 and cover the wasm, data and framework.js files in Build/.
    const acceptsBr = /(^|,)\s*br\s*(;|,|$)/i.test(req.headers.get("accept-encoding") || "");
    const sidecar = Bun.file(path + ".br");
    const hasSidecar = !path.toLowerCase().endsWith(".br") && (await sidecar.exists());
    const useBr = acceptsBr && hasSidecar;
    const file = useBr ? sidecar : original;

    const ext = extname(path).toLowerCase();
    const headers: Record<string, string> = {
      "Content-Type": mime[ext] || "application/octet-stream",
      "Content-Length": String(file.size),
      "X-Content-Type-Options": "nosniff",
    };
    if (hasSidecar) headers["Vary"] = "Accept-Encoding";
    if (useBr) headers["Content-Encoding"] = "br";

    const relLower = rel.replace(/\\/g, "/").toLowerCase();
    const isCatalogFile =
      relLower === "streamingassets/aa/catalog.bin" ||
      relLower === "streamingassets/aa/catalog.hash" ||
      relLower === "streamingassets/aa/settings.json";
    if (ext === ".html" || ext === ".js" || ext === ".css" || isCatalogFile) {
      headers["Cache-Control"] = "no-cache";
    } else if (ext === ".wasm" || ext === ".data" || ext === ".bundle" || ext === ".bin") {
      headers["Cache-Control"] = "public, max-age=86400";
    } else {
      headers["Cache-Control"] = "public, max-age=3600";
    }

    if (req.method === "HEAD") return new Response(null, { headers });
    return new Response(file, { headers });
  },
});

console.log(`Scritchy Scratchy Web: http://127.0.0.1:${port}`);
