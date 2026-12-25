import { tr } from "~/utils/tr";
import type { FormComponent } from "~/types/bpm";
import { formatNumber } from "../define";

export function checkNumber(c: FormComponent, v: unknown, decimals: number) {
  const r = c.rules ?? {};
  const n = Number(v);
  if (!Number.isFinite(n)) return tr("請填數字");
  if (r.min != null && n < r.min) return tr("不能小於 {0}", r.min);
  if (r.max != null && n > r.max) return tr("不能大於 {0}", r.max);
  const d = c.props?.decimals ?? decimals;
  return Number(n.toFixed(Math.min(d, 12))) === n ? null : d === 0 ? tr("請填整數") : tr("最多 {0} 位小數", d);
}
export const numberText = (c: FormComponent, v: unknown) => formatNumber(v) + (c.props?.unit ? ` ${c.props.unit}` : "");
