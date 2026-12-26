import type { FlowEdge, FlowNode } from "~/types/bpm";
import { layoutFlow, type FlowLayout } from "~/utils/flowLayout";

/** 流程的關卡或連線變了就重新排。排好之前留著上一張，不會閃一下空白。 */
export function useFlowLayout(flow: () => { nodes: FlowNode[]; edges: FlowEdge[] }) {
  const layout = shallowRef<(FlowLayout & { flow: { nodes: FlowNode[]; edges: FlowEdge[] } }) | null>(null);
  const shape = computed(() => JSON.stringify([flow().nodes.map((n) => [n.id, n.type, n.stageName]), flow().edges.map((e) => [e.sourceNodeId, e.targetNodeId])]));
  let ticket = 0;
  watch(shape, async () => {
    const mine = ++ticket;
    const now = { nodes: [...flow().nodes], edges: [...flow().edges] };
    const done = await layoutFlow(now);
    if (mine === ticket) layout.value = { ...done, flow: now };
  }, { immediate: true });
  return layout;
}
