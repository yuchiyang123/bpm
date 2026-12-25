import { tr } from "~/utils/tr";
import type { FormComponent } from "~/types/bpm";

const FORMATS: Record<string, [RegExp, string]> = {
  email: [/^[^@\s]+@[^@\s]+\.[^@\s]+$/, tr("Email 格式不對")],
  phone: [/^[+0-9][0-9\-() #]{5,19}$/, tr("電話格式不對")],
  url: [/^https?:\/\/\S+$/i, tr("網址格式不對")],
  taxId: [/^[0-9]{8}$/, tr("統一編號是 8 位數字")],
};
export function checkText(c: FormComponent, v: unknown) {
  const r = c.rules ?? {};
  const s = String(v);
  if (r.minLength != null && s.length < r.minLength) return tr("至少 {0} 個字", r.minLength);
  if (r.maxLength != null && s.length > r.maxLength) return tr("最多 {0} 個字", r.maxLength);
  if (r.format === "custom" && r.pattern) {
    try { return new RegExp(`^(?:${r.pattern})$`).test(s) ? null : r.patternMessage || tr("格式不對"); } catch { return null; }
  }
  const f = r.format ? FORMATS[r.format] : undefined;
  return f && !f[0].test(s) ? f[1] : null;
}
