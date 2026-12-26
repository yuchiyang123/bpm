<template>
  <div>
    <div v-if="!none" class="seg" role="group" :aria-label="tr('流程圖')">
      <button type="button" class="tool" :aria-pressed="!whole" @click="picked = false">{{ plan ? tr("會走的路") : tr("走過的路") }}</button>
      <button type="button" class="tool" :aria-pressed="whole" @click="picked = true">{{ tr("整張流程") }}</button>
    </div>
    <div class="sheet-frame">
      <FlowMap :key="String(whole)" roam :flow="shown" :states="plan ? undefined : states" :taken="whole ? taken : shown.edges.map((_, i) => i)" :subs="subs" />
    </div>
  </div>
</template>

<script setup lang="ts">
import type { FlowSnapshot, NodeState } from "~/types/bpm";
const props = defineProps<{ flow: FlowSnapshot; states: Record<string, NodeState>; taken: number[]; subs: Record<string, string>; plan?: boolean }>();
// 退回給申請人之後還沒有走到任何一關，直接看整張
const none = computed(() => !Object.keys(props.states).length);
const picked = ref(false);
const whole = computed(() => none.value || picked.value);
const shown = computed(() => (whole.value ? props.flow : walkedOnly(props.flow, props.states, props.taken)));
</script>

<style scoped>
.sheet-frame { height: calc(100svh - 21rem); min-height: 28rem; margin-top: 0.75rem; border: 1px solid var(--ui-border); border-radius: var(--ui-radius); overflow: hidden; }
</style>
