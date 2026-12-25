import type { InjectionKey } from "vue";
import type { FormComponent, FormValues } from "~/types/bpm";

export type FormContext = {
  values: FormValues;
  errors: Record<string, string>;
  shown: ComputedRef<Set<string>>;
  readonly: boolean;
  /** 不真的上傳檔案（設計階段的預覽與試跑）。 */
  preview: boolean;
  press: (c: FormComponent) => void;
};
export const formContextKey: InjectionKey<FormContext> = Symbol("form");
