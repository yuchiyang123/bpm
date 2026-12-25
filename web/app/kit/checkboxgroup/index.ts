import { tr } from "~/utils/tr";
import { checkCount, optionLabel, options, type Kit } from "../define";

export default {
  type: "checkboxgroup",
  name: tr("複選"), group: tr("選擇"),
  grouped: true, choice: true, preset: true, emptyMessage: tr("請選擇"),
  limits: { type: "number", fields: [["minItems", tr("最少選幾項")], ["maxItems", tr("最多選幾項")]] },
  create: () => ({ options: options(tr("選項一"), tr("選項二")) }),
  blank: () => [],
  validate: (c, v) => checkCount(c, (v as unknown[]).length, tr("項")),
  text: (c, v) => (v as unknown[]).map((x) => optionLabel(c, x)).join(tr("、")),
  glyph: '<rect x="4" y="4" width="8" height="8" rx="1.500" /><path d="M6 8l1.700 1.700L10.500 6" class="hot" /><rect x="4" y="16" width="8" height="8" rx="1.500" /><path d="M17 8h26M17 20h20" />',
} satisfies Kit as Kit;
