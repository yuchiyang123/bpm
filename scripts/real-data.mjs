// npm run real             用公開的真實資料開一個獨立的試用環境 → http://127.0.0.1:3241
// npm run real -- 1000     只放前 1000 件案件
// 資料放在 data-real/，和平常用的 data/ 完全分開；整個資料夾刪掉就能重來。
//
// 案件：荷蘭恩荷芬理工大學 2017–2018 年的國內差旅報銷簽核紀錄，已去識別。
//   van Dongen, B.F. (2020). BPI Challenge 2020: Domestic Declarations. 4TU.ResearchData.
//   https://doi.org/10.4121/uuid:3f422315-ed9d-4882-891f-e180b5b4feb5　授權 CC BY-NC 4.0，不能用在商業用途，所以不放進 repo。
// 員工：紐約市政府 Citywide Payroll Data（NYC Open Data）的部門、職稱、到職日。只抓這三欄，不抓姓名和薪水。
//   https://data.cityofnewyork.us/d/k397-673e
import { createHash } from "node:crypto";
import { existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { gunzipSync } from "node:zlib";
import { client, must, pool, startServer, waitReady } from "./client.mjs";

export const home = process.env.REAL_DATA ?? fileURLToPath(new URL("../data-real", import.meta.url));
const port = process.env.PORT ?? "3241";
const base = `http://127.0.0.1:${port}`;
const limit = Number(process.argv.find((a) => /^\d+$/.test(a)) ?? Infinity);
const Staff = 1200;

const LOG = { url: "https://data.4tu.nl/file/6a0a26d2-82d0-4018-b1cd-89afb0e8627f/6eeb0328-f991-48c7-95f2-35033504036e", md5: "6a78c39491498363ce4788e0e8ca75ef" };
const STAFF = "https://data.cityofnewyork.us/resource/k397-673e.json?" + new URLSearchParams({
  $select: "agency_name,title_description,agency_start_date",
  $where: "fiscal_year=2024 AND leave_status_as_of_june_30='ACTIVE' AND pay_basis='per Annum' AND agency_start_date IS NOT NULL AND agency_name in('DEPARTMENT OF BUILDINGS','DEPARTMENT OF FINANCE','LAW DEPARTMENT')",
  $order: "agency_name,agency_start_date,title_description,:id", $limit: "6000",
});

async function download(name, url, md5) {
  const path = `${home}/source/${name}`;
  if (existsSync(path)) return readFileSync(path);
  console.log(`下載 ${name}`);
  const res = await fetch(url, { signal: AbortSignal.timeout(120_000) });
  if (!res.ok) throw new Error(`${name} 下載失敗（${res.status}），過幾分鐘再試一次。`);
  const bytes = Buffer.from(await res.arrayBuffer());
  if (md5 && createHash("md5").update(bytes).digest("hex") !== md5) throw new Error(`${name} 的內容和來源公布的檢查碼不一樣。`);
  writeFileSync(path, bytes);
  return bytes;
}

// ---- 員工 ----
/** 公開資料沒有主管關係，這裡每 12 人排一位主管，到職越早越上層。編號也是自己編的。 */
function staffRows(raw) {
  const all = JSON.parse(raw);
  const picked = all.filter((_, i) => Math.floor(i * Staff / all.length) !== Math.floor((i - 1) * Staff / all.length));
  const groups = Map.groupBy(picked, (p) => p.agency_name);
  let n = 0;
  return [...groups.values()].flatMap((list) => {
    const ids = list.map(() => `N${String(++n).padStart(4, "0")}`);
    return list.map((p, i) => ({ id: ids[i], department: p.agency_name, title: p.title_description, hire: p.agency_start_date.slice(0, 10), manager: i ? ids[Math.floor((i - 1) / 12)] : "" }));
  });
}
const cell = (v) => (/[",\n]/.test(v) ? `"${v.replaceAll('"', '""')}"` : v);
const staffCsv = (rows) => "\ufeff" + [["員工編號", "登入帳號", "姓名", "部門", "職稱", "直屬主管", "到職日"], ...rows.map((r) => [r.id, r.id, `員工 ${r.id}`, r.department, r.title, r.manager, r.hire])].map((r) => r.map(cell).join(",")).join("\r\n");

// ---- 簽核紀錄 ----
const attr = (xml, key) => xml.match(new RegExp(`key="${key}" value="([^"]*)"`))?.[1];
function readLog(gz) {
  const xml = gunzipSync(gz).toString();
  return xml.split(/<trace>/).slice(1).map((t) => {
    const [head, ...events] = t.split("<event>");
    return { no: attr(head, "concept:name"), amount: Number(attr(head, "Amount")), budget: attr(head, "BudgetNumber"), steps: events.map((e) => attr(e, "concept:name").replace("Declaration ", "")) };
  });
}

const Checks = { "行政初審": "ADMINISTRATION", "指定人員預審": "PRE_APPROVER" };
/** 把一件的事件拆成一輪一輪：送出、初審、預算、主管。流程圖表達不了的回 null。 */
export function rounds(steps) {
  const out = [];
  let i = 0;
  while (i < steps.length) {
    if (steps[i++] !== "SUBMITTED by EMPLOYEE") return null;
    const r = { check: "不用初審" };
    const decide = (who) => { const m = steps[i]?.match(/^(APPROVED|REJECTED) by (.+)$/); return m?.[2] === who ? (i++, m[1] === "APPROVED" ? "核准" : "退回") : undefined; };
    for (const [name, who] of Object.entries(Checks)) if (r.check === "不用初審" && (r.first = decide(who))) r.check = name;
    if (r.first !== "退回") {
      r.budget = decide("BUDGET OWNER");
      if (r.budget && !r.first) return null;
      if (r.budget !== "退回") {
        if (steps[i] === "FINAL_APPROVED by SUPERVISOR") {
          r.boss = "核准"; out.push(r);
          return steps.slice(i + 1).join() === "Request Payment,Payment Handled" ? out : null;
        }
        if (!(r.boss = decide("SUPERVISOR"))) return null;
        if (r.boss === "核准") return null;
      }
    }
    out.push(r);
    if (i === steps.length) return out; // 退回之後就沒有下文
    if (steps[i++] !== "REJECTED by EMPLOYEE") return null;
    if (i === steps.length) { r.dropped = true; return out; }
  }
  return out;
}

// ---- 表單與流程 ----
const when = (...leaves) => ({ operator: "AND", leaves: leaves.map(([field, value]) => ({ field, op: "=", value })), groups: [] });
const node = (id, stageName, type, positionX, positionY) => ({ id, stageName, type, positionX, positionY, rules: [] });
const edge = (sourceNodeId, targetNodeId, ...on) => ({ sourceNodeId, targetNodeId, condition: on.length ? when(...on) : null });
export const flow = {
  name: "差旅報銷（TU/e 2018）",
  nodes: [
    node("start", "送出報銷", 0, 420, 0), node("admin", "行政初審", 1, 120, 150), node("pre", "指定人員預審", 1, 420, 150),
    node("budget", "預算負責人", 1, 120, 320), node("boss", "主管核准", 1, 420, 480), node("fix", "申請人補正", 1, 780, 320),
    node("pay", "付款", 1, 420, 640), node("drop", "放棄報銷", 1, 780, 640), node("end", "結束", -1, 600, 790),
  ],
  edges: [
    ...["start", "fix"].flatMap((s) => {
      const [key, extra] = s === "fix" ? ["補正後初審方式", [["補正結果", "重新送出"]]] : ["初審方式", []];
      return [edge(s, "admin", [key, "行政初審"], ...extra), edge(s, "pre", [key, "指定人員預審"], ...extra), edge(s, "boss", [key, "不用初審"], ...extra)];
    }),
    ...["admin", "pre"].flatMap((s) => [edge(s, "budget", ["初審結果", "核准"], ["要預算負責人", "要"]), edge(s, "boss", ["初審結果", "核准"], ["要預算負責人", "不用"]), edge(s, "fix", ["初審結果", "退回"])]),
    edge("budget", "boss", ["預算結果", "核准"]), edge("budget", "fix", ["預算結果", "退回"]),
    edge("boss", "pay", ["主管結果", "核准"]), edge("boss", "fix", ["主管結果", "退回"]),
    edge("fix", "drop", ["補正結果", "放棄"]), edge("pay", "end"), edge("drop", "end"),
  ],
};
const choice = (key, options, stages, width = 6) => ({ id: key, type: "radio", key, label: key, width, required: true, options: options.map((o) => ({ value: o, label: o })), stages });
const components = [
  { id: "單號", type: "text", key: "單號", label: "單號", width: 6, required: true },
  { id: "金額", type: "number", key: "金額", label: "金額（歐元）", width: 6, required: true },
  { id: "預算編號", type: "text", key: "預算編號", label: "預算編號", width: 6 },
  choice("初審方式", ["行政初審", "指定人員預審", "不用初審"], undefined, 12),
  choice("初審結果", ["核准", "退回"], ["admin", "pre"]), choice("要預算負責人", ["要", "不用"], ["admin", "pre"]),
  choice("預算結果", ["核准", "退回"], ["budget"]), choice("主管結果", ["核准", "退回"], ["boss"]), choice("補正結果", ["重新送出", "放棄"], ["fix"]),
  { ...choice("補正後初審方式", ["行政初審", "指定人員預審", "不用初審"], ["fix"], 12), visibleWhen: when(["補正結果", "重新送出"]) },
];
const Roles = { admin: "intake", pre: "manager", budget: "finance", boss: "@manager", fix: "@applicant" };
const People = { admin: "intake", pre: "manager", budget: "finance" };

export async function createForm(call) {
  const own = await must(call("designer", "POST", "/api/flows/own", flow));
  const form = await must(call("designer", "POST", "/api/forms", { name: flow.name, description: "照荷蘭恩荷芬理工大學的真實簽核紀錄畫出來的流程" }));
  const linked = await must(call("designer", "POST", `/api/forms/${form.id}/flow`, { versionId: own.versionId, refresh: false, revision: form.revision }));
  const binding = linked.binding;
  for (const c of components.filter((c) => c.options)) binding.fieldMap[c.key] = c.key;
  for (const n of flow.nodes) if (n.type === 1) binding.stages[n.id] = { mode: Roles[n.id] ? "manual" : "auto", roleId: Roles[n.id] ?? null };
  await must(call("designer", "PUT", `/api/forms/${form.id}`, { name: flow.name, description: "照荷蘭恩荷芬理工大學的真實簽核紀錄畫出來的流程", category: "差旅", schema: { titleKey: "單號", components }, binding, revision: linked.revision }));
  await must(call("designer", "POST", `/api/forms/${form.id}/publish`));
  return form.id;
}

export async function importStaff(call, csv) {
  const edge = "----bpm";
  const raw = Buffer.from(`--${edge}\r\nContent-Disposition: form-data; name="file"; filename="staff.csv"\r\nContent-Type: text/csv\r\n\r\n${csv}\r\n--${edge}--\r\n`);
  return must(call("hr", "POST", "/api/import/employees?commit=true", { raw, type: `multipart/form-data; boundary=${edge}` }));
}

/** 重演一件。每一步都由應該處理的人來做，系統停的關卡和紀錄對不上就會失敗。 */
export async function replay(call, formId, item, plan, person) {
  const complete = async (id, stage, user, values) => { await must(call(user, "POST", `/api/cases/${id}/nodes/${stage}/complete`, { values })); done++; };
  let done = 0;
  const { id } = await must(call(person.id, "POST", "/api/cases", { formId, submit: true, values: { 單號: item.no, 金額: Math.round(item.amount * 100) / 100, 預算編號: item.budget ?? "", 初審方式: plan[0].check } }));
  for (const [i, r] of plan.entries()) {
    const need = r.budget ? "要" : "不用";
    if (r.first) { const s = r.check === "行政初審" ? "admin" : "pre"; await complete(id, s, People[s], { 初審結果: r.first, 要預算負責人: need }); }
    if (r.budget) await complete(id, "budget", People.budget, { 預算結果: r.budget });
    if (r.boss) await complete(id, "boss", person.manager, { 主管結果: r.boss });
    if (r.dropped) await complete(id, "fix", person.id, { 補正結果: "放棄" });
    else if (i < plan.length - 1) await complete(id, "fix", person.id, { 補正結果: "重新送出", 補正後初審方式: plan[i + 1].check });
  }
  return { id, done };
}

export async function load(call, count) {
  mkdirSync(`${home}/source`, { recursive: true });
  const [log, staffRaw] = await Promise.all([download("DomesticDeclarations.xes.gz", LOG.url, LOG.md5), download("nyc-staff.json", STAFF)]);
  const staff = staffRows(staffRaw);
  const imported = await importStaff(call, staffCsv(staff));
  if (imported.added !== staff.length) throw new Error(`員工只匯入了 ${imported.added}／${staff.length} 位：${JSON.stringify(imported).slice(0, 600)}`);
  console.log(`員工 ${imported.added} 位`);
  const formId = await createForm(call);

  const all = readLog(log).map((item) => ({ item, plan: rounds(item.steps) }));
  const fit = all.filter((x) => x.plan).slice(0, count);
  const people = staff.filter((s) => s.manager);
  const start = performance.now();
  const failed = [];
  let steps = 0, last = 0;
  await pool(fit, 32, async ({ item, plan }, i) => {
    try { const { done } = await replay(call, formId, item, plan, people[(i * 7919) % people.length]); steps += 1 + done; } catch (e) { failed.push(`${item.no}：${e.message}`); }
    if (performance.now() - last > 5000) { last = performance.now(); console.log(`  ${i + 1}／${fit.length} 件`); }
  });
  const seconds = (performance.now() - start) / 1000;
  console.log(`真實案件 ${all.length} 件，流程圖能表達的 ${all.filter((x) => x.plan).length} 件；這次重演 ${fit.length} 件、${steps} 個動作，${seconds.toFixed(0)} 秒，對不上的 ${failed.length} 件`);
  for (const f of failed.slice(0, 10)) console.log("  " + f);
  if (failed.length) process.exitCode = 1;
  return { formId, staff };
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  mkdirSync(home, { recursive: true });
  const server = startServer(`${home}/store`, base);
  server.on("exit", (code) => process.exit(code ?? 1));
  try {
    await waitReady(base);
    const call = client(base);
    const forms = await must(call("designer", "GET", "/api/forms"));
    if (!forms.some((f) => f.name === flow.name)) await load(call, limit);
    console.log(`\n  真實資料試用環境：${base}\n`);
    if (process.argv.includes("--once")) { server.removeAllListeners("exit"); server.kill(); }
  } catch (e) { console.error(e.message); server.removeAllListeners("exit"); server.kill(); process.exitCode = 1; }
}
