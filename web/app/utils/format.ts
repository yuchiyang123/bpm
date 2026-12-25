import type { CaseStatus } from "~/types/bpm";

const full = new Intl.DateTimeFormat("zh-TW", { month: "numeric", day: "numeric", hour: "2-digit", minute: "2-digit", hour12: false });
const day = new Intl.DateTimeFormat("zh-TW", { year: "numeric", month: "2-digit", day: "2-digit" });

export const formatTime = (iso?: string) => (iso ? full.format(new Date(iso)) : "");
export const formatDay = (iso?: string) => (iso ? day.format(new Date(iso)) : "");
export function timeAgo(iso: string) {
  const min = Math.floor((Date.now() - new Date(iso).getTime()) / 60000);
  if (min < 1) return "剛剛";
  if (min < 60) return `${min} 分鐘前`;
  if (min < 1440) return `${Math.floor(min / 60)} 小時前`;
  return min < 10080 ? `${Math.floor(min / 1440)} 天前` : formatDay(iso);
}
export const formatSize = (n: number) => (n < 1024 ? `${n} B` : n < 1048576 ? `${Math.round(n / 1024)} KB` : `${(n / 1048576).toFixed(1)} MB`);

export const STATUS_NAMES: Record<CaseStatus, string> = { draft: "草稿", running: "進行中", completed: "已結案", stuck: "卡住", withdrawn: "已撤回" };
export const ACTION_NAMES: Record<number, string> = { 1: "通知", 2: "訊息", 3: "指派" };

/** 輸入框的文字 → 數字；空白或看不懂是 undefined。 */
export const toNumber = (s: string) => (s.trim() === "" || !Number.isFinite(Number(s)) ? undefined : Number(s));
