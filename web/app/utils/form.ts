import type { ComponentType, FormComponent, FormSchema, FormValues, FileValue, InputType, TableColumn } from "~/types/bpm";
import { evaluateCondition } from "./conditions";

export const COMPONENT_GROUPS: { title: string; items: { type: ComponentType; name: string }[] }[] = [
  { title: "文字與數字", items: [
    { type: "text", name: "單行文字" }, { type: "textarea", name: "多行文字" }, { type: "number", name: "數字" }, { type: "currency", name: "金額" },
  ] },
  { title: "日期時間", items: [
    { type: "date", name: "日期" }, { type: "time", name: "時間" }, { type: "daterange", name: "日期區間" },
  ] },
  { title: "選擇", items: [
    { type: "radio", name: "單選" }, { type: "select", name: "下拉選單" }, { type: "checkboxgroup", name: "複選" }, { type: "multiselect", name: "多選下拉" },
    { type: "checkbox", name: "勾選框" }, { type: "switch", name: "開關" },
  ] },
  { title: "檔案與表格", items: [{ type: "file", name: "檔案上傳" }, { type: "table", name: "明細表格" }] },
  { title: "版面", items: [
    { type: "heading", name: "標題" }, { type: "paragraph", name: "說明文字" }, { type: "divider", name: "分隔線" },
    { type: "section", name: "區塊" }, { type: "columns", name: "分欄" }, { type: "button", name: "按鈕" },
  ] },
];
export const COMPONENT_NAMES = Object.fromEntries(COMPONENT_GROUPS.flatMap((g) => g.items).map((i) => [i.type, i.name])) as Record<ComponentType, string>;

const INPUTS = new Set<string>(["text", "textarea", "number", "currency", "date", "time", "daterange", "select", "multiselect", "radio", "checkbox", "checkboxgroup", "switch", "file", "table"]);
export const MAPPABLE = new Set<string>(["text", "textarea", "number", "currency", "date", "time", "select", "radio", "checkbox", "switch"]);
export const isInput = (c: FormComponent): c is FormComponent & { type: InputType } => INPUTS.has(c.type);
export const isContainer = (c: FormComponent) => c.type === "section" || c.type === "columns";
export const isChoice = (c: FormComponent) => ["select", "multiselect", "radio", "checkboxgroup"].includes(c.type);
export const isNumber = (type: string) => type === "number" || type === "currency";
export const KEY_PATTERN = /^[\p{L}_][\p{L}\p{N}_]*$/u;

export const flatten = (list: FormComponent[]): FormComponent[] => list.flatMap((c) => [c, ...(c.slots ?? []).flatMap(flatten)]);
export const inputsOf = (schema: FormSchema) => flatten(schema.components).filter(isInput);

/** nodeId 是 null 代表申請人。 */
export const filledBy = (c: FormComponent, nodeId: string | null) => (nodeId === null ? !c.stages?.length : !!c.stages?.includes(nodeId));

export const newId = () => `c${Date.now().toString(36)}${Math.random().toString(36).slice(2, 7)}`;
export const options = (...values: string[]) => values.map((v) => ({ value: v, label: v }));

export function uniqueKey(base: string, taken: Set<string>) {
  const clean = base.replace(/[^\p{L}\p{N}_]/gu, "").replace(/^(?=\p{N})/u, "_") || "欄位";
  if (!taken.has(clean)) return clean;
  let i = 2;
  while (taken.has(`${clean}${i}`)) i++;
  return `${clean}${i}`;
}

export function createComponent(type: ComponentType, taken: Set<string>): FormComponent {
  const name = COMPONENT_NAMES[type];
  const c: FormComponent = { id: newId(), type, key: INPUTS.has(type) ? uniqueKey(name, taken) : "", label: name, width: 12, props: {}, rules: {} };
  if (["radio", "select", "checkboxgroup", "multiselect"].includes(type)) c.options = options("選項一", "選項二");
  switch (type) {
    case "textarea": c.props = { rows: 3 }; break;
    case "currency": c.props = { decimals: 0 }; break;
    case "file": c.props = { maxFiles: 5, maxSizeMb: 10 }; break;
    case "table":
      c.columns = [{ key: "品名", label: "品名", type: "text" }, { key: "金額", label: "金額", type: "currency", sum: true }];
      break;
    case "heading": c.props = { level: 2 }; break;
    case "paragraph": c.label = ""; c.props = { text: "寫一段給填表人看的說明。" }; break;
    case "divider": c.label = ""; break;
    case "button": c.label = "送出"; c.width = 3; c.props = { action: "submit", variant: "solid" }; break;
    case "section": c.slots = [[]]; break;
    case "columns": c.label = ""; c.slots = [[], []]; break;
  }
  return c;
}

