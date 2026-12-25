import type { FormComponent } from "~/types/bpm";
import { formatNumber } from "../define";

export function checkNumber(c: FormComponent, v: unknown, decimals: number) {
  const r = c.rules ?? {};
  const n = Number(v);
  if (!Number.isFinite(n)) return "請填數字";
  if (r.min != null && n < r.min) return `不能小於 ${r.min}`;
  if (r.max != null && n > r.max) return `不能大於 ${r.max}`;
  const d = c.props?.decimals ?? decimals;
  return Number(n.toFixed(Math.min(d, 12))) === n ? null : d === 0 ? "請填整數" : `最多 ${d} 位小數`;
}
export const numberText = (c: FormComponent, v: unknown) => formatNumber(v) + (c.props?.unit ? ` ${c.props.unit}` : "");
