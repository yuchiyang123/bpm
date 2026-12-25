import { checkCount, type Kit } from "../define";
import { cellText } from "./cells";

type Row = Record<string, unknown>;

export default {
  type: "table",
  name: "明細表格", group: "檔案與表格",
  grouped: true, emptyMessage: "請至少填一列",
  limits: { type: "number", fields: [["minItems", "最少幾列"], ["maxItems", "最多幾列"]] },
  create: () => ({ columns: [{ key: "品名", label: "品名", type: "text" }, { key: "金額", label: "金額", type: "currency", sum: true }] }),
  blank: () => [],
  validate: (c, v) => {
    const rows = v as Row[];
    for (const [i, row] of rows.entries())
      for (const col of c.columns ?? [])
        if (col.required && (row[col.key] == null || row[col.key] === "" || row[col.key] === false)) return `第 ${i + 1} 列「${col.label}」必填`;
    return checkCount(c, rows.length, "列");
  },
  text: (c, v) => (v as Row[]).map((row) => (c.columns ?? []).map((col) => cellText(col, row[col.key])).filter(Boolean).join(" ")).join("；"),
  glyph: '<rect x="3" y="4" width="42" height="20" rx="2" /><path d="M3 10.500h42M3 17h42M17 4v20M31 4v20" />',
} satisfies Kit as Kit;
