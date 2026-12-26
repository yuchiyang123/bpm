import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { test } from "node:test";
import { createJiti } from "jiti";

const at = (p) => fileURLToPath(new URL(p, import.meta.url));
const jiti = createJiti(import.meta.url, { alias: { "~": at("../app") } });
const f = await jiti.import(at("../app/utils/form.ts"));
const { evaluateCondition, describeCondition } = await jiti.import(at("../app/utils/conditions.ts"));
const g = await jiti.import(at("../app/utils/flow.ts"));
const org = await jiti.import(at("../app/utils/org.ts"));
const leaveFlow = () => { const x = JSON.parse(readFileSync(at("../../api/Seed/flow-leave.json"), "utf8")); return { name: "請假", nodes: x.nodes, edges: x.edges }; };
const demo = JSON.parse(readFileSync(at("../../api/Seed/demo-form.json"), "utf8")).schema;

const leaf = (field, op, value) => ({ field, op, value });
const get = (values) => (k) => values[k] ?? "";

test("條件：數字比大小、且／或、巢狀、空白", () => {
  assert.equal(evaluateCondition({ operator: "AND", leaves: [leaf("金額", ">", "9999")] }, get({ 金額: "10000" })), true);
  assert.equal(evaluateCondition({ operator: "AND", leaves: [leaf("金額", ">=", "1"), leaf("類型", "=", "採購")] }, get({ 金額: "5", 類型: "差旅" })), false);
  const nested = { operator: "OR", leaves: [leaf("a", "=", "1")], groups: [{ operator: "AND", leaves: [leaf("b", "=", "2"), leaf("c", "!=", "3")] }] };
  assert.equal(evaluateCondition(nested, get({ b: "2", c: "9" })), true);
  assert.equal(evaluateCondition(nested, get({ b: "2", c: "3" })), false);
  assert.equal(evaluateCondition(null, get({})), true);
  assert.equal(describeCondition(nested), "a = 1 或 （b = 2 且 c ≠ 3）");
});

test("示範表單：選差旅時採購區塊藏起來，必填不會擋", () => {
  const values = { ...f.initialValues(demo), 申請類型: "差旅" };
  const hidden = f.hiddenIds(demo, values);
  const vendor = f.inputsOf(demo).find((c) => c.label === "供應商名稱");
  assert.ok(hidden.has(vendor.id));
  assert.ok(!f.hiddenIds(demo, { ...values, 申請類型: "採購" }).has(vendor.id));
});

test("每一種元件都能建立，代號不重複", () => {
  const taken = new Set();
  const all = f.componentGroups().flatMap((g) => g.items).flatMap((i) => [i.type, i.type]).map((type) => {
    const c = f.createComponent(type, taken);
    if (c.key) { assert.match(c.key, f.KEY_PATTERN); assert.ok(!taken.has(c.key)); taken.add(c.key); }
    return c;
  });
  assert.equal(new Set(all.map((c) => c.id)).size, all.length);
});

test("複製區塊時，裡面的 id 和代號都換新", () => {
  const box = f.createComponent("section", new Set());
  box.slots = [[f.createComponent("text", new Set())]];
  const copy = f.cloneComponent(box, new Set([box.slots[0][0].key]));
  assert.notEqual(copy.id, box.id);
  assert.notEqual(copy.slots[0][0].id, box.slots[0][0].id);
  assert.notEqual(copy.slots[0][0].key, box.slots[0][0].key);
});

test("填寫檢查：必填、範圍、整數、統編、日期順序、明細必填", () => {
  const c = (type, more = {}) => ({ id: "x", key: "x", type, label: "x", width: 12, ...more });
  assert.equal(f.validateValue(c("text", { required: true }), ""), "必填");
  assert.equal(f.validateValue(c("text"), ""), null);
  assert.equal(f.validateValue(c("number", { rules: { min: 1 } }), 0), "不能小於 1");
  assert.equal(f.validateValue(c("currency", { props: { decimals: 0 } }), 1.5), "請填整數");
  assert.equal(f.validateValue(c("text", { rules: { format: "taxId" } }), "1234"), "統一編號是 8 位數字");
  assert.equal(f.validateValue(c("daterange"), { start: "2026-02-02", end: "2026-02-01" }), "結束日期不能早於開始日期");
  assert.equal(f.validateValue(c("table", { columns: [{ key: "a", label: "品名", type: "text", required: true }] }), [{}]), "第 1 列「品名」必填");
});

