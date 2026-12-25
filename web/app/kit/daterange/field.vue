<template>
  <div class="range">
    <input :value="range.start ?? ''" class="input" type="date" :aria-label="tr('開始日期')" :max="range.end ?? c.rules?.maxDate" :min="c.rules?.minDate" v-bind="aria" @input="set('start', $event)">
    <span aria-hidden="true">{{ tr("到") }}</span>
    <input :value="range.end ?? ''" class="input" type="date" :aria-label="tr('結束日期')" :min="range.start ?? c.rules?.minDate" :max="c.rules?.maxDate" v-bind="aria" @input="set('end', $event)">
  </div>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
import type { RangeValue } from "../define";
defineProps<{ c: FormComponent; uid: string; aria: Record<string, unknown> }>();
const model = defineModel<unknown>();
const range = computed(() => (model.value ?? {}) as RangeValue);
const set = (k: "start" | "end", e: Event) => (model.value = { start: null, end: null, ...range.value, [k]: (e.target as HTMLInputElement).value || null });
</script>

<style scoped>
.range { display: grid; grid-template-columns: 1fr auto 1fr; align-items: center; gap: 0.5rem; }
@container (max-width: 24rem) { .range { grid-template-columns: 1fr; } }
</style>
