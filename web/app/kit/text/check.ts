import type { FormComponent } from "~/types/bpm";

const FORMATS: Record<string, [RegExp, string]> = {
  email: [/^[^@\s]+@[^@\s]+\.[^@\s]+$/, "Email 格式不對"],
  phone: [/^[+0-9][0-9\-() #]{5,19}$/, "電話格式不對"],
  url: [/^https?:\/\/\S+$/i, "網址格式不對"],
  taxId: [/^[0-9]{8}$/, "統一編號是 8 位數字"],
};
export function checkText(c: FormComponent, v: unknown) {
  const r = c.rules ?? {};
  const s = String(v);
  if (r.minLength != null && s.length < r.minLength) return `至少 ${r.minLength} 個字`;
  if (r.maxLength != null && s.length > r.maxLength) return `最多 ${r.maxLength} 個字`;
  if (r.format === "custom" && r.pattern) {
    try { return new RegExp(`^(?:${r.pattern})$`).test(s) ? null : r.patternMessage || "格式不對"; } catch { return null; }
  }
  const f = r.format ? FORMATS[r.format] : undefined;
  return f && !f[0].test(s) ? f[1] : null;
}
