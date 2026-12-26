<template>
  <div class="map" :class="{ 'is-run': !!states, 'is-roam': roam }">
    <VueFlow v-if="layout" :id="flowId" :nodes="nodes" :edges="edges" :min-zoom="0.12" :max-zoom="1.6" :nodes-draggable="false" :nodes-connectable="false" :elements-selectable="false" :zoom-on-scroll="!roam" :pan-on-scroll="roam" :translate-extent="extent" :zoom-on-double-click="false" @edge-click="pinned = Number($event.edge.id)" @edge-mouse-enter="hovered = Number($event.edge.id)" @edge-mouse-leave="hovered = null" @pane-click="pinned = null" @nodes-initialized="reset(0)">
      <Background :gap="26" :size="1" />
      <template #node-stage="{ data }">
        <button type="button" class="node" :style="{ height: `${data.height}px` }" :title="data.sub || undefined" :class="[`is-${data.state ?? 'none'}`, { 'is-focus': focus?.includes(data.id), 'is-dim': focus?.length && !focus.includes(data.id), 'is-edge': data.type !== 1 }]" @mouseenter="at = data.id" @mouseleave="at = null" @focus="at = data.id" @blur="at = null" @click="emit('pick', data.id)">
          <Handle type="target" :position="Position.Top" /><Handle type="source" :position="Position.Bottom" />
          <span class="node-name">{{ data.name }}</span>
          <span v-if="data.sub" class="node-sub">{{ data.sub }}</span>
        </button>
      </template>
      <template #edge-line="line"><FlowLine :id="line.id" :marker-end="line.markerEnd" :data="line.data" /></template>
    </VueFlow>
    <div class="map-tools">
      <button type="button" class="tool" :aria-label="tr('放大')" @click="zoomIn({ duration: 200 })">＋</button>
      <button type="button" class="tool" :aria-label="tr('縮小')" @click="zoomOut({ duration: 200 })">－</button>
      <button type="button" class="tool" @click="showAll(400)">{{ tr("全圖") }}</button>
      <button v-if="states && (route || here.length)" type="button" class="tool" @click="reset(400)">{{ route ? tr("這條路線") : tr("目前位置") }}</button>
    </div>
    <ul v-if="states" class="legend" aria-hidden="true">
      <li class="is-done">{{ tr("走過") }}</li><li class="is-waiting">{{ tr("停在這裡") }}</li><li class="is-joining">{{ tr("等其他分支") }}</li><li class="is-stuck">{{ tr("卡住") }}</li><li class="is-none">{{ tr("未走到") }}</li>
    </ul>
    <p v-if="caption" class="map-caption" role="status">{{ caption }}</p>
  </div>
</template>

<script setup lang="ts">
import { Handle, MarkerType, Position, VueFlow, useVueFlow } from "@vue-flow/core";
import { Background } from "@vue-flow/background";
import "@vue-flow/core/dist/style.css";
import type { FlowSnapshot, NodeState } from "~/types/bpm";
import { NODE_WIDTH, wholeView } from "~/utils/flowLayout";

const props = defineProps<{
  flow: FlowSnapshot; states?: Record<string, NodeState>; taken?: number[]; subs?: Record<string, string>; focus?: string[]; roam?: boolean; route?: string[];
}>();
const emit = defineEmits<{ pick: [id: string] }>();
const flowId = `map-${useId()}`;
const { fitView, zoomIn, zoomOut, setCenter, setViewport, dimensions } = useVueFlow(flowId);
const hovered = ref<number | null>(null);
const pinned = ref<number | null>(null);
/** 指著的關卡：和它有關的線都標出來。 */
const at = ref<string | null>(null);

const layout = useFlowLayout(() => props.flow);
const placed = computed(() => props.flow.nodes.flatMap((n) => { const at = layout.value?.nodes[n.id]; return at ? [{ ...n, ...at }] : []; }));
const nodes = computed(() => placed.value.map((n) => ({
  id: n.id, type: "stage", position: { x: n.x, y: n.y },
  data: { id: n.id, name: n.stageName, type: n.type, height: n.height, state: props.states?.[n.id], sub: props.subs?.[n.id] },
})));
const edges = computed(() => {
  const taken = new Set(props.taken);
  return props.flow.edges.flatMap((e, i) => {
    const points = layout.value?.lines[i];
    if (!points?.length) return [];
    const on = taken.has(i), lit = at.value ? at.value === e.sourceNodeId || at.value === e.targetNodeId : i === (hovered.value ?? pinned.value);
    const color = lit ? "var(--ui-primary)" : on ? "var(--ui-text-highlighted)" : "var(--ui-border-accented)";
    return {
      id: String(i), type: "line", data: { points }, source: e.sourceNodeId, target: e.targetNodeId, class: [on ? "is-taken" : "", lit ? "is-lit" : ""].join(" "), zIndex: lit ? 2 : on ? 1 : 0,
      markerEnd: { type: MarkerType.ArrowClosed, color, width: 16, height: 16 },
      ariaLabel: tr("{0}到{1}：{2}", name(e.sourceNodeId), name(e.targetNodeId), describeCondition(e.condition)),
    };
  });
});
const name = (id: string) => props.flow.nodes.find((n) => n.id === id)?.stageName ?? id;
const caption = computed(() => {
  const e = props.flow.edges[hovered.value ?? pinned.value ?? -1];
  return e ? tr("{0}：{1}", `${name(e.sourceNodeId)} → ${name(e.targetNodeId)}`, describeCondition(e.condition)) : "";
});

