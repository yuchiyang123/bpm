import type { ConditionGroup, FlowDraft, FlowEdge, FlowNode, FlowSnapshot, NodeState } from "~/types/bpm";

/** 畫流程用的純運算：加關卡、刪關卡、自動排列。不碰畫面，直接改傳進來的草稿。 */
export const START = 0;
export const STAGE = 1;
export const END = -1;
export const APPROVE = "核准";
export const REJECT = "駁回";
const NEGATIVE = new Set([REJECT, "退回", "否決", "拒絕", "不同意", "不通過", "失敗"]);
const STEP = 160;

const nodeId = () => `n${Date.now().toString(36)}${Math.random().toString(36).slice(2, 8)}`;
const node = (stageName: string, type: number, positionX: number, positionY: number): FlowNode => ({ id: nodeId(), stageName, type, positionX, positionY, rules: [] });
const link = (from: FlowNode, to: string, condition: ConditionGroup | null = null): FlowEdge => ({ sourceNodeId: from.id, targetNodeId: to, condition });
const when = (field: string, value: string): ConditionGroup => ({ operator: "AND", leaves: [{ field, op: "=", value }], groups: [] });
const notify = (message: string) => [{ sort: 0, condition: null, action: { type: 1, targetUser: 0, message } }];

/** 簽核關卡的結果欄位，名字和後端推測「由哪一關填」的規則一致。 */
export const resultField = (stage: string) => `${stage}結果`;
export const leavesOf = (g?: ConditionGroup | null): { field: string; op: string; value: string }[] => (g ? [...(g.leaves ?? []), ...(g.groups ?? []).flatMap(leavesOf)] : []);
const isNegative = (e: FlowEdge) => leavesOf(e.condition).some((l) => l.op === "=" && NEGATIVE.has(l.value));

/** 全新的流程：一關主管簽核，核准和駁回各通知一次。 */
export function newFlow(): FlowDraft {
  const [start, sign, ok, no, end] = [node("開始", START, 300, 0), node("主管簽核", STAGE, 300, 160), node("核准通知", STAGE, 120, 320), node("駁回通知", STAGE, 480, 320), node("結束", END, 300, 480)] as const;
  ok.rules = notify("申請已核准");
  no.rules = notify("申請已駁回");
  const result = resultField(sign.stageName);
  return { name: "新流程", nodes: [start, sign, ok, no, end], edges: [link(start, sign.id), link(sign, ok.id, when(result, APPROVE)), link(sign, no.id, when(result, REJECT)), link(ok, end.id), link(no, end.id)] };
}

/** 駁回時大家都走去的那一關；沒有就是結束。 */
export function rejectTarget(d: FlowDraft): string | undefined {
  const count = new Map<string, number>();
  for (const e of d.edges) if (isNegative(e)) count.set(e.targetNodeId, (count.get(e.targetNodeId) ?? 0) + 1);
  return [...count].sort((a, b) => b[1] - a[1])[0]?.[0] ?? d.nodes.find((n) => n.type === END)?.id;
}

/** 在一條連線中間加一關（edge 是連線的順序；null 代表先放著不接）。簽核關卡會一併接好核准與駁回。everyone：其他走到同一個目標的路線也先經過這一關。 */
export function addStage(d: FlowDraft, edge: number | null, name: string, sign: boolean, everyone = false): FlowNode {
  const e = edge === null ? undefined : d.edges[edge];
  const target = e && d.nodes.find((n) => n.id === e.targetNodeId);
  const source = e && d.nodes.find((n) => n.id === e.sourceNodeId);
  const added = node(name, STAGE, 300, Math.max(0, ...d.nodes.map((n) => n.positionY)) + STEP);
  if (!sign) added.rules = notify(name);
  if (e && target && source) {
    // 往下的連線：把目標和它底下的全部往下推，空出一層
    const y = target.positionY > source.positionY ? target.positionY : source.positionY + STEP;
    const others = d.edges.filter((x) => x !== e && x.targetNodeId === target.id && x.sourceNodeId !== target.id);
    if (everyone) for (const x of others) x.targetNodeId = added.id;
    // 還有別的線直接走到目標時，放在上一關正下方，才不會擋住那條線
    [added.positionX, added.positionY] = [others.length && !everyone ? source.positionX : target.positionX, y];
    for (const n of d.nodes) if (n.positionY >= y) n.positionY += STEP;
    const reject = rejectTarget(d);
    e.targetNodeId = added.id;
    if (sign) {
      const end = d.nodes.find((n) => n.type === END)?.id;
      d.edges.push(link(added, target.id, when(resultField(name), APPROVE)), link(added, (reject === target.id ? end : reject) ?? target.id, when(resultField(name), REJECT)));
    } else d.edges.push(link(added, target.id));
  }
  d.nodes.push(added);
  return added;
}