test("匯出再匯入，內容不變；壞檔會被拒絕", () => {
  const back = f.parseSchema(JSON.stringify({ schema: demo }));
  assert.deepEqual(f.inputsOf(back).map((c) => [c.key, c.type, c.width]), f.inputsOf(demo).map((c) => [c.key, c.type, c.width]));
  assert.throws(() => f.parseSchema("{"));
  assert.throws(() => f.parseSchema('{"hello":1}'));
});

test("沒開通的功能，元件庫看不到它的元件", () => {
  const types = (features) => f.componentGroups(features).flatMap((g) => g.items.map((i) => i.type));
  assert.ok(types(["calc", "calendar", "leave"]).includes("leavetype"));
  assert.ok(!types(["calc"]).includes("period"));
  assert.ok(types([]).includes("text"));
});

test("改欄位代號，條件、算式、請假設定都跟著改，名稱相近的不動", () => {
  const c = (type, key, props = {}, more = {}) => ({ id: key, type, key, label: key, width: 12, props, ...more });
  const schema = { titleKey: "天數", components: [
    c("number", "天數", { calc: { kind: "duration", from: "期間", typeKey: "假別" } }),
    c("number", "總額", { calc: { kind: "formula", expr: "天數 * 單價 + 天數上限 + SUM(明細.天數)" } }),
    c("text", "級別", { calc: { kind: "when", cases: [{ when: { operator: "AND", leaves: [{ field: "天數", op: ">", value: "3" }] }, value: "長" }] } }),
    c("employee", "代理人", { busyDuring: "期間" }),
  ] };
  const binding = { fieldMap: { 天數: "天數" }, stages: {}, leave: { action: "request", periodKey: "期間", typeKey: "假別" } };
  f.renameRefs({ schema, binding }, "天數", "請假天數");
  f.renameRefs({ schema, binding }, "期間", "請假期間");
  f.renameRefs({ schema, binding }, "明細.天數", "明細.日數");
  assert.equal(schema.titleKey, "請假天數");
  assert.equal(schema.components[1].props.calc.expr, "請假天數 * 單價 + 天數上限 + SUM(明細.日數)");
  assert.equal(schema.components[2].props.calc.cases[0].when.leaves[0].field, "請假天數");
  assert.equal(schema.components[0].props.calc.from, "請假期間");
  assert.equal(schema.components[3].props.busyDuring, "請假期間");
  assert.deepEqual(binding, { fieldMap: { 天數: "請假天數" }, stages: {}, leave: { action: "request", periodKey: "請假期間", typeKey: "假別" } });
});

test("起訖時間：同一天結束要晚於開始，顯示時不重複日期", () => {
  const c = { id: "x", key: "x", type: "period", label: "x", width: 12, required: true };
  assert.equal(f.validateValue(c, f.defaultValue(c)), "必填");
  assert.equal(f.validateValue(c, { start: "2027-01-04", startTime: "14:00", end: "2027-01-04", endTime: "13:00" }), "結束時間要晚於開始時間");
  assert.equal(f.validateValue(c, { start: "2027-01-04", startTime: "22:00", end: "2027-01-05", endTime: "07:00" }), null);
  assert.equal(f.displayText(c, { start: "2027-01-04", startTime: "09:00", end: "2027-01-04", endTime: "12:00" }), "2027-01-04 09:00 ～ 12:00");
  assert.equal(f.displayText(c, { start: "2027-01-04", end: "2027-01-05" }), "2027-01-04 ～ 2027-01-05");
});

