import type { FormComponent } from "~/types/bpm";
export const flagText = (c: FormComponent, v: unknown) => (v === true ? c.props?.trueValue || "是" : c.props?.falseValue || "否");
