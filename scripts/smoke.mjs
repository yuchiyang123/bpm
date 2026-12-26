// 對一個已經開好、剛建立的環境做一次實際操作，CI 用來確認 Docker 映像真的能用。
// node scripts/smoke.mjs          送件、簽核、上傳、50 人同時使用
// node scripts/smoke.mjs kept     上一步的資料還在（容器重建之後跑）
// node scripts/smoke.mjs locked   Auth__Mode=None 時全部擋下
import { client, must, pool, waitReady } from "./client.mjs";

const base = process.env.BASE ?? "http://127.0.0.1:3240";
const mode = process.argv[2];
const call = client(base, 50);
const check = (ok, text) => { console.log(`  ${ok ? "通過" : "失敗"}　${text}`); if (!ok) process.exitCode = 1; };
await waitReady(base);

if (mode === "locked") {
  const seen = await Promise.all(["/api/forms", "/api/cases", "/api/company", "/api/todos"].map((p) => call("designer", "GET", p)));
  check(seen.every((r) => r.status === 401), `沒登入都回 401：${seen.map((r) => r.status).join("、")}`);
  check((await call("designer", "GET", "/api/dev/users")).status === 404, "角色切換沒有開");
} else if (mode === "kept") {
  const list = await must(call("applicant", "GET", "/api/cases"));
  const done = await must(call("applicant", "GET", `/api/cases/${(await must(call("applicant", "GET", "/api/cases?status=completed"))).items[0].id}`));
  check((await fetch(`${base}/api/files/${done.data.證明文件[0].id}`, { headers: { "X-Dev-User": "applicant" } })).ok, "附件還在");
  check(list.counts.completed === 1 && list.counts.draft === 50, `重建容器後資料還在：${JSON.stringify(list.counts)}`);
} else {
  const page = await fetch(base);
  check(page.ok && (await page.text()).includes("/_nuxt/"), "網頁打得開");
  const words = await must(call("designer", "GET", "/api/roles"));
  const english = await (await fetch(`${base}/api/roles`, { headers: { "X-Dev-User": "designer", "X-Lang": "en" } })).json();
  check(words[0].name !== english[0].name, `翻譯檔有放進去：${words[0].name}／${english[0].name}`);

  // 附件：放在 volume 裡，下載時當成附件而不是直接打開
  const form = new FormData();
  form.append("file", new Blob(["%PDF-1.4 smoke"], { type: "application/pdf" }), "證明.pdf");
  const up = await fetch(`${base}/api/files`, { method: "POST", headers: { "X-Dev-User": "applicant" }, body: form });
  const file = await up.json();
  const down = await fetch(`${base}/api/files/${file.id}`, { headers: { "X-Dev-User": "applicant" } });
  check(up.ok && down.headers.get("content-disposition")?.startsWith("attachment"), "附件上傳和下載");

  // 請一天事假：遇到假日會被擋，往後找第一個工作天
  const leave = (await must(call("applicant", "GET", "/api/apply"))).find((f) => f.name === "請假申請");
  const ask = (day, submit) => call("applicant", "POST", "/api/cases", { formId: leave.id, submit, values: { 假別: { id: "personal" }, 請假期間: { start: day, end: day }, 請假事由: "冒煙測試", 證明文件: submit ? [{ id: file.id }] : [] } });
  let sent;
  for (let i = 7; i < 21 && sent?.status !== 200; i++) sent = await ask(new Date(Date.now() + i * 86_400_000).toISOString().slice(0, 10), true);
  check(sent.status === 200, `送出請假：${sent.status} ${JSON.stringify(sent.data)}`);

  const todo = (await must(call("manager", "GET", "/api/todos"))).find((t) => t.caseId === sent.data.id);
  const sign = () => call("manager", "POST", `/api/cases/${todo.caseId}/nodes/${encodeURIComponent(todo.nodeId)}/complete`, { values: { 主管簽核結果: "核准" } });
  const signed = await Promise.all(Array.from({ length: 50 }, sign));
  check(signed.filter((r) => r.status < 300).length === 1 && signed.every((r) => r.status < 500), "50 人同時簽同一關，剛好 1 次成功");
  check((await must(call("applicant", "GET", `/api/cases/${sent.data.id}`))).status === "completed", "簽完就結案");

  const drafts = [];
  await pool(Array.from({ length: 50 }), 50, async () => drafts.push((await ask("2027-03-08", false)).status));
  check(drafts.every((s) => s === 200), "50 人同時存草稿都成功");
}
process.exit(); // 不等保持著的連線
