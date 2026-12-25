<template>
  <div class="period" :class="{ 'is-timed': timed }">
    <div class="seg" role="radiogroup" :aria-label="tr('整天或部分時間')">
      <button type="button" role="radio" class="tool" :aria-checked="!timed" @click="whole">{{ tr("整天") }}</button>
      <button type="button" role="radio" class="tool" :aria-checked="timed" @click="timed = true">{{ tr("指定時間") }}</button>
    </div>
    <div class="ends">
      <div class="end">
        <span class="note">{{ tr("從") }}</span>
        <input :value="p.start ?? ''" class="input" type="date" :aria-label="tr('開始日期')" :min="c.rules?.minDate" :max="c.rules?.maxDate" v-bind="aria" @change="start">
        <input v-if="timed" :value="p.startTime ?? ''" class="input" type="time" step="1800" :aria-label="tr('開始時間')" @change="set({ startTime: val($event) })">
      </div>
      <div class="end">
        <span class="note">{{ tr("到") }}</span>
        <input :value="p.end ?? ''" class="input" type="date" :aria-label="tr('結束日期')" :min="p.start ?? c.rules?.minDate" :max="c.rules?.maxDate" v-bind="aria" @change="set({ end: val($event) })">
        <input v-if="timed" :value="p.endTime ?? ''" class="input" type="time" step="1800" :aria-label="tr('結束時間')" @change="set({ endTime: val($event) })">
      </div>
    </div>
    <p v-if="timed" class="note">{{ tr("時間沒填的那一端，就算到上班或下班。") }}</p>
  </div>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
import type { RangeValue } from "../define";
defineProps<{ c: FormComponent; uid: string; aria: Record<string, unknown> }>();
const model = defineModel<unknown>();
const p = computed(() => (model.value ?? {}) as RangeValue);
const timed = ref(!!(p.value.startTime || p.value.endTime));
watch(p, (v) => { if (v.startTime || v.endTime) timed.value = true; });
const val = (e: Event) => (e.target as HTMLInputElement).value || null;
const set = (patch: RangeValue) => (model.value = { start: null, startTime: null, end: null, endTime: null, ...p.value, ...patch });
// 大多只請一天：選了開始就先把結束帶成同一天
const start = (e: Event) => { const v = val(e); set({ start: v, end: v && (!p.value.end || p.value.end < v) ? v : p.value.end }); };
const whole = () => { timed.value = false; if (p.value.startTime || p.value.endTime) set({ startTime: null, endTime: null }); };
</script>

<style scoped>
.period { display: grid; gap: 0.6rem; justify-items: start; }
.ends { display: grid; grid-template-columns: 1fr 1fr; gap: 0.6rem 1.25rem; width: 100%; }
.end { display: grid; grid-template-columns: auto minmax(0, 1fr); align-items: center; gap: 0.5rem; }
.is-timed .end { grid-template-columns: auto minmax(0, 1.3fr) minmax(0, 1fr); }
@container (max-width: 40rem) { .ends { grid-template-columns: 1fr; } }
@container (max-width: 24rem) { .is-timed .end { grid-template-columns: auto minmax(0, 1fr); } .is-timed .end > :nth-child(3) { grid-column: 2; } }
</style>
