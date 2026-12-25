import { tr } from "~/utils/tr";
import { checkRange, type RangeValue, type Kit } from "../define";

export default {
  type: "daterange",
  name: tr("日期區間"), group: tr("日期時間"),
  grouped: true,
  limits: { type: "date", fields: [["minDate", tr("最早")], ["maxDate", tr("最晚")]] },
  blank: () => ({ start: null, end: null }),
  empty: (v) => !(v as RangeValue).start && !(v as RangeValue).end,
  validate: checkRange,
  text: (_, v) => { const r = v as RangeValue; return r.start || r.end ? `${r.start} ～ ${r.end}` : ""; },
  glyph: '<rect x="2" y="8" width="18" height="12" rx="2" /><rect x="28" y="8" width="18" height="12" rx="2" /><path d="M21.500 14h5" class="hot" />',
} satisfies Kit as Kit;
