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
  const [start, end] = [only(flow, START), only(flow, END)];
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
        ...(n.type === START ? { "elk.layered.layering.layerConstraint": n.id === start ? "FIRST_SEPARATE" : "FIRST" } : n.type === END ? { "elk.layered.layering.layerConstraint": n.id === end ? "LAST_SEPARATE" : "LAST" } : {}),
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
  return centerEnds(flow, Object.fromEntries(done.children!.map((n) => [n.id, { x: n.x!, y: n.y!, height: n.height! }])), lines, start, end);
}

/** 只有一個、而且沒有線走回開始（或從結束走出去）的，才能自己佔一層、固定在中間。 */
function only(flow: { nodes: FlowNode[]; edges: FlowEdge[] }, type: number) {
  const all = flow.nodes.filter((n) => n.type === type);
  return all.length === 1 && !flow.edges.some((e) => (type === START ? e.targetNodeId : e.sourceNodeId) === all[0]!.id) ? all[0]!.id : undefined;
}

const LANE = 14, NEAR = 24, MARGIN = 12;

/**
 * 開始和結束固定在整張圖的正中間、上下對齊。ELK 只會把它們放在線最短的地方，每張圖都不一樣。
 * 它們各自佔一層，所以只要重畫接到它們的那一段；用另外留的空間走，不會壓到別的線。
 */
function centerEnds(flow: { edges: FlowEdge[] }, nodes: FlowLayout["nodes"], lines: Point[][], start?: string, end?: string): FlowLayout {
  const middle = (id: string) => nodes[id]!.x + NODE_WIDTH / 2;
  const others = Object.entries(nodes).filter(([id]) => id !== start && id !== end).map(([, n]) => n);
  const top = Math.min(...others.map((n) => n.y)), bottom = Math.max(...others.map((n) => n.y + n.height));
  const across = [...(others.length ? others : Object.values(nodes)).flatMap((n) => [n.x, n.x + NODE_WIDTH]), ...lines.flat().map((p) => p.x)];
  const left = Math.min(...across), right = Math.max(...across);
  // 本來就差不多在中間的不硬拉，免得直直的流程多出小轉彎
  const center = (left + right) / 2;
  const near = [start, end].flatMap((id) => (id ? [middle(id)] : [])).toSorted((a, b) => Math.abs(a - center) - Math.abs(b - center))[0];
  const axis = near !== undefined && Math.abs(near - center) <= Math.max(60, (right - left) * 0.12) ? near : center;

  if (start) {
    const mine = flow.edges.flatMap((e, i) => (e.sourceNodeId === start && lines[i]!.length ? [i] : []));
    const rest = new Map(mine.map((i) => {
      const p = lines[i]!, turns = p.length > 3 && p[1]!.y < top;
      return [i, { x: turns ? p[2]!.x : p[0]!.x, points: p.slice(turns ? 3 : 1) }];
    }));
    const ceiling = Math.min(top, ...lines.flatMap((p, i) => (rest.get(i)?.points ?? p).map((q) => q.y)));
    const bus = ceiling - NEAR, foot = bus - NEAR;
    const n = nodes[start]!;
    nodes[start] = { ...n, x: axis - NODE_WIDTH / 2, y: foot - n.height };
    for (const [i, { x, points }] of rest) lines[i] = [{ x: axis, y: foot }, ...(Math.abs(x - axis) < 0.5 ? [] : [{ x: axis, y: bus }, { x, y: bus }]), ...points];
  }
  if (end) {
    const mine = flow.edges.flatMap((e, i) => {
      const p = lines[i]!;
      if (e.targetNodeId !== end || !p.length) return [];
      const turns = p.length > 3 && p.at(-2)!.y > bottom;
      return [{ i, x: turns ? p.at(-3)!.x : p.at(-1)!.x, points: p.slice(0, turns ? -3 : -1) }];
    }).toSorted((a, b) => a.x - b.x);
    const kept = new Map(mine.map((m) => [m.i, m.points]));
    const floor = Math.max(bottom, ...lines.flatMap((p, i) => (kept.get(i) ?? p).map((q) => q.y)));
    const step = Math.min(24, (NODE_WIDTH - 56) / Math.max(1, mine.length - 1));
    const to = mine.map((m, k) => { const x = axis + (k - (mine.length - 1) / 2) * step; return { ...m, to: x, side: Math.abs(m.x - x) < 0.5 ? 0 : Math.sign(x - m.x) }; });
    // 越外側的線走越下面，才不會互相交叉
    const fromLeft = to.filter((m) => m.side > 0).toReversed(), fromRight = to.filter((m) => m.side < 0);
    const lanes = Math.max(1, fromLeft.length, fromRight.length);
    const head = floor + NEAR + (lanes - 1) * LANE + NEAR;
    nodes[end] = { ...nodes[end]!, x: axis - NODE_WIDTH / 2, y: head };
    for (const m of to) {
      const y = floor + NEAR + (m.side > 0 ? fromLeft : fromRight).indexOf(m) * LANE;
      lines[m.i] = [...m.points, ...(m.side ? [{ x: m.x, y }, { x: m.to, y }] : []), { x: m.to, y: head }];
    }
  }

  // 兩邊留一樣寬，中線就是整張圖的中間
  const all = Object.values(nodes), points = lines.flat();
  const xs = [...all.flatMap((n) => [n.x, n.x + NODE_WIDTH]), ...points.map((p) => p.x)], ys = [...all.flatMap((n) => [n.y, n.y + n.height]), ...points.map((p) => p.y)];
  if (!xs.length) return { nodes, lines, width: 0, height: 0 };
  const [x0, x1, y0, y1] = [Math.min(...xs), Math.max(...xs), Math.min(...ys), Math.max(...ys)];
  const half = start || end ? Math.max(axis - x0, x1 - axis) : (x1 - x0) / 2;
  const dx = MARGIN + half - (start || end ? axis : (x0 + x1) / 2), dy = MARGIN - y0;
  return {
    nodes: Object.fromEntries(Object.entries(nodes).map(([id, n]) => [id, { ...n, x: n.x + dx, y: n.y + dy }])),
    lines: lines.map((l) => l.map((p) => ({ x: p.x + dx, y: p.y + dy }))),
    width: (half + MARGIN) * 2, height: y1 - y0 + MARGIN * 2,
  };
}

/** 整張圖放進畫面，中線對準畫面中間。套件的 fitView 只看關卡，旁邊有繞路的線時會偏掉。 */
export function wholeView(layout: FlowLayout, box: { width: number; height: number }) {
  const zoom = Math.max(0.12, Math.min(1, (box.width - 24) / layout.width, (box.height - 24) / layout.height));
  return { x: (box.width - layout.width * zoom) / 2, y: (box.height - layout.height * zoom) / 2, zoom };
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
