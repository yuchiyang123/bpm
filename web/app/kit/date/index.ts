import { tr } from "~/utils/tr";
import { checkDate, type Kit } from "../define";

export default {
  type: "date",
  name: tr("日期"), group: tr("日期時間"),
  mappable: true, preset: true, calc: ["lookup"],
  limits: { type: "date", fields: [["minDate", tr("最早")], ["maxDate", tr("最晚")]] },
  validate: (c, v) => checkDate(c, String(v)),
  glyph: '<rect x="13" y="4" width="22" height="21" rx="2" /><path d="M13 10h22M19 2v4M29 2v4" /><rect x="26" y="17" width="4" height="4" class="fill" />',
} satisfies Kit as Kit;
