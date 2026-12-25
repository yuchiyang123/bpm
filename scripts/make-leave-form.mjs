// 產生請假的流程圖與表單：node scripts/make-leave-form.mjs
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

let n = 0;
const c = (type, key, extra = {}) => ({ id: `leave-${++n}`, type, key, label: key, width: 12, ...extra });
const opts = (...xs) => xs.map((x) => ({ value: x, label: x }));
const sign = (who) => [
  c("radio", `${who}簽核結果`, { required: true, options: opts("核准", "駁回"), stages: [`${who}簽核`], width: 6 }),
  c("textarea", `${who}意見`, { stages: [`${who}簽核`], width: 6, props: { rows: 2 }, rules: { maxLength: 500 } }),
];
save("leave-form.json", {
  name: "請假申請",
  description: "3 天以內由主管簽核，超過 3 天再送處長。",
  schema: {
    titleKey: "請假事由",
    components: [
      c("radio", "假別", { required: true, options: opts("特休", "事假", "病假", "其他") }),
      c("daterange", "請假期間", { required: true, width: 6 }),
      c("number", "請假天數", { required: true, width: 6, help: "半天填 0.5。超過 3 天要處長簽核。", rules: { min: 0.5, max: 365 }, props: { decimals: 1, unit: "天" } }),
      c("text", "請假事由", { required: true, rules: { maxLength: 60 } }),
      c("text", "職務代理人", { width: 6 }),
      c("file", "證明文件", { width: 6, props: { maxFiles: 3, maxSizeMb: 10, accept: ["pdf", "png", "jpg", "jpeg"] } }),
      c("section", "", { label: "簽核", slots: [[...sign("主管"), ...sign("處長")]] }),
      c("button", "", { label: "送出申請", width: 3, props: { action: "submit", variant: "solid" } }),
      c("button", "", { label: "存草稿", width: 3, props: { action: "draft", variant: "outline" } }),
    ],
  },
});