test("流程：在兩關中間加簽核，核准照舊往下、駁回走原本的駁回通知", () => {
  const d = leaveFlow();
  const i = d.edges.findIndex((e) => e.sourceNodeId === "leave-director" && e.targetNodeId === "leave-record");
  const y = d.nodes.find((n) => n.id === "leave-record").positionY;
  const n = g.addStage(d, i, "人資確認", true);
  assert.equal(d.edges[i].targetNodeId, n.id);
  assert.equal(describeCondition(d.edges[i].condition), "處長簽核結果 = 核准"); // 原本的條件留著
  assert.deepEqual(d.edges.filter((e) => e.sourceNodeId === n.id).map((e) => [e.targetNodeId, describeCondition(e.condition)]), [["leave-record", "人資確認結果 = 核准"], ["leave-reject", "人資確認結果 = 駁回"]]);
  assert.equal(n.positionY, y);
  assert.ok(d.nodes.find((x) => x.id === "leave-record").positionY > y);
  assert.ok(d.nodes.find((x) => x.id === "leave-director").positionY < y);
  assert.ok(d.edges.some((e) => e.sourceNodeId === "leave-manager" && e.targetNodeId === "leave-record")); // 短假照舊直接登記

  const all = leaveFlow();
  const every = g.addStage(all, i, "人資確認", true, true);
  assert.deepEqual(all.edges.filter((e) => e.targetNodeId === "leave-record").map((e) => e.sourceNodeId), [every.id]);
});

test("流程：刪掉一關會接到它核准後的那一關，不會斷", () => {
  const d = leaveFlow();
  g.removeStage(d, "leave-director");
  assert.equal(d.nodes.length, 5);
  assert.deepEqual(d.edges.filter((e) => e.sourceNodeId === "leave-manager").map((e) => e.targetNodeId), ["leave-record", "leave-record", "leave-reject"]);
  assert.ok(d.edges.every((e) => d.nodes.some((n) => n.id === e.sourceNodeId) && d.nodes.some((n) => n.id === e.targetNodeId)));
});

test("流程：自動排列由上往下、不重疊，有迴圈也排得完", () => {
  const d = leaveFlow();
  d.edges.push({ sourceNodeId: "leave-director", targetNodeId: "leave-manager", condition: null });
  g.arrange(d);
  const y = Object.fromEntries(d.nodes.map((n) => [n.id, n.positionY]));
  assert.ok(y["leave-start"] < y["leave-manager"] && y["leave-manager"] < y["leave-director"] && y["leave-director"] < y["leave-record"] && y["leave-record"] < y["leave-end"]);
  assert.equal(new Set(d.nodes.map((n) => `${n.positionX},${n.positionY}`)).size, d.nodes.length);
  const fresh = g.newFlow();
  assert.equal(new Set(fresh.nodes.map((n) => n.id)).size, 5);
});

test("案件的流程圖：只留走過的關卡和連線，由上往下排，不動到原本的流程", () => {
  const flow = leaveFlow(), before = JSON.stringify(flow);
  const at = (from, to) => flow.edges.findIndex((e) => e.sourceNodeId === from && e.targetNodeId === to);
  const taken = [at("leave-start", "leave-manager"), at("leave-manager", "leave-record"), at("leave-record", "leave-end")];
  const states = { "leave-start": "done", "leave-manager": "done", "leave-record": "done", "leave-end": "done" };
  const w = g.walkedOnly(flow, states, taken);
  assert.deepEqual(w.nodes.toSorted((a, b) => a.positionY - b.positionY).map((n) => n.id), Object.keys(states));
  assert.equal(new Set(w.nodes.map((n) => n.positionY)).size, 4);
  assert.deepEqual(w.edges.map((e) => e.targetNodeId), ["leave-manager", "leave-record", "leave-end"]);
  assert.equal(JSON.stringify(flow), before);
  // 退回之後，後面的關卡不在紀錄裡了，指向它的連線也要拿掉
  assert.equal(g.walkedOnly(flow, { "leave-start": "done", "leave-manager": "waiting" }, taken).edges.length, 1);
});

