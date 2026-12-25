import { tr } from "~/utils/tr";
import { type RefValue, type Kit } from "../define";

export default {
  type: "leaverecord",
  name: tr("已核准的假"), group: tr("公司資料"), feature: "leave",
  mappable: false, emptyMessage: tr("請選擇"),
  text: (_, v) => (v as RefValue).name ?? "",
  flow: (_, v) => (v as RefValue | null)?.name ?? "",
  glyph: '<rect x="8" y="4" width="32" height="20" rx="2" /><path d="M14 10.500h20" /><path d="M14 17h10" /><path d="M28 14.500l5 5M33 14.500l-5 5" class="hot" />',
} satisfies Kit as Kit;
