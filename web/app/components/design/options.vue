<template>
  <div class="opts">
    <div v-for="(o, i) in model" :key="i" class="opt">
      <input class="input input--sm" :value="o.label" :aria-label="tr('選項 {0}', i + 1)" @change="rename(i, ($event.target as HTMLInputElement).value)" @keydown.enter.prevent="insert(i + 1)">
      <button type="button" class="tool" :disabled="i === 0" :aria-label="tr('把「{0}」往上移', o.label)" @click="swap(i)">↑</button>
      <button type="button" class="tool" :aria-label="tr('刪除「{0}」', o.label)" @click="model = model.filter((_, x) => x !== i)">{{ tr("刪除") }}</button>
    </div>
    <button type="button" class="tool" @click="insert(model.length)">{{ tr("新增選項") }}</button>
  </div>
</template>

<script setup lang="ts">
import type { FormOption } from "~/types/bpm";
const model = defineModel<FormOption[]>({ required: true });
const root = getCurrentInstance();
// 選項顯示什麼、存什麼、流程拿什麼比對都是同一個字，少一個要對的東西
const rename = (i: number, v: string) => (model.value = model.value.map((o, x) => (x === i ? { value: v.trim(), label: v.trim() } : o)));
const swap = (i: number) => { const a = [...model.value]; [a[i - 1], a[i]] = [a[i]!, a[i - 1]!]; model.value = a; };
async function insert(i: number) {
  const taken = new Set(model.value.map((o) => o.value));
  let n = model.value.length + 1;
  while (taken.has(tr("選項{0}", n))) n++;
  model.value = [...model.value.slice(0, i), { value: tr("選項{0}", n), label: tr("選項{0}", n) }, ...model.value.slice(i)];
  await nextTick();
  const el = (root?.proxy?.$el as HTMLElement).querySelectorAll("input")[i];
  el?.focus();
  el?.select();
}
</script>

<style scoped>
.opts { display: grid; gap: 0.35rem; justify-items: start; }
.opt { display: flex; gap: 0.15rem; width: 100%; }
</style>
