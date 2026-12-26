// npm run real                    用公開的真實資料開一個獨立的試用環境 → http://127.0.0.1:3241
// npm run real -- 5000            每種流程放 5000 件（平常是 2000）
// npm run real -- --into http://127.0.0.1:3240 500    匯進已經開著的系統，每種流程 500 件
// 下載的檔案和試用環境都在 data-real/，和平常用的 data/ 分開；整個資料夾刪掉就能重來。
//
// 案件：七種流程的真實紀錄，都已去識別，出處和授權寫在 real-flows.mjs。多數不能用在商業用途，所以不放進 repo。
// 員工：紐約市政府 Citywide Payroll Data（NYC Open Data）的部門、職稱、到職日。只抓這三欄，不抓姓名和薪水。
//   https://data.cityofnewyork.us/d/k397-673e
import { createHash } from "node:crypto";
import { existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { client, must, pool, startServer, waitReady } from "./client.mjs";
import { cases, design, flows, sample } from "./real-flows.mjs";

export const home = process.env.REAL_DATA ?? fileURLToPath(new URL("../data-real", import.meta.url));

const STAFF = "https://data.cityofnewyork.us/resource/k397-673e.json?" + new URLSearchParams({
  $select: "agency_name,title_description,agency_start_date",
  $where: "fiscal_year=2024 AND leave_status_as_of_june_30='ACTIVE' AND pay_basis='per Annum' AND agency_start_date IS NOT NULL AND agency_name in('DEPARTMENT OF BUILDINGS','DEPARTMENT OF FINANCE','LAW DEPARTMENT')",
  $order: "agency_name,agency_start_date,title_description,:id", $limit: "6000",
});

async function download(name, url, { md5, range } = {}) {
  const path = `${home}/source/${name}`;
  if (existsSync(path)) return readFileSync(path);
  console.log(`下載 ${name}`);
  for (let i = 0; ; i++) {
    const res = await fetch(url, { headers: range ? { Range: `bytes=0-${range - 1}` } : {}, signal: AbortSignal.timeout(180_000) });
    if (res.status === 429 && i < 4) { await new Promise((r) => setTimeout(r, 20_000)); continue; } // 對方要我們慢一點
    if (!res.ok || (range && res.status !== 206)) throw new Error(`${name} 下載失敗（${res.status}），過幾分鐘再試一次。`);
    const bytes = Buffer.from(await res.arrayBuffer());
    if (md5 && createHash("md5").update(bytes).digest("hex") !== md5) throw new Error(`${name} 的內容和來源公布的檢查碼不一樣。`);
    writeFileSync(path, bytes);
    return bytes;
  }
}

// ---- 員工 ----
/** 公開資料沒有主管關係，這裡每 12 人排一位主管，到職越早越上層。編號也是自己編的。 */
function staffRows(raw, count) {
  const all = JSON.parse(raw);
  const picked = all.filter((_, i) => Math.floor(i * count / all.length) !== Math.floor((i - 1) * count / all.length));
  const groups = Map.groupBy(picked, (p) => p.agency_name);
  let n = 0;
  return [...groups.values()].flatMap((list) => {
    const ids = list.map(() => `N${String(++n).padStart(4, "0")}`);
    return list.map((p, i) => ({ id: ids[i], department: p.agency_name, title: p.title_description, hire: p.agency_start_date.slice(0, 10), manager: i ? ids[Math.floor((i - 1) / 12)] : "" }));
  });
}
const cell = (v) => (/[",\n]/.test(v) ? `"${v.replaceAll('"', '""')}"` : v);
const staffCsv = (rows) => "\ufeff" + [["員工編號", "登入帳號", "姓名", "部門", "職稱", "直屬主管", "到職日"], ...rows.map((r) => [r.id, r.id, `員工 ${r.id}`, r.department, r.title, r.manager, r.hire])].map((r) => r.map(cell).join(",")).join("\r\n");

async function importStaff(call, csv) {
  const edge = "----bpm";
  const raw = Buffer.from(`--${edge}\r\nContent-Disposition: form-data; name="file"; filename="staff.csv"\r\nContent-Type: text/csv\r\n\r\n${csv}\r\n--${edge}--\r\n`);
  return must(call("hr", "POST", "/api/import/employees?commit=true", { raw, type: `multipart/form-data; boundary=${edge}` }));
}

async function createForm(call, def) {
  const { flow, components, roles } = design(def);
  const about = { name: def.name, description: `照${def.from}的真實紀錄畫出來的流程` };
  const own = await must(call("designer", "POST", "/api/flows/own", flow));
  const form = await must(call("designer", "POST", "/api/forms", about));
  const { binding, revision } = await must(call("designer", "POST", `/api/forms/${form.id}/flow`, { versionId: own.versionId, refresh: false, revision: form.revision }));
  for (const c of components.filter((c) => c.options)) binding.fieldMap[c.key] = c.key;
  for (const [id, roleId] of Object.entries(roles)) binding.stages[id] = { mode: roleId ? "manual" : "auto", roleId };
  await must(call("designer", "PUT", `/api/forms/${form.id}`, { ...about, category: def.category, schema: { titleKey: "單號", components }, binding, revision }));
  await must(call("designer", "POST", `/api/forms/${form.id}/publish`));
  return form.id;
}

/** 重演一件，日期用原本的。每一步都由應該處理的人來做，系統停的關卡和紀錄對不上就會失敗。 */
async function replay(call, def, formId, item, person) {
  const who = { "@applicant": person.id, "@manager": person.manager };
  const { id } = await must(call(person.id, "POST", "/api/cases", { formId, submit: true, values: item.values }, item.at));
  for (const s of item.steps) {
    const { role } = def.stages[s.stage];
    await must(call(who[role] ?? role, "POST", `/api/cases/${id}/nodes/${s.stage}/complete`, { values: s.values }, s.at));
  }
  if (item.withdrawn) await must(call(person.id, "POST", `/api/cases/${id}/withdraw`, undefined, item.withdrawn));
  const { status } = await must(call("designer", "GET", `/api/cases/${id}`));
  const wanted = item.withdrawn ? "withdrawn" : item.finished ? "completed" : "running";
  if (status !== wanted) throw new Error(`最後應該是 ${wanted}，系統是 ${status}`);
}

/** 已經有的流程會跳過，可以重跑。 */
async function load(call, count, people) {
  mkdirSync(`${home}/source`, { recursive: true });
  const existing = new Set((await must(call("designer", "GET", "/api/forms"))).map((f) => f.name));
  const missing = flows.filter((f) => !existing.has(f.name));
  if (!missing.length) return;
  // 先全部下載、讀完，有問題就在動到系統之前停下來
  const ready = [];
  for (const def of missing) ready.push({ def, ...cases(def, await download(def.file, def.url, def)) });
  const staff = staffRows(await download("nyc-staff.json", STAFF), people);
  const imported = await importStaff(call, staffCsv(staff));
  if (imported.added + imported.updated + imported.same !== staff.length) throw new Error(`員工匯入不完整：${JSON.stringify(imported).slice(0, 600)}`);
  const applicants = staff.filter((s) => s.manager);
  let bad = 0;
  for (const { def, total, fit } of ready) {
    const start = performance.now(), picked = sample(fit, count), formId = await createForm(call, def), failed = [];
    await pool(picked, 32, async (item, i) => { try { await replay(call, def, formId, item, applicants[(i * 7919) % applicants.length]); } catch (e) { failed.push(`${item.no}：${e.message}`); } });
    console.log(`${def.name}：真實紀錄 ${total} 件，流程圖能表達的 ${fit.length} 件，匯入 ${picked.length - failed.length} 件（${((performance.now() - start) / 1000).toFixed(0)} 秒），對不上的 ${failed.length} 件`);
    for (const f of failed.slice(0, 5)) console.log("  " + f);
    bad += failed.length;
  }
  if (bad) process.exitCode = 1;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const args = process.argv.slice(2), at = args.indexOf("--into"), into = at < 0 ? null : args[at + 1];
  const count = Number(args.find((a) => /^\d+$/.test(a)) ?? (into ? 500 : 2000));
  mkdirSync(home, { recursive: true });
  if (into) await load(client(into), count, 300);
  else {
    const base = `http://127.0.0.1:${process.env.PORT ?? "3241"}`;
    const server = startServer(`${home}/store`, base);
    server.on("exit", (code) => process.exit(code ?? 1));
    try {
      await waitReady(base);
      await load(client(base), count, 1200);
      console.log(`\n  真實資料試用環境：${base}\n`);
      if (args.includes("--once")) { server.removeAllListeners("exit"); server.kill(); }
    } catch (e) { console.error(e.message); server.removeAllListeners("exit"); server.kill(); process.exitCode = 1; }
  }
}
