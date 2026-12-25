import { tr } from "~/utils/tr";
import { checkRange, type RangeValue, type Kit } from "../define";

export default {
  type: "period",
  name: tr("起訖時間"), group: tr("日期時間"),
  grouped: true, feature: "calendar",
  limits: { type: "date", fields: [["minDate", tr("最早")], ["maxDate", tr("最晚")]] },
  blank: () => ({ start: null, startTime: null, end: null, endTime: null }),
  empty: (v) => !(v as RangeValue).start && !(v as RangeValue).end,
  validate: (c, v) => {
    const p = v as RangeValue;
    return checkRange(c, v) ?? (p.start === p.end && p.startTime && p.endTime && p.startTime >= p.endTime ? tr("結束時間要晚於開始時間") : null);
  },
  text: (_, v) => {
    const p = v as RangeValue;
    if (!p.start && !p.end) return "";
    const from = [p.start, p.startTime].filter(Boolean).join(" ");
    const to = [p.end === p.start ? null : p.end, p.endTime].filter(Boolean).join(" ");
    return to ? `${from} ～ ${to}` : from;
  },
  glyph: '<rect x="2" y="3" width="18" height="10" rx="2" /><circle cx="33" cy="8" r="5" /><path d="M33 5.500V8l2 1.200" class="hot" /><path d="M2 21h44" /><path d="M8 18v6M40 18v6" /><path d="M8 21h32" stroke-width="3" />',
} satisfies Kit as Kit;
