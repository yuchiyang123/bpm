import { tr } from "~/utils/tr";
import type { Kit } from "../define";
import { checkText } from "../text/check";

export default {
  type: "textarea",
  name: tr("多行文字"), group: tr("文字與數字"),
  mappable: true, placeholder: true, preset: true, calc: ["lookup", "when"],
  limits: { type: "number", fields: [["minLength", tr("最少字數")], ["maxLength", tr("最多字數")]] },
  create: { props: { rows: 3 } },
  validate: checkText,
  glyph: '<rect x="2" y="3" width="44" height="22" rx="2" /><path d="M7 9h30M7 14h34M7 19h18" />',
} satisfies Kit as Kit;
