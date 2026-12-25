import type { Kit } from "../define";
import { checkNumber, numberText } from "./check";

export default {
  type: "number",
  name: "數字", group: "文字與數字",
  mappable: true, number: true, placeholder: true, preset: true, calc: ["formula", "duration", "balance", "lookup", "when"],
  limits: { type: "number", fields: [["min", "最小"], ["max", "最大"]] },
  validate: (c, v) => checkNumber(c, v, 6),
  text: numberText,
  glyph: '<rect x="2" y="8" width="44" height="12" rx="2" /><path d="M7 12l2-1v6M13 12q0-1 1.6-1t1.6 1.2T13 17h3.4" />',
} satisfies Kit as Kit;
