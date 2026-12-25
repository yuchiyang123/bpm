import { tr } from "~/utils/tr";
import type { ConditionGroup, ConditionLeaf } from "~/types/bpm";

// 只用在表單的「條件顯示」與畫面說明；流程往哪走一律由後端引擎決定。規則和後端 Conditions.cs 相同。
const leafPasses = (l: ConditionLeaf, actual: string) => {
  switch (l.op) {
    case "=": return actual === l.value;
    case "!=": return actual !== l.value;
    case ">": return Number(actual) > Number(l.value);
    case ">=": return Number(actual) >= Number(l.value);
    case "<": return Number(actual) < Number(l.value);
    case "<=": return Number(actual) <= Number(l.value);
    default: return false;
  }
};

export function evaluateCondition(group: ConditionGroup | null | undefined, get: (field: string) => string): boolean {
  if (!group) return true;
  const all = [...(group.leaves ?? []).map((l) => leafPasses(l, get(l.field))), ...(group.groups ?? []).map((g) => evaluateCondition(g, get))];
  if (all.length === 0) return true;
  return group.operator === "AND" ? all.every(Boolean) : all.some(Boolean);
}

const symbols: Record<string, string> = { "!=": "≠", ">=": "≥", "<=": "≤" };

export function describeCondition(group?: ConditionGroup | null): string {
  if (!group) return tr("無條件");
  const parts = [
    ...(group.leaves ?? []).map((l) => `${l.field} ${symbols[l.op] ?? l.op} ${l.value || tr("（空白）")}`),
    ...(group.groups ?? []).map((g) => ((g.leaves?.length ?? 0) + (g.groups?.length ?? 0) > 1 ? tr("（{0}）", describeCondition(g)) : describeCondition(g))),
  ];
  return parts.length ? parts.join(group.operator === "AND" ? tr(" 且 ") : tr(" 或 ")) : tr("無條件");
}
