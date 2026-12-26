// npm run load               模擬很多人同時使用，再測搶同一筆資料。約 1 分鐘
// npm run load -- 100 500    只測指定的同時人數
// 用 npm run real 做好的真實資料，複製一份來測，不會動到任何正在用的資料。
import { existsSync } from "node:fs";
import { cp, mkdir, rm } from "node:fs/promises";
import { cpus } from "node:os";
import { DatabaseSync } from "node:sqlite";
import { client, must, pool, random, startServer, waitReady } from "./client.mjs";
import { home } from "./real-data.mjs";
import { travel as travelName } from "./real-flows.mjs";

const levels = process.argv.slice(2).map(Number).filter((n) => n > 0);
if (!levels.length) levels.push(10, 50, 200, 500, 1000);
const seconds = Number(process.env.SECONDS_EACH ?? 7);
const base = `http://127.0.0.1:${process.env.PORT ?? "3242"}`;
const store = process.env.LOAD_STORE ?? `${home}/load`;
if (!existsSync(`${home}/store/bpm.db`)) { console.error("先跑一次 npm run real，把真實資料準備好。"); process.exit(1); }
await rm(store, { recursive: true, force: true });
await mkdir(store, { recursive: true });
for (const f of ["bpm.db", "bpm.db-wal"]) if (existsSync(`${home}/store/${f}`)) await cp(`${home}/store/${f}`, `${store}/${f}`);

