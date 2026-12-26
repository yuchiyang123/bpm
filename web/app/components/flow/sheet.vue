<template>
  <div>
    <div class="sheet-bar">
      <div class="seg" role="group" :aria-label="tr('流程圖')">
        <button type="button" class="tool" :aria-pressed="!whole" @click="show(false)">{{ tr("走過的路") }}</button>
        <button type="button" class="tool" :aria-pressed="whole" @click="show(true)">{{ tr("整張流程") }}</button>
      </div>
      <div class="flex">
        <button v-if="here" type="button" class="tool" @click="goHere">{{ tr("目前位置") }}</button>
        <button type="button" class="tool" :aria-label="tr('縮小')" :disabled="zoom <= 0.5" @click="picked = Math.max(0.5, zoom - 0.2)">－</button>
        <button type="button" class="tool" :aria-label="tr('放大')" :disabled="zoom >= 1.6" @click="picked = Math.min(1.6, zoom + 0.2)">＋</button>
      </div>
    </div>
    <div ref="frame" class="sheet-frame" :class="{ 'is-wide': box.w * zoom > width + 1 }" tabindex="0" role="region" :aria-label="tr('流程圖')">
      <div v-if="width" class="sheet-paper" :style="{ width: `${box.w * zoom}px`, height: `${box.h * zoom}px` }">
        <FlowMap :key="String(whole)" :flow="shown" :states="states" :taken="whole ? taken : shown.edges.map((_, i) => i)" :subs="subs" :view="{ x: -box.x * zoom, y: -box.y * zoom, zoom }" />
      </div>
    </div>
  </div>
</template>

<script setup lang="ts">
// 案件的流程圖：照原本大小畫，圖多長頁面就多長，用捲的看，不縮到看不見
import type { FlowSnapshot, NodeState } from "~/types/bpm";
const props = defineProps<{ flow: FlowSnapshot; states: Record<string, NodeState>; taken: number[]; subs: Record<string, string> }>();
const frame = useTemplateRef("frame");
const { width } = useElementSize(frame);
const whole = ref(false);
const picked = ref<number | null>(null);
const shown = computed(() => (whole.value ? props.flow : walkedOnly(props.flow, props.states, props.taken)));
const here = computed(() => Object.values(props.states).some((s) => s === "waiting" || s === "stuck"));

const box = computed(() => {
  const xs = shown.value.nodes.map((n) => n.positionX), ys = shown.value.nodes.map((n) => n.positionY);
  const [x, y] = [Math.min(...xs) - 60, Math.min(...ys) - 24];
  return { x, y, w: Math.max(...xs) + 160 + 60 - x, h: Math.max(...ys) + 80 + 24 - y };
});
// 放得下就用原本大小；放不下最多縮到 0.75，字還看得清楚，其餘左右捲
const zoom = computed(() => picked.value ?? Math.min(1, Math.max(0.75, width.value / box.value.w)));
function show(all: boolean) { whole.value = all; picked.value = null; }
// 圖比畫面寬時，一打開先對準最上面那一關
watch([whole, () => width.value > 0], async () => {
  await nextTick();
  const top = shown.value.nodes.reduce((a, b) => (b.positionY < a.positionY ? b : a));
  frame.value?.scrollTo({ left: (top.positionX + 80 - box.value.x) * zoom.value - width.value / 2, top: 0 });
}, { flush: "post" });
const goHere = () => frame.value?.querySelector(".node.is-waiting, .node.is-stuck")?.scrollIntoView({ block: "center", inline: "center", behavior: "smooth" });
</script>

<style scoped>
.sheet-bar { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 0.5rem; }
.sheet-frame { margin-top: 0.75rem; overflow-x: auto; border: 1px solid var(--ui-border); border-radius: var(--ui-radius); }
/* 要左右捲的時候固定高度，捲軸才會一直在畫面裡 */
.sheet-frame.is-wide { max-height: calc(100svh - 5rem); overflow-y: auto; }
.sheet-paper { margin-inline: auto; }
</style>
