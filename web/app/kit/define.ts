// 一種表單元件的前端定義。每種元件一個資料夾：
//   index.ts      名稱、預設內容、檢查、顯示文字（純資料與函式，測試也會讀，不要 import .vue）
//   field.vue     填表時的樣子；沒有這個檔案就用 like 指定的那一種
//   settings.vue  設計器右邊專屬的設定（可省略）
//   readonly.vue  只看不填時的樣子（可省略，預設顯示 text() 的文字）
// 新增或客製一種元件：加一個資料夾，在 kit/index.ts 登記，後端在 api/Components 加同名的類別。
import { lang, tr } from "~/utils/tr";
import type { CalcKind, ComponentType, FormComponent, FormOption, FormRules } from "~/types/bpm";

export type FeatureId = "calc" | "calendar" | "leave" | "import";
export type Limits = { type: "number" | "date"; fields: [keyof FormRules, string][] };
export type Kit = {
  type: ComponentType;
  name: string;
  group: string;
  /** 元件庫裡的縮圖，48×28 的 SVG 內容。 */
  glyph: string;
  kind?: "static" | "container";
  /** 要開通哪個功能才能用。 */
  feature?: FeatureId;
  /** 畫面和設定沿用另一種元件。 */
  like?: ComponentType;
  /** 標籤畫在元件裡面（勾選框、開關）。 */
  single?: boolean;
  /** 一個欄位有好幾個輸入框，標籤要用 legend。 */
  grouped?: boolean;
  /** 值可以拿來對應流程條件。 */
  mappable?: boolean;
  number?: boolean;
  choice?: boolean;
  placeholder?: boolean;
  /** 可以設預設值。 */
  preset?: boolean;
  /** 可以由系統算出值的方式。 */
  calc?: CalcKind[];
  limits?: Limits;
  /** 新拖進來時的內容。 */
  create?: Partial<FormComponent> | (() => Partial<FormComponent>);
  blank?: () => unknown;
  empty?: (v: unknown) => boolean;
  emptyMessage?: string;
  /** 檢查有填的值，沒問題回 null。 */
  validate?: (c: FormComponent, v: unknown) => string | null;
  /** 給人看的文字。 */
  text?: (c: FormComponent, v: unknown) => string;
  /** 流程條件比對用的文字，要和後端 FlowText 相同。 */
  flow?: (c: FormComponent, v: unknown) => string;
};

export const options = (...values: string[]): FormOption[] => values.map((v) => ({ value: v, label: v }));
const numberFormat = new Intl.NumberFormat(lang, { maximumFractionDigits: 6 });
export const formatNumber = (v: unknown) => (v == null || v === "" || !Number.isFinite(Number(v)) ? "" : numberFormat.format(Number(v)));

export const optionLabel = (c: FormComponent, v: unknown) => c.options?.find((o) => o.value === v)?.label ?? String(v);
export const checkCount = (c: FormComponent, n: number, unit: string) => {
  const r = c.rules ?? {};
  return r.minItems != null && n < r.minItems ? tr("至少 {0} {1}", r.minItems, unit) : r.maxItems != null && n > r.maxItems ? tr("最多 {0} {1}", r.maxItems, unit) : null;
};
export const checkDate = (c: FormComponent, d: string) => {
  const r = c.rules ?? {};
  return r.minDate && d < r.minDate ? tr("不能早於 {0}", r.minDate) : r.maxDate && d > r.maxDate ? tr("不能晚於 {0}", r.maxDate) : null;
};
export type RangeValue = { start?: string | null; end?: string | null; startTime?: string | null; endTime?: string | null };
export const checkRange = (c: FormComponent, v: unknown) => {
  const { start, end } = v as RangeValue;
  if (!start || !end) return tr("起訖日期都要填");
  return start > end ? tr("結束日期不能早於開始日期") : checkDate(c, start) ?? checkDate(c, end);
};
export type RefValue = { id: string; name: string };
