import { tr } from "~/utils/tr";
import type { Kit } from "../define";
import { flagText, flagValue } from "./flag";

export default {
  type: "checkbox",
  name: tr("勾選框"), group: tr("選擇"),
  single: true, mappable: true, preset: true,
  blank: () => false,
  empty: (v) => v !== true,
  emptyMessage: tr("請勾選"),
  text: flagText,
  flow: flagValue,
  glyph: '<rect x="4" y="9" width="10" height="10" rx="2" /><path d="M6.500 14l2 2.200 3.500-4.500" class="hot" /><path d="M20 14h22" />',
} satisfies Kit as Kit;
