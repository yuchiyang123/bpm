import { lang, tr } from "~/utils/tr";
import type { CaseStatus } from "~/types/bpm";

const time = { month: "numeric", day: "numeric", hour: "2-digit", minute: "2-digit", hour12: false } as const;
const full = new Intl.DateTimeFormat(lang, time), withYear = new Intl.DateTimeFormat(lang, { year: "numeric", ...time });
const day = new Intl.DateTimeFormat(lang, { year: "numeric", month: "2-digit", day: "2-digit" });

/** 不是今年的才寫年份。 */
export function formatTime(iso?: string) {
  if (!iso) return "";
  const at = new Date(iso);
  return (at.getFullYear() === new Date().getFullYear() ? full : withYear).format(at);
}
export const formatDay = (iso?: string) => (iso ? day.format(new Date(iso)) : "");
export function timeAgo(iso: string) {
  const min = Math.floor((Date.now() - new Date(iso).getTime()) / 60000);
  if (min < 1) return tr("剛剛");
  if (min < 60) return tr("{0} 分鐘前", min);
  if (min < 1440) return tr("{0} 小時前", Math.floor(min / 60));
  return min < 10080 ? tr("{0} 天前", Math.floor(min / 1440)) : formatDay(iso);
}
export const formatSize = (n: number) => (n < 1024 ? `${n} B` : n < 1048576 ? `${Math.round(n / 1024)} KB` : `${(n / 1048576).toFixed(1)} MB`);

export const STATUS_NAMES: Record<CaseStatus, string> = { draft: tr("草稿"), running: tr("進行中"), completed: tr("已結案"), stuck: tr("卡住"), withdrawn: tr("已撤回"), returned: tr("退回修改") };
export const WEEK = [tr("日"), tr("一"), tr("二"), tr("三"), tr("四"), tr("五"), tr("六")];
export const ACTION_NAMES: Record<number, string> = { 1: tr("通知"), 2: tr("訊息"), 3: tr("指派") };

/** 輸入框的文字 → 數字；空白或看不懂是 undefined。 */
export const toNumber = (s: string) => (s.trim() === "" || !Number.isFinite(Number(s)) ? undefined : Number(s));
