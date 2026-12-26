// real-data.mjs 和 load-test.mjs 共用：重複使用連線的 HTTP 呼叫、分批同時做
import { spawn } from "node:child_process";
import { existsSync } from "node:fs";
import http from "node:http";
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";

/** 直接執行建置好的後端（不透過 dotnet run，才關得掉）。資料放在 store。 */
export function startServer(store, base, extra = {}) {
  const root = fileURLToPath(new URL("..", import.meta.url));
  const dll = process.env.BPM_DLL ?? `${root}api/bin/Release/net9.0/Bpm.Api.dll`;
  if (!existsSync(dll)) { console.error("先跑一次 npm start，把網頁和後端建置好。"); process.exit(1); }
  const cwd = process.env.BPM_DLL ? dirname(dll) : `${root}api`;
  return spawn("dotnet", [dll], { cwd, stdio: "inherit", env: { Logging__LogLevel__Default: "Warning", ...process.env, Auth__Mode: "DevSwitch", Seed__Demo: "true", Storage__Root: store, Mail__Mode: "Simulate", ASPNETCORE_URLS: base, ...extra } });
}

export const client = (base, connections = 64) => {
  const agent = new http.Agent({ keepAlive: true, maxSockets: connections });
  const { hostname, port } = new URL(base);
  /** at 是這個動作原本發生的時間，匯入舊紀錄才需要。
   *  不丟例外：連線失敗回 status 0，讓呼叫的人自己算進失敗。 */
  return (user, method, path, body, at) => new Promise((done) => {
    const raw = body === undefined ? undefined : Buffer.isBuffer(body?.raw) ? body.raw : Buffer.from(JSON.stringify(body));
    const req = http.request({ agent, hostname, port, method, path, timeout: 60_000, headers: { "X-Dev-User": user, ...(at && { "X-Dev-Time": new Date(at).toISOString() }), ...(raw && { "Content-Type": body.type ?? "application/json", "Content-Length": raw.length }) } }, (res) => {
      const chunks = [];
      res.on("data", (c) => chunks.push(c));
      res.on("error", (e) => done({ status: 0, data: e.message }));
      res.on("end", () => {
        const text = Buffer.concat(chunks).toString();
        let data = text;
        try { data = text ? JSON.parse(text) : null; } catch { /* 不是 JSON 就給原文 */ }
        done({ status: res.statusCode, data });
      });
    });
    req.on("timeout", () => req.destroy(new Error("超過 60 秒沒有回應")));
    req.on("error", (e) => done({ status: 0, data: e.message }));
    req.end(raw);
  });
};

export const must = async (promise) => {
  const r = await promise;
  if (r.status < 200 || r.status > 299) throw new Error(`${r.status} ${JSON.stringify(r.data)}`);
  return r.data;
};

/** 同時最多做 size 件。 */
export async function pool(items, size, work) {
  let next = 0;
  await Promise.all(Array.from({ length: Math.min(size, items.length) }, async () => { while (next < items.length) { const i = next++; await work(items[i], i); } }));
}

/** 固定種子的亂數，每次跑的內容都一樣。 */
export const random = (seed) => () => { seed = (seed + 0x6d2b79f5) | 0; let t = Math.imul(seed ^ (seed >>> 15), 1 | seed); t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t; return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };

export const waitReady = async (base) => {
  for (let i = 0; i < 240; i++) {
    try { if ((await fetch(`${base}/healthz`)).ok) return; } catch { /* 還在啟動 */ }
    await new Promise((r) => setTimeout(r, 250));
  }
  throw new Error(`${base} 一直沒有啟動好`);
};
