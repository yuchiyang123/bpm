<template>
  <div class="ro-table">
    <table>
      <thead><tr><th v-for="col in c.columns" :key="col.key" :class="{ num: isNumber(col.type) }">{{ col.label }}</th></tr></thead>
      <tbody>
        <tr v-for="(r, i) in rows" :key="i"><td v-for="col in c.columns" :key="col.key" :class="{ num: isNumber(col.type) }">{{ cellText(col, r[col.key]) }}</td></tr>
      </tbody>
      <tfoot v-if="c.columns?.some((x) => x.sum)">
        <tr><td v-for="(col, i) in c.columns" :key="col.key" :class="{ num: isNumber(col.type) }">{{ col.sum ? formatNumber(sumColumn(rows, col.key)) : i === 0 ? tr("合計") : "" }}</td></tr>
      </tfoot>
    </table>
  </div>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
const props = defineProps<{ c: FormComponent; value: unknown }>();
const rows = computed(() => (Array.isArray(props.value) ? (props.value as Record<string, unknown>[]) : []));
</script>

<style scoped>
.ro-table { overflow-x: auto; }
table { width: 100%; font-size: 0.9375rem; font-variant-numeric: tabular-nums; }
th { font-weight: 500; font-size: 0.8125rem; color: var(--ui-text-muted); text-align: left; }
th, td { padding: 0.4rem 0.75rem 0.4rem 0; border-bottom: 1px solid var(--ui-border); }
tfoot td { font-weight: 600; border-bottom: 0; }
.num { text-align: right; padding-right: 0; padding-left: 0.75rem; }
</style>
