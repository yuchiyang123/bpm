import { tr } from "~/utils/tr";
import { checkCount, type Kit } from "../define";
import { cellText } from "./cells";

type Row = Record<string, unknown>;

export default {
  type: "table",
  name: tr("明細表格"), group: tr("檔案與表格"),
  grouped: true, emptyMessage: tr("請至少填一列"),
  limits: { type: "number", fields: [["minItems", tr("最少幾列")], ["maxItems", tr("最多幾列")]] },
  create: () => ({ columns: [{ key: "品名", label: tr("品名"), type: "text" }, { key: "金額", label: tr("金額"), type: "currency", sum: true }] }),
  blank: () => [],
  validate: (c, v) => {
    const rows = v as Row[];
    for (const [i, row] of rows.entries())
      for (const col of c.columns ?? [])
        if (col.required && (row[col.key] == null || row[col.key] === "" || row[col.key] === false)) return tr("第 {0} 列「{1}」必填", i + 1, col.label);
    return checkCount(c, rows.length, tr("列"));
  },
  text: (c, v) => (v as Row[]).map((row) => (c.columns ?? []).map((col) => cellText(col, row[col.key])).filter(Boolean).join(" ")).join(tr("；")),
  glyph: '<rect x="3" y="4" width="42" height="20" rx="2" /><path d="M3 10.500h42M3 17h42M17 4v20M31 4v20" />',
} satisfies Kit as Kit;
