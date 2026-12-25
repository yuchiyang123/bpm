import { tr } from "~/utils/tr";
import type { Kit } from "../define";
import { flagText, flagValue } from "../checkbox/flag";

export default {
  type: "switch",
  name: tr("開關"), group: tr("選擇"),
  single: true, mappable: true, preset: true,
  blank: () => false,
  like: "checkbox",
  text: flagText,
  flow: flagValue,
  glyph: '<rect x="11" y="7" width="26" height="14" rx="7" /><circle cx="30" cy="14" r="4" class="fill" />',
} satisfies Kit as Kit;