const here = computed(() => Object.entries(props.states ?? {}).filter(([, s]) => s === "waiting" || s === "stuck").map(([id]) => id));
// 拖曳有範圍，圖不會被拉到找不到
const extent = computed<[[number, number], [number, number]] | undefined>(() => {
  if (!props.roam) return undefined;
  return [[-600, -400], [(layout.value?.width ?? 0) + 600, (layout.value?.height ?? 0) + 400]];
});

/** 有進行中的關卡就對準它，不然看全圖。 */
function reset(duration: number) {
  if (props.roam) {
    // 照看得清楚的大小打開：停著的關卡放中間，不然從最上面開始，其餘用拖的看。畫面窄的時候往下讓開右上角的按鈕
    const at = placed.value.find((n) => here.value.includes(n.id)) ?? placed.value.reduce((a, b) => (b.y < a.y ? b : a));
    const { width, height } = dimensions.value;
    const whole = layout.value!.width; // 放得下整張的寬度就整張置中
    return void setViewport({ x: width / 2 - (whole + 48 < width ? whole / 2 : at.x + NODE_WIDTH / 2), y: here.value.length ? height / 2 - at.y - at.height / 2 : (width < 560 ? 64 : 24) - at.y, zoom: 1 }, { duration });
  }
  if (props.route) return void fit(props.route);
  if (here.value.length) return void fitView({ duration, padding: 0.6, nodes: here.value, maxZoom: 1 });
  showAll(duration);
}
const showAll = (duration: number) => { if (layout.value) setViewport(wholeView(layout.value, dimensions.value), { duration }); };
function center(id: string) {
  const n = placed.value.find((x) => x.id === id);
  if (n) setCenter(n.x + NODE_WIDTH / 2, n.y + n.height / 2, { zoom: 0.9, duration: 350 });
}
const fit = (ids: string[]) => fitView({ nodes: ids, duration: 350, padding: 0.12, maxZoom: 1 });
defineExpose({ center, reset, fit });
</script>

<style>
.map { position: relative; display: flex; flex-direction: column; width: 100%; height: 100%; min-height: 20rem; overflow: hidden; background: var(--ui-bg); }
.map .vue-flow { flex: 1; min-height: 0; }
.map .vue-flow__background circle { fill: var(--ui-border); }
.map .vue-flow__edge-path { stroke: var(--ui-border-accented); stroke-width: 1.5; }
.map .vue-flow__edge.is-taken .vue-flow__edge-path { stroke: var(--ui-text-highlighted); stroke-width: 2.25; }
.map .vue-flow__edge.is-lit .vue-flow__edge-path { stroke: var(--ui-primary); stroke-width: 2.25; }
.map .vue-flow__edge-interaction { stroke-width: 18; cursor: pointer; }
.map .vue-flow__handle { opacity: 0; pointer-events: none; }
.map .node { display: flex; flex-direction: column; align-items: center; justify-content: center; width: 168px; padding: 0 0.6rem; border: 1px solid var(--ui-border-accented); border-radius: 8px; background: var(--ui-bg-elevated); color: var(--ui-text-highlighted); line-height: 1.35; cursor: pointer; }
.map .node-name { max-width: 100%; overflow-wrap: anywhere; font-size: 0.9375rem; font-weight: 600; }
.map .node-sub { max-width: 100%; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; font-size: 0.75rem; color: var(--ui-text-muted); }
.map .node.is-edge { border-radius: 999px; }
.map .node.is-dim { opacity: 0.35; }
.map .node.is-focus { border-color: var(--ui-primary); box-shadow: 0 0 0 2px var(--ui-primary); }
.map.is-run .node.is-none { border-style: dashed; background: transparent; color: var(--ui-text-muted); }
.map .node.is-done { background: var(--ui-bg-accented); border-color: var(--ui-text-muted); }
.map .node.is-waiting { border: 2px solid var(--ui-primary); }
.map .node.is-joining { border: 2px dashed var(--ui-text-highlighted); }
.map .node.is-stuck { border: 2px solid var(--ui-error); color: var(--ui-error); }
.map-tools { position: absolute; top: 0.6rem; right: 0.6rem; display: flex; border: 1px solid var(--ui-border); border-radius: 8px; background: var(--ui-bg-elevated); }
.map .legend { display: flex; flex-wrap: wrap; gap: 0.2rem 1rem; padding: 0.5rem 0.75rem; border-top: 1px solid var(--ui-border); font-size: 0.75rem; color: var(--ui-text-muted); }
.map .legend li { display: flex; align-items: center; gap: 0.4rem; }
.map .legend li::before { content: ""; width: 0.9rem; height: 0.6rem; border: 1px solid var(--ui-border-accented); border-radius: 2px; background: var(--ui-bg-elevated); }
.map .legend .is-done::before { background: var(--ui-bg-accented); border-color: var(--ui-text-muted); }
.map .legend .is-waiting::before { border: 2px solid var(--ui-primary); }
.map .legend .is-joining::before { border: 1.5px dashed var(--ui-text-highlighted); }
.map .legend .is-stuck::before { border: 2px solid var(--ui-error); }
.map .legend .is-none::before { border-style: dashed; background: none; }
.map-caption { position: absolute; inset: auto 0.6rem 0.6rem; padding: 0.5rem 0.75rem; border: 1px solid var(--ui-border); border-radius: 8px; background: var(--ui-bg-elevated); font-size: 0.875rem; line-height: 1.5; pointer-events: none; }
.map.is-run .map-caption { bottom: 2.75rem; }
.map.is-roam .node { cursor: grab; }
@media (max-width: 640px) { .map.is-run .map-caption { bottom: 4rem; } }
</style>
