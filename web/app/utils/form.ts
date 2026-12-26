import { tr } from "~/utils/tr";
import type { ComponentType, FlowBinding, FormComponent, FormSchema, FormValues, InputType, Role, StageSetting } from "~/types/bpm";
import { KIT, KITS } from "~/kit";
import { formatNumber, options } from "~/kit/define";
import { cellText, sumColumn } from "~/kit/table/cells";
import { evaluateCondition } from "./conditions";

export { cellText, formatNumber, options, sumColumn };

/** 元件庫的分組。features 沒開通的不列出來。 */
export const componentGroups = (features?: string[]) => {
  const usable = KITS.filter((k) => !k.feature || !features || features.includes(k.feature));
  return [...new Set(usable.map((k) => k.group))].map((title) => ({ title, items: usable.filter((k) => k.group === title) }));
};
export const COMPONENT_NAMES = Object.fromEntries(KITS.map((k) => [k.type, k.name])) as Record<ComponentType, string>;
export const isInput = (c: FormComponent): c is FormComponent & { type: InputType } => !!KIT[c.type] && !KIT[c.type].kind;
export const isContainer = (c: FormComponent) => KIT[c.type]?.kind === "container";
export const isMappable = (c: FormComponent) => !!KIT[c.type]?.mappable;
export const isNumber = (type: string) => !!KIT[type as ComponentType]?.number;
/** 值由系統算，不給人填。 */
export const isCalculated = (c: FormComponent) => !!(c.props?.sumFrom || c.props?.calc);
/** 這個元件可能的值；自由填寫的是 null。 */
export const choicesOf = (c: FormComponent): string[] | null =>
  c.options?.map((o) => o.value) ?? (c.type === "switch" || c.type === "checkbox" ? [c.props?.trueValue || "是", c.props?.falseValue || "否"] : null);
export const KEY_PATTERN = /^[\p{L}_][\p{L}\p{N}_]*$/u;

export const flatten = (list: FormComponent[]): FormComponent[] => list.flatMap((c) => [c, ...(c.slots ?? []).flatMap(flatten)]);
export const inputsOf = (schema: FormSchema) => flatten(schema.components).filter(isInput);

/** nodeId 是 null 代表申請人。 */
export const filledBy = (c: FormComponent, nodeId: string | null) => (nodeId === null ? !c.stages?.length : !!c.stages?.includes(nodeId));

export const newId = () => `c${Date.now().toString(36)}${Math.random().toString(36).slice(2, 7)}`;

export function uniqueKey(base: string, taken: Set<string>) {
  const clean = base.replace(/[^\p{L}\p{N}_]/gu, "").replace(/^(?=\p{N})/u, "_") || tr("欄位");
  if (!taken.has(clean)) return clean;
  let i = 2;
  while (taken.has(`${clean}${i}`)) i++;
  return `${clean}${i}`;
}

export function createComponent(type: ComponentType, taken: Set<string>): FormComponent {
  const { name, kind, create } = KIT[type];
  const extra = JSON.parse(JSON.stringify((typeof create === "function" ? create() : create) ?? {}));
  return { id: newId(), type, key: kind ? "" : uniqueKey(name, taken), label: name, width: 12, props: {}, rules: {}, ...extra };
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
  const blank = KIT[c.type].blank?.() ?? null;
  if (Array.isArray(blank)) return Array.isArray(c.default) ? [...c.default] : blank;
  return typeof blank === "boolean" ? c.default === true : blank ?? c.default ?? null;
};

export const initialValues = (schema: FormSchema, given: FormValues = {}): FormValues =>
  Object.fromEntries(inputsOf(schema).map((c) => [c.key, given[c.key] ?? defaultValue(c)]));

/** 值 → 條件比對用的文字，和後端 ComponentModule.FlowText 相同。 */
export function toFlowText(c: FormComponent, v: unknown): string {
  const own = KIT[c.type].flow;
  if (own) return own(c, v);
  if (v == null) return "";
  if (Array.isArray(v)) return v.filter((x) => typeof x !== "object").join(",");
  return typeof v === "object" ? "" : String(v);
}