/** 刪掉一關，原本走進來的改接到它「通過」之後的那一關，流程不會斷。 */
export function removeStage(d: FlowDraft, id: string) {
  const out = d.edges.filter((e) => e.sourceNodeId === id && e.targetNodeId !== id);
  const next = (out.find((e) => !isNegative(e)) ?? out[0])?.targetNodeId;
  d.nodes = d.nodes.filter((n) => n.id !== id);
  d.edges = d.edges.filter((e) => e.sourceNodeId !== id)
    .map((e) => (e.targetNodeId === id && next ? { ...e, targetNodeId: next } : e))
    .filter((e) => e.targetNodeId !== id && e.targetNodeId !== e.sourceNodeId);
}

/** 從開始走一遍，排出先後順序；down 是往下走的連線，其餘是迴圈裡走回頭的。 */
export function walkOrder(d: { nodes: FlowNode[]; edges: FlowEdge[] }) {
  const out = Map.groupBy(d.edges, (e) => e.sourceNodeId);
  const seen = new Map<string, 1 | 2>();
  const order: string[] = [];
  const down = new Set<FlowEdge>();
  const visit = (id: string) => {
    seen.set(id, 1);
    for (const e of out.get(id) ?? []) {
      if (seen.get(e.targetNodeId) === 1) continue;
      down.add(e);
      if (!seen.has(e.targetNodeId)) visit(e.targetNodeId);
    }
    seen.set(id, 2);
    order.unshift(id);
  };
  for (const n of d.nodes.toSorted((a, b) => Number(b.type === START) - Number(a.type === START))) if (!seen.has(n.id)) visit(n.id);
  return { out, order, down };
}

/** 由上往下排：每一關放在所有上一關的下面一層，同一層照上一關的左右順序。迴圈裡往回的連線不算。 */
export function arrange(d: FlowDraft) {
  const { out, order, down } = walkOrder(d);
  const layer = new Map(order.map((id) => [id, 0]));
  for (const id of order) for (const e of out.get(id) ?? []) if (down.has(e)) layer.set(e.targetNodeId, Math.max(layer.get(e.targetNodeId)!, layer.get(id)! + 1));
  const last = Math.max(0, ...d.nodes.map((n) => layer.get(n.id)! + (n.type === END ? 0 : 1)));
  const byId = new Map(d.nodes.map((n) => [n.id, n]));
  for (const n of d.nodes) if (n.type === END && down.size) layer.set(n.id, last);
  const rows = Map.groupBy(d.nodes, (n) => layer.get(n.id)!);
  for (const at of [...rows.keys()].sort((a, b) => a - b)) {
    const parents = (n: FlowNode) => [...down].filter((e) => e.targetNodeId === n.id).map((e) => byId.get(e.sourceNodeId)!.positionX);
    const want = new Map(rows.get(at)!.map((n) => { const p = parents(n); return [n.id, p.length ? p.reduce((a, b) => a + b, 0) / p.length : n.positionX]; }));
    const row = rows.get(at)!.toSorted((a, b) => want.get(a.id)! - want.get(b.id)! || a.positionX - b.positionX);
    row.forEach((n, i) => { n.positionX = 300 + (i - (row.length - 1) / 2) * 240; n.positionY = at * STEP; });
  }
}

/** 只留這件案件走過（和正停著）的關卡與連線，重新由上往下排緊。 */
export function walkedOnly(flow: FlowSnapshot, states: Record<string, NodeState>, taken: number[]): FlowSnapshot {
  const nodes = flow.nodes.filter((n) => states[n.id]).map((n) => ({ ...n }));
  const has = new Set(nodes.map((n) => n.id));
  const edges = taken.map((i) => flow.edges[i]!).filter((e) => e && has.has(e.sourceNodeId) && has.has(e.targetNodeId));
  arrange({ name: "", nodes, edges });
  for (const n of nodes) n.positionY *= 0.65; // 沒有條件文字要放，間距可以小一點
  return { ...flow, nodes, edges };
}
