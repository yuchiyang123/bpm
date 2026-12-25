import { tr } from "~/utils/tr";
import type { Kit } from "../define";
import { checkNumber, numberText } from "../number/check";

export default {
  type: "currency",
  name: tr("金額"), group: tr("文字與數字"),
  mappable: true, number: true, placeholder: true, preset: true, calc: ["formula", "duration", "balance", "lookup", "when"],
  limits: { type: "number", fields: [["min", tr("最小")], ["max", tr("最大")]] },
  like: "number",
  create: { props: { decimals: 0 } },
  validate: (c, v) => checkNumber(c, v, 2),
  text: numberText,
  glyph: '<rect x="2" y="8" width="44" height="12" rx="2" /><path d="M11 11.5H7.500q-1 0-1 1.2t1 1.200h2.500q1 0 1 1.300t-1 1.300H6.500M8.700 10v8" class="hot" /><path d="M27 17h14" />',
} satisfies Kit as Kit;