/** 依目前的值算出哪些元件（id）要藏起來。被藏的欄位當作沒填，可能讓別的欄位也跟著藏。 */
export function hiddenIds(schema: FormSchema, values: FormValues): Set<string> {
  const byKey = new Map(inputsOf(schema).map((c) => [c.key, c]));
  let hidden = new Set<string>();
  for (let round = 0; round < 8; round++) {
    const get = (key: string) => {
      const c = byKey.get(key);
      return !c || (hidden.has(c.id) && !KIT[c.type].single) ? "" : toFlowText(c, hidden.has(c.id) ? null : values[key]);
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

/** 送出前的即時檢查，讓人馬上看到問題。最後以後端為準。 */
export function validateValue(c: FormComponent, v: unknown): string | null {
  if (isCalculated(c)) return null;
  const kit = KIT[c.type];
  if (v == null || v === "" || (Array.isArray(v) && !v.length) || kit.empty?.(v)) return c.required ? kit.emptyMessage ?? tr("必填") : null;
  return kit.validate?.(c, v) ?? null;
}

/** 給人看的文字；沒有值是空字串。 */
export function displayText(c: FormComponent, v: unknown): string {
  const kit = KIT[c.type];
  if (!kit.single && (v == null || v === "")) return "";
  return kit.text ? kit.text(c, v) : String(v);
}

/** 計算欄位用到哪些欄位的代號（可能多抓，不會漏）。 */
export function calcUses(c: FormComponent, keys: string[]): string[] {
  const calc = c.props?.calc;
  if (c.props?.sumFrom) return [c.props.sumFrom.split(".")[0]!];
  if (!calc) return [];
  if (calc.kind === "formula") return keys.filter((k) => calc.expr?.includes(k));
  if (calc.kind === "when") return (calc.cases ?? []).flatMap((x) => conditionFields(x.when));
  return [calc.from, calc.typeKey, calc.of].filter((x): x is string => !!x);
}
export const conditionFields = (g: FormComponent["visibleWhen"]): string[] => (g ? [...(g.leaves ?? []).map((l) => l.field), ...(g.groups ?? []).flatMap(conditionFields)] : []);

const NAME = /[\p{L}_][\p{L}\p{N}_]*(?:\.[\p{L}_][\p{L}\p{N}_]*)?/gu;
/** 改欄位代號後，把用到它的條件、對應、計算、請假設定一起改。表格的欄位寫「表格.欄位」。 */
export function renameRefs({ schema, binding }: { schema: FormSchema; binding: FlowBinding }, old: string, next: string) {
  const swap = (v: string) => (v === old ? next : !old.includes(".") && v.startsWith(`${old}.`) ? next + v.slice(old.length) : v);
  const each = (o: object | null | undefined, ...names: string[]) => {
    const x = o as Record<string, unknown> | null | undefined;
    for (const n of names) if (typeof x?.[n] === "string") x[n] = swap(x[n]);
  };
  const fix = (g?: FormComponent["visibleWhen"]) => { g?.leaves?.forEach((l) => each(l, "field")); g?.groups?.forEach(fix); };
  each(schema, "titleKey");
  each(binding.fieldMap, ...Object.keys(binding.fieldMap));
  for (const s of Object.values(binding.stages)) each(s, "fieldKey");
  each(binding.leave, "typeKey", "periodKey", "proofKey", "recordKey");
  for (const c of flatten(schema.components)) {
    fix(c.visibleWhen);
    each(c.props, "setField", "sumFrom", "busyDuring");
    const calc = c.props?.calc;
    each(calc, "from", "typeKey", "of");
    if (calc?.expr) calc.expr = calc.expr.replace(NAME, swap);
    calc?.cases?.forEach((x) => fix(x.when));
  }
}

/** 匯入 JSON：只收看得懂的結構。id 重新產生，避免和別的表單撞在一起。 */
export function parseSchema(text: string): FormSchema {
  const raw = JSON.parse(text);
  const schema = (raw?.schema ?? raw) as FormSchema;
  if (!Array.isArray(schema?.components)) throw new Error(tr("找不到 components，這不是表單的 JSON。"));
  const walk = (list: unknown[]): FormComponent[] => list.map((x) => {
    const c = x as FormComponent;
    if (!c || !(c.type in COMPONENT_NAMES)) throw new Error(tr("不認得的元件類型「{0}」。", String(c?.type)));
    const width = Math.min(12, Math.max(1, Math.round(Number(c.width)) || 12));
    const out: FormComponent = { ...c, id: newId(), key: String(c.key ?? ""), label: String(c.label ?? ""), width, props: c.props ?? {}, rules: c.rules ?? {} };
    if (isContainer(out)) out.slots = (Array.isArray(c.slots) && c.slots.length ? c.slots : [[]]).map((s) => walk(Array.isArray(s) ? s : []));
    else delete out.slots;
    return out;
  });
  return { titleKey: schema.titleKey ?? null, components: walk(schema.components) };
}

/** 可以拿來決定「這一關給誰」的員工欄位。 */
export const pickersOf = (schema: FormSchema) => inputsOf(schema).filter((c) => c.type === "employee").map((c) => ({ key: c.key, label: c.label || c.key }));
/** 流程圖上這一關寫誰處理；還沒選好就是 undefined。 */
export const handlerName = (s: StageSetting, roles: Role[], pickers: { key: string; label: string }[]) =>
  s.roleId === "@person" ? s.personName ?? undefined
  : s.roleId === "@field" ? ((f) => f && tr("「{0}」選的人", f.label))(pickers.find((p) => p.key === s.fieldKey))
  : roles.find((r) => r.id === s.roleId)?.name;
