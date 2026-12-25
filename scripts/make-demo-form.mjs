// 產生 api/Seed/demo-form.json：node scripts/make-demo-form.mjs
import { writeFileSync } from "node:fs";

let n = 0;
const c = (type, key, label, extra = {}) => ({ id: `demo-${++n}`, type, key, label, width: 12, ...extra });
const opts = (...xs) => xs.map((x) => ({ value: x, label: x }));
const when = (field, value, op = "=") => ({ operator: "AND", leaves: [{ field, op, value }], groups: [] });
const section = (label, items, extra = {}) => c("section", "", label, { slots: [items], ...extra });
const result = (key, label, stages, values) =>
  c("radio", key, label, { required: true, options: opts(...values), stages: [stages].flat(), width: 6 });
const note = (key, label, stages) =>
  c("textarea", key, label, { stages: [stages].flat(), width: 6, rules: { maxLength: 500 }, props: { rows: 2 } });

const schema = {
  titleKey: "主旨",
  components: [
    c("paragraph", "", "", { props: { text: "採購、合約與差旅共用這一張。依填寫的內容決定要經過哪些審查與簽核。" } }),
    section("申請內容", [
      c("text", "主旨", "主旨", { required: true, placeholder: "例如：設計部筆電汰換", rules: { minLength: 2, maxLength: 60 } }),
      c("radio", "申請類型", "申請類型", { required: true, options: opts("採購", "合約", "差旅"), width: 6 }),
      c("switch", "緊急案件", "緊急案件", { help: "一萬元以下的緊急採購會自動核准。", width: 6 }),
      c("currency", "申請金額", "申請金額", { required: true, rules: { min: 1, max: 999999999 }, props: { decimals: 0 }, help: "金額決定由誰簽核。", width: 6 }),
      c("select", "幣別", "幣別", { required: true, default: "TWD", options: opts("TWD", "USD", "EUR", "JPY"), width: 6 }),
      c("radio", "交易地區", "交易地區", { required: true, default: "國內", options: opts("國內", "國外", "高風險"), width: 6 }),
      c("radio", "資料存取", "資料存取", { required: true, default: "無", options: opts("無", "一般", "個資"), help: "對方會不會接觸到公司資料。", width: 6 }),
    ]),
    section("採購與合約", [
      c("text", "供應商名稱", "供應商名稱", { required: true, width: 6 }),
      c("text", "供應商統編", "統一編號", { rules: { format: "taxId" }, width: 6 }),
      c("table", "明細", "明細", {
        columns: [
          { key: "品名", label: "品名", type: "text", required: true },
          { key: "數量", label: "數量", type: "number" },
          { key: "金額", label: "金額", type: "currency", sum: true },
        ],
        rules: { maxItems: 50 },
      }),
    ], { visibleWhen: when("申請類型", "差旅", "!=") }),
    section("差旅行程", [
      c("daterange", "出差期間", "出差期間", { required: true, width: 6 }),
      c("text", "目的地", "目的地", { required: true, width: 6 }),
    ], { visibleWhen: when("申請類型", "差旅") }),
    c("textarea", "說明", "說明", { props: { rows: 3 }, rules: { maxLength: 1000 } }),
    c("file", "附件", "附件", { help: "報價單、合約草稿或行程表。", props: { maxFiles: 5, maxSizeMb: 10, accept: ["pdf", "png", "jpg", "jpeg", "docx", "xlsx"] } }),
    section("受理與查核", [
      result("文件齊備", "文件齊備", "申請受理", ["是", "否"]),
      result("補件結果", "補件結果", "補件作業", ["已補齊", "逾期"]),
      result("供應商狀態", "供應商狀態", "供應商查核", ["既有", "新"]),
      result("KYC結果", "KYC 結果", "供應商 KYC", ["通過", "存疑", "拒絕"]),
      result("盡職調查結果", "盡職調查結果", "加強盡職調查", ["通過", "拒絕"]),
      result("供應商風險", "供應商風險", "供應商風險評級", ["低", "中", "高"]),
      result("差旅政策", "差旅政策", "差旅政策檢查", ["符合", "例外", "違反"]),
      result("差旅例外結果", "差旅例外結果", "差旅例外審核", ["核准", "駁回"]),
    ]),
    section("審查", [
      result("採購審查結果", "採購審查結果", "採購審查", ["通過", "退回"]),
      note("採購審查意見", "採購審查意見", "採購審查"),
      result("法務審查結果", "法務審查結果", "法務審查", ["通過", "退回"]),
      note("法務審查意見", "法務審查意見", "法務審查"),
      result("資安審查結果", "資安審查結果", "資安審查", ["通過", "退回"]),
      note("資安審查意見", "資安審查意見", "資安審查"),
      result("超出預算", "超出預算", "預算檢查", ["否", "是"]),
      result("預算追加結果", "預算追加結果", "預算追加", ["核准", "駁回"]),
    ]),
    section("簽核與付款", [
      result("簽核結果", "簽核結果", ["主管簽核", "處長簽核", "財務長簽核", "總經理簽核"], ["核准", "駁回"]),
      note("簽核意見", "簽核意見", ["主管簽核", "處長簽核", "財務長簽核", "總經理簽核"]),
      result("董事會結果", "董事會結果", "董事會決議", ["通過", "否決"]),
      result("付款結果", "付款結果", "付款執行", ["成功", "失敗"]),
    ]),
    c("button", "", "送出申請", { width: 3, props: { action: "submit", variant: "solid" } }),
    c("button", "", "存草稿", { width: 3, props: { action: "draft", variant: "outline" } }),
  ],
};
writeFileSync(new URL("../api/Seed/demo-form.json", import.meta.url), JSON.stringify({
  name: "採購與差旅申請",
  description: "示範表單：採購、合約、差旅共用一張，依金額與地區走不同的審查與簽核。",
  schema,
}, null, 2) + "\n");
