import { tr } from "~/utils/tr";
import { type RefValue, type Kit } from "../define";

export default {
  type: "employee",
  name: tr("員工"), group: tr("公司資料"),
  mappable: true, emptyMessage: tr("請選擇"),
  text: (_, v) => (v as RefValue).name ?? "",
  flow: (_, v) => (v as RefValue | null)?.name ?? "",
  glyph: '<circle cx="13" cy="10" r="4.500" /><path d="M5 23q0-7 8-7t8 7" /><path d="M27 9h17M27 15h12" /><path d="M27 21h8" class="hot" />',
} satisfies Kit as Kit;