export function cloneComponent(source: FormComponent, taken: Set<string>): FormComponent {
  const c: FormComponent = JSON.parse(JSON.stringify(source));
  for (const x of flatten([c])) {
    x.id = newId();
    if (x.key) taken.add((x.key = uniqueKey(x.key, taken)));
  }
  return c;
}

export const defaultValue = (c: FormComponent): unknown => {
  if (c.type === "checkbox" || c.type === "switch") return c.default === true;
  if (c.type === "multiselect" || c.type === "checkboxgroup" || c.type === "table" || c.type === "file") return Array.isArray(c.default) ? [...c.default] : [];
  if (c.type === "daterange") return { start: null, end: null };
  return c.default ?? null;
};

export const initialValues = (schema: FormSchema, given: FormValues = {}): FormValues =>
  Object.fromEntries(inputsOf(schema).map((c) => [c.key, given[c.key] ?? defaultValue(c)]));

/** 值 → 條件比對用的文字，和後端 FormValues.ToFlowText 相同。 */
export function toFlowText(c: FormComponent, v: unknown): string {
  if (c.type === "checkbox" || c.type === "switch") return v === true ? c.props?.trueValue || "是" : c.props?.falseValue || "否";
  if (v == null) return "";
  if (Array.isArray(v)) return v.filter((x) => typeof x !== "object").join(",");
  return typeof v === "object" ? "" : String(v);
}

export const sumColumn = (rows: unknown, key: string) =>
  Array.isArray(rows) ? Math.round(rows.reduce((n, r) => n + (Number(r?.[key]) || 0), 0) * 1e6) / 1e6 : 0;

/** 依目前的值算出哪些元件（id）要藏起來。被藏的欄位當作沒填，可能讓別的欄位也跟著藏。 */
export function hiddenIds(schema: FormSchema, values: FormValues): Set<string> {
  const byKey = new Map(inputsOf(schema).map((c) => [c.key, c]));
  let hidden = new Set<string>();
  for (let round = 0; round < 8; round++) {
    const get = (key: string) => {
      const c = byKey.get(key);
      return !c || (hidden.has(c.id) && c.type !== "switch" && c.type !== "checkbox") ? "" : toFlowText(c, hidden.has(c.id) ? null : values[key]);
    };
    const next = new Set<string>();
    const visit = (list: FormComponent[], parentHidden: boolean) => {
      for (const c of list) {
        const h = parentHidden || !evaluateCondition(c.visibleWhen, get);
        if (h) next.add(c.id);
        c.slots?.forEach((s) => visit(s, h));
      }
    };
    visit(schema.components, false);
    if (next.size === hidden.size && [...next].every((x) => hidden.has(x))) break;
    hidden = next;
  }
  return hidden;
}

