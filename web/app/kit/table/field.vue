<template>
  <div class="wrap">
    <div class="scroll">
      <table>
        <thead><tr><th v-for="col in c.columns" :key="col.key" :class="{ num: isNumber(col.type) }">{{ col.label }}<span v-if="col.required" class="req">{{ tr("* 必填") }}</span></th><th class="act"><span class="sr-only">{{ tr("操作") }}</span></th></tr></thead>
        <tbody>
          <tr v-for="(r, i) in model" :key="i">
            <td v-for="col in c.columns" :key="col.key" :data-label="col.label">
              <input v-if="col.type === 'checkbox'" type="checkbox" class="cell-check" :checked="r[col.key] === true" :aria-label="tr('第 {0} 列 {1}', i + 1, col.label)" @change="set(i, col.key, ($event.target as HTMLInputElement).checked)">
              <select v-else-if="col.type === 'select'" class="input input--sm" :value="r[col.key] ?? ''" :aria-label="tr('第 {0} 列 {1}', i + 1, col.label)" @change="set(i, col.key, ($event.target as HTMLSelectElement).value || null)">
                <option value="">{{ tr("請選擇") }}</option><option v-for="o in col.options" :key="o.value" :value="o.value">{{ o.label }}</option>
              </select>
              <input v-else class="input input--sm" :class="{ 'num t-num': isNumber(col.type) }" :type="col.type === 'date' ? 'date' : isNumber(col.type) ? 'number' : 'text'" step="any" :value="r[col.key] ?? ''" :aria-label="tr('第 {0} 列 {1}', i + 1, col.label)" @input="type(i, col, $event)">
            </td>
            <td class="act"><button type="button" class="tool" :aria-label="tr('刪除第 {0} 列', i + 1)" @click="model = model.filter((_, x) => x !== i)">{{ tr("刪除") }}</button></td>
          </tr>
          <tr v-if="!model.length" class="none"><td :colspan="(c.columns?.length ?? 0) + 1" class="note empty">{{ tr("還沒有資料") }}</td></tr>
        </tbody>
        <tfoot v-if="c.columns?.some((x) => x.sum)">
          <tr><td v-for="(col, i) in c.columns" :key="col.key" :class="{ num: isNumber(col.type) }">{{ col.sum ? formatNumber(sumColumn(model, col.key)) : i === 0 ? tr("合計") : "" }}</td><td /></tr>
        </tfoot>
      </table>
    </div>
    <button type="button" class="tool" :disabled="model.length >= (c.rules?.maxItems ?? 500)" @click="model = [...model, {}]">{{ tr("新增一列") }}</button>
  </div>
</template>

<script setup lang="ts">
import type { FormComponent, TableColumn } from "~/types/bpm";
defineProps<{ c: FormComponent; uid: string; aria: Record<string, unknown> }>();
const model = defineModel<Record<string, unknown>[]>({ required: true });
const set = (i: number, key: string, v: unknown) => (model.value = model.value.map((r, x) => (x === i ? { ...r, [key]: v } : r)));
const type = (i: number, col: TableColumn, e: Event) => {
  const s = (e.target as HTMLInputElement).value;
  set(i, col.key, s === "" ? null : isNumber(col.type) ? Number(s) : s);
};
</script>

<style scoped>
.wrap { border: 1px solid var(--ui-border-accented); border-radius: var(--ui-radius); background: var(--ui-bg-elevated); padding: 0.35rem; }
.wrap { container-type: inline-size; }
.scroll { overflow-x: auto; }
table { width: 100%; }
th { padding: 0.35rem 0.4rem; font-size: 0.8125rem; font-weight: 550; text-align: left; white-space: nowrap; color: var(--ui-text-toned); }
td { padding: 0.2rem; min-width: 6.5rem; }
.num { text-align: right; }
.act { width: 1%; min-width: 0; white-space: nowrap; }
.empty { padding: 0.6rem 0.4rem; }
tfoot td { padding: 0.5rem 0.8rem; font-weight: 600; font-variant-numeric: tabular-nums; border-top: 1px solid var(--ui-border); }
.cell-check { width: 1.15rem; height: 1.15rem; margin: 0.5rem; accent-color: var(--ui-text-highlighted); }
/* 窄的時候一列變一張小卡，不用左右捲 */
@container (max-width: 32rem) {
  table, tbody, tfoot { display: block; }
  thead { position: absolute; width: 1px; height: 1px; overflow: hidden; clip-path: inset(50%); }
  tbody tr:not(.none) { display: grid; grid-template-columns: 1fr 1fr; gap: 0.35rem 0.6rem; padding: 0.5rem 0.35rem 0.6rem; border-bottom: 1px solid var(--ui-border); }
  tbody tr:not(.none) td { min-width: 0; padding: 0; }
  tbody td[data-label]::before { content: attr(data-label); display: block; margin-bottom: 0.2rem; font-size: 0.8125rem; color: var(--ui-text-muted); }
  tbody td:first-child, tbody td.act { grid-column: 1 / -1; }
  tbody td.act { width: auto; text-align: right; }
  .none, .none td { display: block; }
  tfoot tr { display: flex; justify-content: space-between; }
  tfoot td { min-width: 0; border: 0; }
  tfoot td:empty { display: none; }
}
</style>
