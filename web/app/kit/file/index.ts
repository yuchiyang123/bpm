import { tr } from "~/utils/tr";
import type { FileValue } from "~/types/bpm";
import type { Kit } from "../define";

export default {
  type: "file",
  name: tr("檔案上傳"), group: tr("檔案與表格"),
  grouped: true, emptyMessage: tr("請上傳檔案"),
  create: { props: { maxFiles: 5, maxSizeMb: 10 } },
  blank: () => [],
  validate: (c, v) => ((v as FileValue[]).length > (c.props?.maxFiles ?? 5) ? tr("最多 {0} 個檔案", c.props?.maxFiles ?? 5) : null),
  text: (_, v) => (v as FileValue[]).map((f) => f.name).join(tr("、")),
  glyph: '<path d="M16 3h11l6 6v16H16z" /><path d="M27 3v6h6" /><path d="M24.500 21v-7M21.500 16.500l3-3 3 3" class="hot" />',
} satisfies Kit as Kit;
