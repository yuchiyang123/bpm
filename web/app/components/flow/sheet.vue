<template>
  <div>
    <div class="seg" role="group" :aria-label="tr('流程圖')">
      <button type="button" class="tool" :aria-pressed="!whole" @click="whole = false">{{ tr("走過的路") }}</button>
      <button type="button" class="tool" :aria-pressed="whole" @click="whole = true">{{ tr("整張流程") }}</button>
    </div>
    <div class="sheet-frame">
      <FlowMap :key="String(whole)" roam :flow="shown" :states="states" :taken="whole ? taken : shown.edges.map((_, i) => i)" :subs="subs" />
    </div>
  </div>
</template>

<script setup lang="ts">
import type { FlowSnapshot, NodeState } from "~/types/bpm";
const props = defineProps<{ flow: FlowSnapshot; states: Record<string, NodeState>; taken: number[]; subs: Record<string, string> }>();
const whole = ref(false);
const shown = computed(() => (whole.value ? props.flow : walkedOnly(props.flow, props.states, props.taken)));
</script>

<style scoped>
.sheet-frame { height: calc(100svh - 21rem); min-height: 28rem; margin-top: 0.75rem; border: 1px solid var(--ui-border); border-radius: var(--ui-radius); overflow: hidden; }
</style>