const server = startServer(store, base);
let bad = 0;
const check = (ok, text) => { if (!ok) bad++; console.log(`  ${ok ? "通過" : "失敗"}　${text}`); };
try {
  await waitReady(base);
  const call = client(base, Math.max(...levels, 64));
  const staff = (await must(call("hr", "GET", "/api/company/employees"))).items.filter((e) => /^N\d/.test(e.id) && e.managerId).map((e) => ({ ...e, no: e.id, id: e.userId }));
  const forms = await must(call("designer", "GET", "/api/forms"));
  const travel = forms.find((f) => f.name === travelName).id;
  const leave = forms.find((f) => f.name === "請假申請").id;
  const report = (n) => ({ formId: travel, submit: true, values: { 單號: `壓測 ${n}`, 金額: 100, 預算編號: "", 初審方式: "行政初審" } });
  const approve = { values: { 行政初審結果: "核准" } };

  // ---- 1. 混合使用：看待辦、翻案件、開案件、送件、簽核 ----
  const rnd = random(20261226);
  const pick = (list) => list[Math.floor(rnd() * list.length)];
  const lookers = ["designer", "intake", "finance", "manager", ...staff.slice(0, 60).map((s) => s.id)];
  const todo = [];
  let serial = 0;
  const actions = [
    [30, "待辦", (u) => call(u, "GET", "/api/todos")],
    [25, "案件清單", (u) => call(u, "GET", `/api/cases?page=${1 + Math.floor(rnd() * 5)}`)],
    [5, "搜尋案件", (u) => call(u, "GET", `/api/cases?q=${80000 + Math.floor(rnd() * 9999)}`)],
    [20, "開案件", async (u) => { const list = await call(u, "GET", "/api/cases"); return list.data?.items?.length ? call(u, "GET", `/api/cases/${pick(list.data.items).id}`) : list; }],
    [10, "送出申請", async () => { const r = await call(pick(staff).id, "POST", "/api/cases", report(++serial)); if (r.status === 200) todo.push(r.data.id); return r; }],
    [10, "簽核", () => (todo.length ? call("intake", "POST", `/api/cases/${todo.shift()}/nodes/admin/complete`, approve) : call("intake", "GET", "/api/todos"))],
  ];
  const deck = actions.flatMap(([weight, name, run]) => Array(weight).fill({ name, run }));
  await pool(lookers, 8, (u) => call(u, "GET", "/api/cases")); // 熱機
  const p = (list, q) => list[Math.min(list.length - 1, Math.floor(list.length * q))]?.toFixed(0) ?? "-";
  console.log(`\n混合使用：每個人不停地按，按完馬上按下一個（真人會停下來看，同樣人數的負擔小得多）。${cpus().length} 個邏輯處理器，壓測程式也在同一台\n`);
  for (const users of levels) {
    const times = new Map(), failed = new Map();
    const start = performance.now(), end = start + seconds * 1000;
    await Promise.all(Array.from({ length: users }, async (_, i) => {
      await new Promise((r) => setTimeout(r, i * 1000 / users)); // 一秒內陸續進來。Windows 同一瞬間最多排 200 條新連線
      while (performance.now() < end) {
        const a = pick(deck), t = performance.now();
        const r = await a.run(pick(lookers));
        if (r.status < 200 || r.status > 299) { const k = `${a.name} ${r.status} ${JSON.stringify(r.data)?.slice(0, 100)}`; failed.set(k, (failed.get(k) ?? 0) + 1); }
        if (!times.has(a.name)) times.set(a.name, []);
        times.get(a.name).push(performance.now() - t);
      }
    }));
    const took = (performance.now() - start) / 1000, all = [...times.values()].flat().sort((a, b) => a - b);
    const lost = [...failed.values()].reduce((a, b) => a + b, 0);
    console.log(`${users} 人同時：每秒 ${(all.length / took).toFixed(0)} 個動作，中位數 ${p(all, 0.5)} ms，95% ${p(all, 0.95)} ms，99% ${p(all, 0.99)} ms，最慢 ${p(all, 1)} ms，失敗 ${lost}`);
    console.log("    " + [...times].map(([k, v]) => { v.sort((a, b) => a - b); return `${k} ${p(v, 0.5)}／${p(v, 0.95)}`; }).join("　") + "　（中位數／95% ms）");
    for (const [k, v] of failed) console.log(`    失敗 ${v} 次：${k}`);
    if (lost) bad++;
  }

  // ---- 2. 搶同一筆 ----
  console.log("\n搶同一筆資料");
  const together = (n, work) => Promise.all(Array.from({ length: n }, (_, i) => work(i)));
  const count = (rs, s) => rs.filter((r) => (s === 200 ? r.status === 200 || r.status === 204 : r.status === s)).length;

  let ok = true, seen = "";
  for (let k = 0; k < 10; k++) {
    const { id } = await must(call(staff[k].id, "POST", "/api/cases", report(`同關 ${k}`)));
    const rs = await together(50, () => call("intake", "POST", `/api/cases/${id}/nodes/admin/complete`, approve));
    const events = (await must(call("designer", "GET", `/api/cases/${id}`))).events.filter((e) => e.type === "completed").length;
    ok &&= count(rs, 200) === 1 && count(rs, 409) === 49 && events === 1;
    seen ||= `${count(rs, 200)} 成功、${count(rs, 409)} 收到「已經處理完」、紀錄 ${events} 筆`;
  }
  check(ok, `50 人同時簽同一關，做 10 次：每次都剛好 1 人成功（${seen}）`);

  const boss = staff[5];
  const { id: race } = await must(call(boss.id, "POST", "/api/cases", report("撤回")));
  const [signed, undone] = [await Promise.all([call("intake", "POST", `/api/cases/${race}/nodes/admin/complete`, approve), call(boss.id, "POST", `/api/cases/${race}/withdraw`)]), await call(boss.id, "GET", `/api/cases/${race}`)];
  check(signed.every((r) => [204, 200, 409, 403].includes(r.status)) && ["withdrawn", "running"].includes(undone.data.status), `一人簽核、申請人同時撤回：${signed.map((r) => r.status).join("、")}，最後狀態 ${undone.data.status}`);

  const draft = (await must(call(boss.id, "POST", "/api/cases", { ...report("草稿"), submit: false }))).id;
  const sends = await together(30, () => call(boss.id, "PUT", `/api/cases/${draft}/draft`, { values: report("草稿").values, submit: true }));
  check(count(sends, 200) === 1 && count(sends, 409) === 29, `同一份草稿同時按 30 次送出：${count(sends, 200)} 次成功、${count(sends, 409)} 次被擋`);

  // 特休額度：同一人同時送 60 張一天的假，核可的總天數不能超過額度
  const who = staff.find((s) => s.hireDate < "2020") ?? staff[0];
  const left = async () => (await must(call("hr", "GET", `/api/company/balances?q=${who.no}`))).find((b) => b.employeeId === who.no && /特休/.test(b.typeName))?.leftDays;
  const before = await left();
  const days = []; for (let d = Date.now() + 86_400_000; days.length < 60; d += 86_400_000) { const x = new Date(d); if (x.getUTCDay() % 6) days.push(x.toISOString().slice(0, 10)); }
  const asks = await together(60, (i) => call(who.id, "POST", "/api/cases", { formId: leave, submit: true, values: { 假別: { id: "annual" }, 請假期間: { start: days[i], end: days[i] }, 請假事由: "壓測" } }));
  const after = await left();
  check(count(asks, 200) > 0 && after >= 0 && count(asks, 0) + asks.filter((r) => r.status >= 500).length === 0, `同一人同時送 60 張一天特休：額度 ${before} 天，成功 ${count(asks, 200)} 張、擋下 ${count(asks, 422) + count(asks, 400)} 張，剩 ${after} 天`);

  const names = await together(20, (i) => call("designer", "POST", "/api/forms", { name: `同時建立 ${i}` }));
  check(count(names, 200) === 20 && new Set(names.map((r) => r.data.id)).size === 20, "20 人同時建立表單：編號都不重複");
  const one = names[0].data;
  const saves = await together(20, (i) => call("designer", "PUT", `/api/forms/${one.id}`, { name: `版本 ${i}`, schema: { components: [] }, binding: { fieldMap: {}, stages: {} }, revision: one.revision }));
  check(count(saves, 200) === 1 && count(saves, 409) === 19, `20 人同時存同一張表單：${count(saves, 200)} 人成功、${count(saves, 409)} 人收到「別人改過了」`);
} catch (e) { bad++; console.error(e); } finally {
  server.removeAllListeners("exit");
  await new Promise((done) => { server.on("exit", done); server.kill(); });
}

// ---- 3. 資料有沒有壞 ----
const db = new DatabaseSync(`${store}/bpm.db`);
const one = (sql) => Object.values(db.prepare(sql).get())[0];
console.log("\n測完檢查資料庫");
check(one("PRAGMA integrity_check") === "ok" && db.prepare("PRAGMA foreign_key_check").all().length === 0, "檔案完整、沒有斷掉的關聯");
check(one("SELECT count(*) FROM Cases c WHERE Status='Running' AND NOT EXISTS(SELECT 1 FROM CaseNodes n WHERE n.CaseId=c.Id AND n.State='Waiting')") === 0, "進行中的案件都有人可以處理");
check(one("SELECT count(*) FROM Cases c WHERE Status<>'Draft' AND (SELECT count(*) FROM CaseEvents e WHERE e.CaseId=c.Id AND e.Type='Submitted')<>1") === 0, "每件都剛好送出一次");
db.close();
console.log(bad ? `\n有 ${bad} 項沒過\n` : "\n全部通過\n");
process.exitCode = bad ? 1 : 0;
