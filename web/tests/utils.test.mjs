import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { test } from "node:test";
import { createJiti } from "jiti";

const at = (p) => fileURLToPath(new URL(p, import.meta.url));
const jiti = createJiti(import.meta.url, { alias: { "~": at("../app") } });
const f = await jiti.import(at("../app/utils/form.ts"));
const { evaluateCondition, describeCondition } = await jiti.import(at("../app/utils/conditions.ts"));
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
  const all = f.COMPONENT_GROUPS.flatMap((g) => g.items).flatMap((i) => [i.type, i.type]).map((type) => {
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
