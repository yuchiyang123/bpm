import { tr } from "~/utils/tr";
import type { TableColumn } from "~/types/bpm";
import { formatNumber } from "../define";

export const isNumberColumn = (col: TableColumn) => col.type === "number" || col.type === "currency";
export const cellText = (col: TableColumn, v: unknown) => (col.type === "checkbox" ? (v ? tr("是") : tr("否")) : isNumberColumn(col) ? formatNumber(v) : String(v ?? ""));
export const sumColumn = (rows: unknown, key: string) =>
  Array.isArray(rows) ? Math.round(rows.reduce((n, r) => n + (Number(r?.[key]) || 0), 0) * 1e6) / 1e6 : 0;
