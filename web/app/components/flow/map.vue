<template>
  <div class="map" :class="{ 'is-run': !!states, 'is-fixed': view }">
    <VueFlow :id="flowId" :nodes="nodes" :edges="edges" :min-zoom="0.12" :max-zoom="1.6" :nodes-draggable="false" :nodes-connectable="false" :elements-selectable="false" :zoom-on-scroll="!view" :zoom-on-pinch="!view" :pan-on-drag="!view" :prevent-scrolling="!view" :default-viewport="view" :zoom-on-double-click="false" @edge-click="pinned = Number($event.edge.id)" @edge-mouse-enter="hovered = Number($event.edge.id)" @edge-mouse-leave="hovered = null" @pane-click="pinned = null" @nodes-initialized="reset(0)">
      <Background v-if="!view" :gap="26" :size="1" />
      <template #node-stage="{ data }">
        <button type="button" class="node" :class="[`is-${data.state ?? 'none'}`, { 'is-focus': focus?.includes(data.id), 'is-dim': focus?.length && !focus.includes(data.id), 'is-edge': data.type !== 1 }]" @click="emit('pick', data.id)">
          <Handle type="target" :position="Position.Top" /><Handle type="source" :position="Position.Bottom" />
          <span class="node-name">{{ data.name }}</span>
          <span v-if="data.sub" class="node-sub">{{ data.sub }}</span>
        </button>
      </template>
    </VueFlow>
    <div v-if="!view" class="map-tools">
      <button type="button" class="tool" :aria-label="tr('放大')" @click="zoomIn({ duration: 200 })">＋</button>
      <button type="button" class="tool" :aria-label="tr('縮小')" @click="zoomOut({ duration: 200 })">－</button>
      <button type="button" class="tool" @click="fitView({ duration: 400, padding: 0.08 })">{{ tr("全圖") }}</button>
      <button v-if="states" type="button" class="tool" @click="reset(400)">{{ route ? tr("這條路線") : tr("目前位置") }}</button>
    </div>
    <ul v-if="states && !view" class="legend" aria-hidden="true">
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

const props = defineProps<{
  flow: FlowSnapshot; states?: Record<string, NodeState>; taken?: number[]; subs?: Record<string, string>; focus?: string[]; view?: { x: number; y: number; zoom: number }; route?: string[];
}>();
const emit = defineEmits<{ pick: [id: string] }>();
const flowId = `map-${useId()}`;
const { fitView, zoomIn, zoomOut, setCenter, setViewport } = useVueFlow(flowId);
const hovered = ref<number | null>(null);
const pinned = ref<number | null>(null);

const nodes = computed(() => props.flow.nodes.map((n) => ({
  id: n.id, type: "stage", position: { x: n.positionX, y: n.positionY },
  data: { id: n.id, name: n.stageName, type: n.type, state: props.states?.[n.id], sub: props.subs?.[n.id] },
})));
const edges = computed(() => {
  const taken = new Set(props.taken);
  return props.flow.edges.map((e, i) => {
    const on = taken.has(i);
    const color = on ? "var(--ui-text-highlighted)" : "var(--ui-border-accented)";
    return {
      id: String(i), source: e.sourceNodeId, target: e.targetNodeId, class: on ? "is-taken" : "", zIndex: on ? 1 : 0,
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

// view：外面決定位置和大小，自己不縮放也不拖曳
watch(() => props.view, (v) => { if (v) setViewport(v); });

/** 有進行中的關卡就對準它，不然看全圖。 */
function reset(duration: number) {
  if (props.view) return void setViewport(props.view);
  const here = Object.entries(props.states ?? {}).filter(([, s]) => s === "waiting" || s === "stuck").map(([id]) => id);
  if (props.route) return void fit(props.route);
  fitView({ duration, padding: here.length ? 0.6 : 0.08, nodes: here.length ? here : undefined, maxZoom: 1 });
}
function center(id: string) {
  const n = props.flow.nodes.find((x) => x.id === id);
  if (n) setCenter(n.positionX + 80, n.positionY + 25, { zoom: 0.9, duration: 350 });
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
.map .vue-flow__edge-interaction { stroke-width: 18; cursor: pointer; }
.map .vue-flow__handle { opacity: 0; pointer-events: none; }
.map .node { display: flex; flex-direction: column; align-items: center; justify-content: center; width: 10rem; min-height: 3.25rem; padding: 0.4rem 0.6rem; border: 1px solid var(--ui-border-accented); border-radius: 8px; background: var(--ui-bg-elevated); color: var(--ui-text-highlighted); line-height: 1.35; cursor: pointer; }
.map .node-name { font-size: 0.9375rem; font-weight: 600; }
.map .node-sub { font-size: 0.75rem; color: var(--ui-text-muted); }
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
.map.is-fixed { min-height: 0; }
.map.is-fixed .node { cursor: default; }
.map.is-fixed .map-caption { position: fixed; inset: auto auto 1rem 50%; z-index: 20; max-width: calc(100vw - 2rem); transform: translateX(-50%); }
@media (max-width: 640px) { .map.is-run .map-caption { bottom: 4rem; } }
</style>
