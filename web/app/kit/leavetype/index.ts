import { tr } from "~/utils/tr";
import { type RefValue, type Kit } from "../define";

export default {
  type: "leavetype",
  name: tr("假別"), group: tr("公司資料"), feature: "leave",
  mappable: true, emptyMessage: tr("請選擇"),
  text: (_, v) => (v as RefValue).name ?? "",
  flow: (_, v) => (v as RefValue | null)?.name ?? "",
  glyph: '<rect x="2" y="4" width="44" height="20" rx="2" /><path d="M7 11h14" /><path d="M7 18h34" opacity=".4" /><path d="M7 18h19" stroke-width="3" class="hot" />',
} satisfies Kit as Kit;
