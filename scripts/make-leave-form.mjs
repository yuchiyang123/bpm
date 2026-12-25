// 產生請假、銷假的流程圖與表單：node scripts/make-leave-form.mjs
//   開始 → 主管簽核 ─ 駁回 ─────────────→ 駁回通知 → 結束
//                   ├ 核准，3 天以內 ──→ 登記請假 → 結束
//                   └ 核准，超過 3 天 → 處長簽核 ─ 核准 → 登記請假
//                                                 └ 駁回 → 駁回通知
import { writeFileSync } from "node:fs";

const save = (name, value) => writeFileSync(new URL(`../api/Seed/${name}`, import.meta.url), JSON.stringify(value, null, 2) + "\n");
const all = (...leaves) => ({ operator: "AND", leaves: leaves.map(([field, op, value]) => ({ field, op, value })), groups: [] });
const node = (id, stageName, type, positionX, positionY, message) =>
  ({ id, stageName, type, positionX, positionY, rules: message ? [{ sort: 0, condition: null, action: { type: 1, targetUser: 0, message } }] : [] });
const edge = (sourceNodeId, targetNodeId, condition = null) => ({ sourceNodeId, targetNodeId, condition });

// 內建流程用負的編號，不會和主站的流程撞在一起
save("flow-leave.json", {
  versionId: -1, flowId: -1, flowName: "請假簽核", flowVersion: "1.0.0",
  nodes: [
    node("leave-start", "開始", 0, 300, 0),
    node("leave-manager", "主管簽核", 1, 300, 130),
    node("leave-director", "處長簽核", 1, 300, 290),
    node("leave-record", "登記請假", 1, 60, 450, "請假已核准並登記"),
    node("leave-reject", "駁回通知", 1, 540, 450, "請假申請已駁回"),
    node("leave-end", "結束", -1, 300, 600),
  ],
  edges: [
    edge("leave-start", "leave-manager"),
    edge("leave-manager", "leave-record", all(["主管簽核結果", "=", "核准"], ["請假天數", "<=", "3"])),
    edge("leave-manager", "leave-director", all(["主管簽核結果", "=", "核准"], ["請假天數", ">", "3"])),
    edge("leave-manager", "leave-reject", all(["主管簽核結果", "=", "駁回"])),
    edge("leave-director", "leave-record", all(["處長簽核結果", "=", "核准"])),
    edge("leave-director", "leave-reject", all(["處長簽核結果", "=", "駁回"])),
    edge("leave-record", "leave-end"),
    edge("leave-reject", "leave-end"),
  ],
});

save("flow-cancel.json", {
  versionId: -2, flowId: -2, flowName: "銷假簽核", flowVersion: "1.0.0",
  nodes: [
    node("cancel-start", "開始", 0, 300, 0),
    node("cancel-manager", "主管簽核", 1, 300, 130),
    node("cancel-record", "登記銷假", 1, 60, 290, "銷假已核准，額度已退回"),
    node("cancel-reject", "駁回通知", 1, 540, 290, "銷假申請已駁回，原本的假不變"),
    node("cancel-end", "結束", -1, 300, 430),
  ],
  edges: [
    edge("cancel-start", "cancel-manager"),
    edge("cancel-manager", "cancel-record", all(["主管簽核結果", "=", "核准"])),
    edge("cancel-manager", "cancel-reject", all(["主管簽核結果", "=", "駁回"])),
    edge("cancel-record", "cancel-end"),
    edge("cancel-reject", "cancel-end"),
  ],
});

let n = 0;
const c = (type, key, extra = {}) => ({ id: `leave-${++n}`, type, key, label: key, width: 12, ...extra });
const opts = (...xs) => xs.map((x) => ({ value: x, label: x }));
const sign = (who) => [
  c("radio", `${who}簽核結果`, { required: true, options: opts("核准", "駁回"), stages: [`${who}簽核`], width: 6 }),
  c("textarea", `${who}意見`, { stages: [`${who}簽核`], width: 6, props: { rows: 2 }, rules: { maxLength: 500 } }),
];
const buttons = () => [
  c("button", "", { label: "送出申請", width: 3, props: { action: "submit", variant: "solid" } }),
  c("button", "", { label: "存草稿", width: 3, props: { action: "draft", variant: "outline" } }),
];
save("leave-form.json", {
  name: "請假申請",
  description: "選好期間就會算出天數，自動扣掉假日。3 天以內由直屬主管簽核，超過 3 天再送上一層主管。",
  approvers: { 主管簽核: "@manager", 處長簽核: "@manager2" },
  leave: { action: "request", typeKey: "假別", periodKey: "請假期間", proofKey: "證明文件", approvedNodeId: "登記請假" },
  schema: {
    titleKey: "請假事由",
    components: [
      c("text", "部門", { width: 6, props: { calc: { kind: "lookup", field: "department" } } }),
      c("text", "直屬主管", { width: 6, props: { calc: { kind: "lookup", field: "manager" } } }),
      c("leavetype", "假別", { required: true }),
      c("period", "請假期間", { required: true }),
      c("number", "請假天數", { required: true, width: 6, props: { decimals: 2, unit: "天", calc: { kind: "duration", from: "請假期間", measure: "workdays", typeKey: "假別" } } }),
      c("number", "請假時數", { width: 6, props: { decimals: 1, unit: "小時", calc: { kind: "duration", from: "請假期間", measure: "workhours", typeKey: "假別" } } }),
      c("text", "請假事由", { required: true, rules: { maxLength: 60 } }),
      c("employee", "職務代理人", { width: 6, help: "請假期間幫忙處理工作的人。", props: { busyDuring: "請假期間" } }),
      c("file", "證明文件", { width: 6, props: { maxFiles: 3, maxSizeMb: 10, accept: ["pdf", "png", "jpg", "jpeg"] } }),
      c("section", "", { label: "簽核", slots: [[...sign("主管"), ...sign("處長")]] }),
      ...buttons(),
    ],
  },
});
save("cancel-form.json", {
  name: "銷假申請",
  description: "取消已經核准的假。主管核准後，額度會退回來。",
  approvers: { 主管簽核: "@manager" },
  leave: { action: "cancel", recordKey: "要取消的假", approvedNodeId: "登記銷假" },
  schema: {
    titleKey: "銷假原因",
    components: [
      c("leaverecord", "要取消的假", { required: true }),
      c("text", "銷假原因", { required: true, rules: { maxLength: 60 } }),
      c("section", "", { label: "簽核", slots: [sign("主管")] }),
      ...buttons(),
    ],
  },
});
