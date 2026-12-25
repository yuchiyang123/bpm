import { tr } from "~/utils/tr";
import type { Kit } from "../define";
import { checkText } from "./check";

export default {
  type: "text",
  name: tr("單行文字"), group: tr("文字與數字"),
  mappable: true, placeholder: true, preset: true, calc: ["lookup", "when"],
  limits: { type: "number", fields: [["minLength", tr("最少字數")], ["maxLength", tr("最多字數")]] },
  validate: checkText,
  glyph: '<rect x="2" y="8" width="44" height="12" rx="2" /><path d="M7 11.5v5" class="hot" />',
} satisfies Kit as Kit;
