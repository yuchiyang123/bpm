import { tr } from "~/utils/tr";
import { checkCount, optionLabel, options, type Kit } from "../define";

export default {
  type: "multiselect",
  name: tr("多選下拉"), group: tr("選擇"),
  placeholder: true, choice: true, preset: true, emptyMessage: tr("請選擇"),
  limits: { type: "number", fields: [["minItems", tr("最少選幾項")], ["maxItems", tr("最多選幾項")]] },
  create: () => ({ options: options(tr("選項一"), tr("選項二")) }),
  blank: () => [],
  validate: (c, v) => checkCount(c, (v as unknown[]).length, tr("項")),
  text: (c, v) => (v as unknown[]).map((x) => optionLabel(c, x)).join(tr("、")),
  glyph: '<rect x="2" y="6" width="44" height="16" rx="2" /><rect x="6" y="10" width="12" height="8" rx="4" class="fill" /><rect x="21" y="10" width="12" height="8" rx="4" />',
} satisfies Kit as Kit;
