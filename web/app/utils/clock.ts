import { tr } from "~/utils/tr";
import type { LeaveUnit } from "~/types/bpm";

/** 班別的時間存成當天零點起的分鐘數。 */
export const toClock = (m?: number | null) => (m == null ? "" : `${String(Math.floor(m / 60)).padStart(2, "0")}:${String(m % 60).padStart(2, "0")}`);
export const fromClock = (s: string) => (/^\d{2}:\d{2}$/.test(s) ? Number(s.slice(0, 2)) * 60 + Number(s.slice(3)) : null);
export const LEAVE_UNITS: Record<LeaveUnit, string> = { day: tr("一天"), halfDay: tr("半天"), hour: tr("一小時"), halfHour: tr("半小時") };
