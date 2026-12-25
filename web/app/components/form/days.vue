<template>
  <div class="days">
    <p class="sum">{{ summary }}</p>
    <ol v-if="list.length <= 45" class="strip" aria-hidden="true">
      <li v-for="d in list" :key="d.date" :class="[d.minutes ? 'is-on' : 'is-off', { 'is-part': d.minutes && d.minutes < d.full }]" :title="d.name || undefined">
        <span>{{ week(d.date) }}</span><b class="t-num">{{ short(d.date) }}</b><small>{{ d.minutes ? (d.minutes < d.full ? hours(d.minutes) : "") : d.name || tr("休") }}</small>
      </li>
    </ol>
  </div>
</template>

<script setup lang="ts">
import type { DayPart } from "~/types/bpm";
const props = defineProps<{ parts: DayPart[] }>();
const list = computed(() => props.parts);
const week = (d: string) => WEEK[new Date(`${d}T00:00:00`).getDay()];
const short = (d: string) => `${Number(d.slice(5, 7))}/${Number(d.slice(8))}`;
const hours = (m: number) => tr("{0} 時", formatNumber(Math.round((m / 60) * 100) / 100));
const summary = computed(() => {
  const on = list.value.filter((d) => d.minutes);
  const named = list.value.filter((d) => !d.minutes && d.kind === "holiday");
  const off = list.value.filter((d) => !d.minutes && d.kind !== "holiday").length;
  const makeup = on.filter((d) => d.kind === "makeup");
  const out = [named.length && tr("{0} 天假日（{1}）", named.length, named.map((d) => `${short(d.date)} ${d.name}`).join(tr("、"))), off && tr("{0} 天休息日", off)].filter(Boolean);
  if (!on.length) return tr("這段時間都不用上班。");
  return tr("算 {0} 個上班日，共 {1}{2}{3}。", on.length, hours(on.reduce((n, d) => n + d.minutes, 0)), out.length ? tr("。不算：{0}", out.join(tr("、"))) : "", makeup.length ? tr("。{0} 是補班日，要算", makeup.map((d) => short(d.date)).join(tr("、"))) : "");
});
</script>

<style scoped>
.sum { font-size: 0.875rem; line-height: 1.6; color: var(--ui-text-toned); }
.strip { display: flex; flex-wrap: wrap; gap: 3px; margin-top: 0.5rem; }
.strip li { display: grid; justify-items: center; align-content: start; width: 3.4rem; min-height: 3.6rem; padding: 0.3rem 0.15rem; border: 1px solid var(--ui-border); border-radius: 6px; font-size: 0.75rem; line-height: 1.35; color: var(--ui-text-muted); text-align: center; }
.strip b { font-size: 0.875rem; font-weight: 600; }
.strip small { width: 100%; font-size: 0.6875rem; overflow: hidden; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; }
.is-on { background: var(--ui-text-highlighted); border-color: var(--ui-text-highlighted) !important; color: var(--ui-bg) !important; }
.is-part { background: var(--ui-bg-elevated); color: var(--ui-text-highlighted) !important; }
.is-off b { font-weight: 400; }
</style>
