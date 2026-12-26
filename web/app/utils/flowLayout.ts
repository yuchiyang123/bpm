import type { ElkExtendedEdge, ElkNode } from "elkjs/lib/elk-api";
import type { FlowEdge, FlowNode } from "~/types/bpm";
import { END, START, walkOrder } from "~/utils/flow";

/** 流程圖怎麼排、線怎麼走，全部由 ELK 算：由上往下分層，線走直角、繞開關卡，往回的線走旁邊。流程裡存的座標不用。 */
export type Point = { x: number; y: number };
export type FlowLayout = { nodes: Record<string, Point & { height: number }>; lines: Point[][]; width: number; height: number };

export const NODE_WIDTH = 168;
const TEXT_WIDTH = NODE_WIDTH - 24;

/** 關卡名稱會折成幾行，高度要先知道才排得準。 */
export function nodeHeight(name: string) {
  const width = [...name].reduce((w, c) => w + (c.codePointAt(0)! < 0x2e80 ? 8.6 : 15.2), 0);
  return 34 + Math.max(1, Math.ceil(width / TEXT_WIDTH)) * 21;
}

let engine: Promise<{ layout: (g: ElkNode) => Promise<ElkNode> }> | undefined;
// 1.6 MB，打開流程圖才載入
const elk = () => (engine ??= import("elkjs/lib/elk.bundled.js").then((m) => new m.default()));

export async function layoutFlow(flow: { nodes: FlowNode[]; edges: FlowEdge[] }): Promise<FlowLayout> {
  const known = new Set(flow.nodes.map((n) => n.id));
  // 兩端不存在的連線不能給它排。先後順序自己決定：照這個順序走回頭的線，才會被當成往回
  const edges = flow.edges.filter((e) => known.has(e.sourceNodeId) && known.has(e.targetNodeId));
  const rank = new Map(walkOrder({ nodes: flow.nodes, edges }).order.map((id, i) => [id, i]));
  const nodes = flow.nodes.toSorted((a, b) => Number(a.type === END) - Number(b.type === END) || rank.get(a.id)! - rank.get(b.id)!);
  const port = (id: string, side: "NORTH" | "SOUTH") => ({ id, width: 0, height: 0, layoutOptions: { "elk.port.side": side } });
  const graph: ElkNode = {
    id: "root",
    layoutOptions: {
      "elk.algorithm": "layered",
      "elk.direction": "DOWN",
      "elk.edgeRouting": "ORTHOGONAL",
      "elk.layered.cycleBreaking.strategy": "MODEL_ORDER",
      "elk.layered.considerModelOrder.strategy": "PREFER_EDGES",
      "elk.layered.nodePlacement.strategy": "NETWORK_SIMPLEX",
      "elk.layered.thoroughness": "20",
      "elk.spacing.nodeNode": "44",
      "elk.spacing.edgeNode": "24",
      "elk.spacing.edgeEdge": "14",
      "elk.spacing.portPort": "14",
      "elk.layered.spacing.nodeNodeBetweenLayers": "56",
      "elk.layered.spacing.edgeNodeBetweenLayers": "22",
      "elk.layered.spacing.edgeEdgeBetweenLayers": "14",
    },
    children: nodes.map((n): ElkNode => ({
      id: n.id, width: NODE_WIDTH, height: nodeHeight(n.stageName),
      // 一律從上緣進、下緣出，方向才不會看錯。出去的共用一個接點，線先併著走再分開；進來的各走各的，才分得出是從哪一關來的
      ports: [port(`out:${n.id}`, "SOUTH"), ...flow.edges.flatMap((e, i) => (e.targetNodeId === n.id && known.has(e.sourceNodeId) ? [port(`in:${i}`, "NORTH")] : []))],
      layoutOptions: {
        "elk.portConstraints": "FIXED_SIDE",
        ...(n.type === START ? { "elk.layered.layering.layerConstraint": "FIRST" } : n.type === END ? { "elk.layered.layering.layerConstraint": "LAST" } : {}),
      },
    })),
    edges: flow.edges.flatMap((e, i): ElkExtendedEdge[] => (known.has(e.sourceNodeId) && known.has(e.targetNodeId) ? [{ id: String(i), sources: [`out:${e.sourceNodeId}`], targets: [`in:${i}`] }] : [])),
  };
  const done = await (await elk()).layout(graph);
  const lines: Point[][] = flow.edges.map(() => []);
  for (const e of done.edges ?? []) {
    const s = (e as ElkExtendedEdge).sections?.[0];
    if (s) lines[Number(e.id)] = [s.startPoint, ...(s.bendPoints ?? []), s.endPoint].map(({ x, y }) => ({ x, y }));
  }
  return {
    nodes: Object.fromEntries(done.children!.map((n) => [n.id, { x: n.x!, y: n.y!, height: n.height! }])),
    lines, width: done.width ?? 0, height: done.height ?? 0,
  };
}

/** 折線畫成 SVG 路徑，轉角稍微修圓。 */
export function linePath(points: Point[], radius = 8) {
  return points.map((p, i) => {
    const a = points[i - 1], b = points[i + 1];
    if (!a) return `M${p.x},${p.y}`;
    if (!b) return `L${p.x},${p.y}`;
    const back = Math.hypot(a.x - p.x, a.y - p.y), on = Math.hypot(b.x - p.x, b.y - p.y);
    const r = Math.min(radius, back / 2, on / 2);
    if (!r) return "";
    const at = (q: Point, d: number) => `${p.x + ((q.x - p.x) / d) * r},${p.y + ((q.y - p.y) / d) * r}`;
    return `L${at(a, back)}Q${p.x},${p.y} ${at(b, on)}`;
  }).join("");
}

/** 最長那一段的中間，放條件文字用。 */
export function lineMiddle(points: Point[]): Point {
  let best: Point = points[0] ?? { x: 0, y: 0 }, long = -1;
  for (let i = 1; i < points.length; i++) {
    const [a, b] = [points[i - 1]!, points[i]!];
    const d = Math.hypot(a.x - b.x, a.y - b.y);
    if (d > long) [long, best] = [d, { x: (a.x + b.x) / 2, y: (a.y + b.y) / 2 }];
  }
  return best;
}
