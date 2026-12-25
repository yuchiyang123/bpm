import { tr } from "~/utils/tr";
import { optionLabel, options, type Kit } from "../define";

export default {
  type: "radio",
  name: tr("單選"), grouped: true, group: tr("選擇"),
  mappable: true, choice: true, preset: true, emptyMessage: tr("請選擇"),
  create: () => ({ options: options(tr("選項一"), tr("選項二")) }),
  text: optionLabel,
  glyph: '<circle cx="8" cy="8" r="4" /><circle cx="8" cy="8" r="1.500" class="fill" /><circle cx="8" cy="20" r="4" /><path d="M17 8h26M17 20h20" />',
} satisfies Kit as Kit;