test("流程圖排版：線不穿過關卡、都是直角，有迴圈和多餘的連線也排得完", async () => {
  const { layoutFlow, linePath } = await jiti.import(at("../app/utils/flowLayout.ts"));
  const loop = (pairs) => ({ nodes: [...new Set(pairs.flat())].map((id, i) => ({ id, stageName: id, type: id === "開" ? 0 : id === "結" ? -1 : 1, positionX: 0, positionY: i })), edges: pairs.map(([sourceNodeId, targetNodeId]) => ({ sourceNodeId, targetNodeId })) });
  const issue = loop([["開", "排隊"], ["開", "處理"], ["排隊", "處理"], ["處理", "排隊"], ["處理", "專人"], ["專人", "處理"], ["專人", "等待"], ["專人", "結"], ["處理", "等待"], ["等待", "處理"], ["處理", "結"], ["等待", "結"]]);
  for (const flow of [leaveFlow(), issue]) {
    const r = await layoutFlow(flow);
    assert.equal(r.lines.length, flow.edges.length);
    const boxes = Object.values(r.nodes);
    for (const line of r.lines) {
      assert.ok(line.length >= 2);
      for (let i = 1; i < line.length; i++) {
        const [a, b] = [line[i - 1], line[i]];
        assert.ok(Math.abs(a.x - b.x) < 0.01 || Math.abs(a.y - b.y) < 0.01);
        assert.ok(!boxes.some((n) => Math.min(a.x, b.x) < n.x + 167 && Math.max(a.x, b.x) > n.x + 1 && Math.min(a.y, b.y) < n.y + n.height - 1 && Math.max(a.y, b.y) > n.y + 1));
      }
    }
    const y = Object.fromEntries(Object.entries(r.nodes).map(([id, n]) => [id, n.y]));
    const [first, last] = [0, -1].map((t) => flow.nodes.find((n) => n.type === t).id);
    assert.equal(Math.min(...Object.values(y)), y[first]);
    assert.equal(Math.max(...Object.values(y)), y[last]);
    // 開始和結束都在整張圖的正中間
    for (const id of [first, last]) assert.ok(Math.abs(r.nodes[id].x + 84 - r.width / 2) < 0.01);
  }
  // 接到不存在的關卡的線不畫，其他的順序不變
  const broken = await layoutFlow({ ...issue, edges: [{ sourceNodeId: "開", targetNodeId: "沒有" }, ...issue.edges] });
  assert.equal(broken.lines[0].length, 0);
  assert.ok(broken.lines[1].length >= 2);
  assert.equal(linePath([{ x: 0, y: 0 }, { x: 0, y: 20 }, { x: 30, y: 20 }]), "M0,0L0,12Q0,20 8,20L30,20");
});

test("組織圖：接成樹，搜尋時留下符合的人和上層部門", () => {
  const p = (id, name) => ({ id, name, title: "" });
  const units = [{ name: "總經理室", people: [p("A1", "陸承恩")] }, { name: "營運處", parent: "總經理室", people: [p("A2", "邱振宇")] }, { name: "業務部", parent: "營運處", people: [p("A3", "許文柏"), p("A4", "周以安")] }, { name: "", parent: null, people: [p("A5", "新人")] }];
  const show = (list) => list.map((u) => `${u.name}(${u.people.map((x) => x.id)})[${show(u.units)}]`).join("");
  assert.equal(show(org.orgTree(units)), "總經理室(A1)[營運處(A2)[業務部(A3,A4)[]]](A5)[]");
  assert.equal(show(org.orgTree(units, "周以")), "總經理室()[營運處()[業務部(A4)[]]]");
  assert.equal(show(org.orgTree(units, "業務")), "總經理室()[營運處()[業務部(A3,A4)[]]]");
  assert.equal(show(org.orgTree(units, "a5")), "(A5)[]");
  assert.deepEqual(org.unitNames(org.orgTree(units)[0]), ["總經理室", "營運處", "業務部"]);
});
