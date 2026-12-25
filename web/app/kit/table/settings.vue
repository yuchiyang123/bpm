<template>
  <div class="set grid gap-3">
    <div class="f"><span>表格欄位</span>
      <div v-for="(col, i) in c.columns" :key="i" class="card col">
        <input class="input input--sm" :value="col.label" :aria-label="`第 ${i + 1} 欄名稱`" @change="rename(col, val($event))">
        <select v-model="col.type" class="input input--sm" :aria-label="`${col.label}的型別`" @change="col.type === 'select' ? (col.options ??= options('選項1', '選項2')) : delete col.options"><option v-for="t in TYPES" :key="t[0]" :value="t[0]">{{ t[1] }}</option></select>
        <DesignOptions v-if="col.type === 'select'" v-model="col.options!" class="wide" />
        <div class="wide flex flex-wrap items-center gap-x-4">
          <label class="ck"><input v-model="col.required" type="checkbox">必填</label>
          <label v-if="isNumber(col.type)" class="ck"><input v-model="col.sum" type="checkbox">顯示合計</label>
          <button type="button" class="tool ml-auto" :disabled="c.columns!.length < 2" @click="drop(i)">刪除</button>
        </div>
      </div>
      <button type="button" class="tool justify-self-start" @click="add">新增欄位</button>
    </div>
  </div>
</template>

<script setup lang="ts">
import type { FormComponent, TableColumn } from "~/types/bpm";
const props = defineProps<{ c: FormComponent }>();
const val = (e: Event) => (e.target as HTMLInputElement).value;
const TYPES = [["text", "文字"], ["number", "數字"], ["currency", "金額"], ["date", "日期"], ["select", "選單"], ["checkbox", "勾選"]] as const;
const designer = inject(designerKey)!;
const list = computed(() => props.c.columns!);
const keys = () => new Set(list.value.map((x) => x.key));
function rename(col: TableColumn, label: string) {
  const old = col.key;
  const taken = keys();
  taken.delete(old);
  col.label = label;
  col.key = uniqueKey(label, taken);
  if (col.key !== old) renameRefs(designer.draft, `${props.c.key}.${old}`, `${props.c.key}.${col.key}`);
}
const add = () => { const key = uniqueKey("欄位", keys()); list.value.push({ key, label: key, type: "text" }); };
const drop = (i: number) => list.value.splice(i, 1);
</script>

<style scoped>
.col { grid-template-columns: 1fr 5.5rem; }
.wide { grid-column: 1 / -1; }
.ck { margin: 0; }
</style>
