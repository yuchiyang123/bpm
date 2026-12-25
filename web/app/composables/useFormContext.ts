import type { InjectionKey } from "vue";
import type { DayPart, FormComponent, FormValues } from "~/types/bpm";

export type FormContext = {
  values: FormValues;
  errors: Record<string, string>;
  shown: ComputedRef<Set<string>>;
  /** 欄位代號 → 算不出來的原因，或剩餘額度之類的提醒。 */
  notes: ComputedRef<Record<string, string>>;
  /** 期間欄位代號 → 每一天算多少。 */
  days: ComputedRef<Record<string, DayPart[]>>;
  readonly: boolean;
  /** 不真的上傳檔案（設計階段的預覽與試跑）。 */
  preview: boolean;
  press: (c: FormComponent) => void;
};
export const formContextKey: InjectionKey<FormContext> = Symbol("form");
