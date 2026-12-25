<template>
  <div class="ro">
    <p class="ro-label">{{ c.label }}</p>
    <ul v-if="c.type === 'file'" class="ro-files">
      <li v-for="f in (value as FileValue[])" :key="f.id">
        <button type="button" class="link-ink ro-file" @click="get(f)">{{ f.name }}</button> <span class="note">{{ formatSize(f.size) }}</span>
      </li>
    </ul>
    <div v-else-if="c.type === 'table'" class="ro-table">
      <table>
        <thead><tr><th v-for="col in c.columns" :key="col.key" :class="{ num: isNumber(col.type) }">{{ col.label }}</th></tr></thead>
        <tbody>
          <tr v-for="(r, i) in rows" :key="i"><td v-for="col in c.columns" :key="col.key" :class="{ num: isNumber(col.type) }">{{ cellText(col, r[col.key]) }}</td></tr>
        </tbody>
        <tfoot v-if="c.columns?.some((x) => x.sum)">
          <tr><td v-for="(col, i) in c.columns" :key="col.key" :class="{ num: isNumber(col.type) }">{{ col.sum ? formatNumber(sumColumn(rows, col.key)) : i === 0 ? "合計" : "" }}</td></tr>
        </tfoot>
      </table>
    </div>
    <p v-else class="ro-value">{{ displayText(c, value) || "—" }}</p>
  </div>
</template>

<script setup lang="ts">
import type { FileValue, FormComponent } from "~/types/bpm";
const props = defineProps<{ c: FormComponent; value: unknown }>();
const session = useSession();
const notice = useNotice();
const rows = computed(() => (Array.isArray(props.value) ? (props.value as Record<string, unknown>[]) : []));
const get = (f: FileValue) => session.download(f.id, f.name).catch(() => notice.fail(new Error("檔案下載失敗")));
</script>

<style scoped>
.ro-label { font-size: 0.8125rem; color: var(--ui-text-muted); }
.ro-value { white-space: pre-wrap; overflow-wrap: anywhere; color: var(--ui-text-highlighted); }
.ro-file { cursor: pointer; color: var(--ui-text-highlighted); text-align: left; overflow-wrap: anywhere; text-decoration: underline; text-underline-offset: 0.2em; text-decoration-color: var(--ui-border-accented); }
.ro-table { overflow-x: auto; }
table { width: 100%; font-size: 0.9375rem; font-variant-numeric: tabular-nums; }
th { font-weight: 500; font-size: 0.8125rem; color: var(--ui-text-muted); text-align: left; }
th, td { padding: 0.4rem 0.75rem 0.4rem 0; border-bottom: 1px solid var(--ui-border); }
tfoot td { font-weight: 600; border-bottom: 0; }
.num { text-align: right; padding-right: 0; padding-left: 0.75rem; }
</style>
