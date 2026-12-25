import { tr } from "~/utils/tr";
import type { FormComponent } from "~/types/bpm";
/** 流程比對用，不能翻譯。 */
export const flagValue = (c: FormComponent, v: unknown) => (v === true ? c.props?.trueValue || "是" : c.props?.falseValue || "否");
export const flagText = (c: FormComponent, v: unknown) => tr(flagValue(c, v));