const FORMATS: Record<string, [RegExp, string]> = {
  email: [/^[^@\s]+@[^@\s]+\.[^@\s]+$/, "Email 格式不對"],
  phone: [/^[+0-9][0-9\-() #]{5,19}$/, "電話格式不對"],
  url: [/^https?:\/\/\S+$/i, "網址格式不對"],
  taxId: [/^[0-9]{8}$/, "統一編號是 8 位數字"],
};

/** 送出前的即時檢查，讓人馬上看到問題。最後以後端 FormValues.Check 為準。 */
export function validateValue(c: FormComponent, v: unknown): string | null {
  const r = c.rules ?? {};
  const range = v as { start?: string | null; end?: string | null } | null;
  const empty = v == null || v === "" || (Array.isArray(v) && !v.length) || (c.type === "checkbox" && v !== true) || (c.type === "daterange" && !range?.start && !range?.end);
  if (empty) {
    if (!c.required) return null;
    return c.type === "checkbox" ? "請勾選" : isChoice(c) ? "請選擇" : c.type === "file" ? "請上傳檔案" : c.type === "table" ? "請至少填一列" : "必填";
  }
  const count = (n: number, unit: string) =>
    r.minItems != null && n < r.minItems ? `至少 ${r.minItems} ${unit}` : r.maxItems != null && n > r.maxItems ? `最多 ${r.maxItems} ${unit}` : null;
  const date = (d: string) => (r.minDate && d < r.minDate ? `不能早於 ${r.minDate}` : r.maxDate && d > r.maxDate ? `不能晚於 ${r.maxDate}` : null);
  switch (c.type) {
    case "text": case "textarea": {
      const s = String(v);
      if (r.minLength != null && s.length < r.minLength) return `至少 ${r.minLength} 個字`;
      if (r.maxLength != null && s.length > r.maxLength) return `最多 ${r.maxLength} 個字`;
      if (r.format === "custom" && r.pattern) {
        try { return new RegExp(`^(?:${r.pattern})$`).test(s) ? null : r.patternMessage || "格式不對"; } catch { return null; }
      }
      const f = r.format ? FORMATS[r.format] : undefined;
      return f && !f[0].test(s) ? f[1] : null;
    }
    case "number": case "currency": {
      const n = Number(v);
      if (!Number.isFinite(n)) return "請填數字";
      if (r.min != null && n < r.min) return `不能小於 ${r.min}`;
      if (r.max != null && n > r.max) return `不能大於 ${r.max}`;
      const d = c.props?.decimals ?? (c.type === "currency" ? 2 : 6);
      return Number(n.toFixed(Math.min(d, 12))) === n ? null : d === 0 ? "請填整數" : `最多 ${d} 位小數`;
    }
    case "date": return date(String(v));
    case "daterange":
      if (!range?.start || !range.end) return "起訖日期都要填";
      return range.start > range.end ? "結束日期不能早於開始日期" : date(range.start) ?? date(range.end);
    case "multiselect": case "checkboxgroup": return count((v as unknown[]).length, "項");
    case "file": return (v as FileValue[]).length > (c.props?.maxFiles ?? 5) ? `最多 ${c.props?.maxFiles ?? 5} 個檔案` : null;
    case "table": {
      const rows = v as Record<string, unknown>[];
      for (const [i, row] of rows.entries())
        for (const col of c.columns ?? [])
          if (col.required && (row[col.key] == null || row[col.key] === "" || row[col.key] === false)) return `第 ${i + 1} 列「${col.label}」必填`;
      return count(rows.length, "列");
    }
    default: return null;
  }
}

const numberFormat = new Intl.NumberFormat("zh-TW", { maximumFractionDigits: 6 });
export const formatNumber = (v: unknown) => (v == null || v === "" || !Number.isFinite(Number(v)) ? "" : numberFormat.format(Number(v)));

const cellText = (col: TableColumn, v: unknown) =>
  col.type === "checkbox" ? (v ? "是" : "否") : isNumber(col.type) ? formatNumber(v) : String(v ?? "");

/** 給人看的文字；表格和檔案由畫面自己畫，這裡只給摘要。 */
export function displayText(c: FormComponent, v: unknown): string {
  if (c.type === "switch" || c.type === "checkbox") return toFlowText(c, v);
  if (v == null || v === "") return "";
  const label = (x: unknown) => c.options?.find((o) => o.value === x)?.label ?? String(x);
  switch (c.type) {
    case "number": case "currency": return formatNumber(v) + (c.props?.unit ? ` ${c.props.unit}` : "");
    case "select": case "radio": return label(v);
    case "multiselect": case "checkboxgroup": return (v as unknown[]).map(label).join("、");
    case "daterange": { const r = v as { start: string; end: string }; return `${r.start} ～ ${r.end}`; }
    case "file": return (v as FileValue[]).map((f) => f.name).join("、");
    case "table": return (v as Record<string, unknown>[]).map((row) => (c.columns ?? []).map((col) => cellText(col, row[col.key])).filter(Boolean).join(" ")).join("；");
    default: return String(v);
  }
}
export { cellText };

/** 匯入 JSON：只收看得懂的結構。id 重新產生，避免和別的表單撞在一起。 */
export function parseSchema(text: string): FormSchema {
  const raw = JSON.parse(text);
  const schema = (raw?.schema ?? raw) as FormSchema;
  if (!Array.isArray(schema?.components)) throw new Error("找不到 components，這不是表單的 JSON。");
  const walk = (list: unknown[]): FormComponent[] => list.map((x) => {
    const c = x as FormComponent;
    if (!c || !(c.type in COMPONENT_NAMES)) throw new Error(`不認得的元件類型「${String(c?.type)}」。`);
    const width = Math.min(12, Math.max(1, Math.round(Number(c.width)) || 12));
    const out: FormComponent = { ...c, id: newId(), key: String(c.key ?? ""), label: String(c.label ?? ""), width, props: c.props ?? {}, rules: c.rules ?? {} };
    if (isContainer(out)) out.slots = (Array.isArray(c.slots) && c.slots.length ? c.slots : [[]]).map((s) => walk(Array.isArray(s) ? s : []));
    else delete out.slots;
    return out;
  });
  return { titleKey: schema.titleKey ?? null, components: walk(schema.components) };
}
