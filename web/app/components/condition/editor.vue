<template>
  <div class="grid gap-2">
    <div v-if="leaves.length + groups.length > 1" class="seg justify-self-start" role="radiogroup" :aria-label="tr('條件之間的關係')">
      <button v-for="o in ([['AND', tr('全部成立')], ['OR', tr('任一成立')]] as const)" :key="o[0]" type="button" role="radio" class="tool" :aria-checked="model!.operator === o[0]" @click="model = { ...model!, operator: o[0] }">{{ o[1] }}</button>
    </div>
    <div v-for="(l, i) in leaves" :key="i" class="leaf">
      <input v-if="typing === i" v-focus class="input input--sm" :value="l.field" :placeholder="tr('新欄位的名稱')" :aria-label="tr('新欄位的名稱')" @change="set(i, { field: val($event).trim(), value: '' })" @blur="typing = null" @keydown.enter.prevent="($event.target as HTMLInputElement).blur()">
      <select v-else class="input input--sm" :value="l.field" :aria-label="tr('欄位')" @change="pick(i, $event)">
        <option value="" disabled>{{ tr("選欄位") }}</option><option v-if="l.field && !known(l.field)" :value="l.field">{{ l.field }}</option>
        <option v-for="f in fields" :key="f.key" :value="f.key">{{ f.label }}</option><option v-if="allowNew" :value="NEW">{{ tr("新欄位…") }}</option>
      </select>
      <select class="input input--sm" :value="l.op" :aria-label="tr('比較方式')" @change="set(i, { op: val($event) })">
        <option v-for="o in OPS" :key="o[0]" :value="o[0]">{{ o[1] }}</option>
      </select>
      <select v-if="choices(l)" class="input input--sm" :value="l.value" :aria-label="tr('值')" @change="set(i, { value: val($event) })">
        <option value="">{{ tr("（空白）") }}</option><option v-if="l.value && !choices(l)!.includes(l.value)" :value="l.value">{{ l.value }}</option><option v-for="v in choices(l)" :key="v" :value="v">{{ v }}</option>
      </select>
      <input v-else class="input input--sm" :value="l.value" :placeholder="tr('值')" :aria-label="tr('值')" :inputmode="/[<>]/.test(l.op) ? 'decimal' : undefined" @change="set(i, { value: val($event).trim() })">
      <button type="button" class="tool" :aria-label="tr('刪除這個條件')" @click="write(leaves.filter((_, x) => x !== i), groups)">{{ tr("刪除") }}</button>
    </div>
    <div v-for="(g, i) in groups" :key="`g${i}`" class="card">
      <ConditionEditor :model-value="g" :fields="fields" :allow-new="allowNew" :depth="depth + 1" @update:model-value="setGroup(i, $event)" />
    </div>
    <div class="flex flex-wrap">
      <button type="button" class="tool" :disabled="!fields.length && !allowNew" @click="add">{{ leaves.length + groups.length ? tr("再加一個條件") : addText }}</button>
      <button v-if="leaves.length && depth < 2" type="button" class="tool" :title="tr('例如：A 成立，而且（B 或 C 成立）')" @click="addGroup">{{ tr("加一組括號") }}</button>
    </div>
  </div>
</template>

<script setup lang="ts">
// 條件編輯：表單的條件顯示、依條件填入、流程的連線與通知都用這一個。括號裡再放自己。
import type { ConditionField, ConditionGroup, ConditionLeaf } from "~/types/bpm";
defineOptions({ name: "ConditionEditor" });
const props = withDefaults(defineProps<{ fields: ConditionField[]; addText?: string; allowNew?: boolean; depth?: number }>(), { addText: tr("加上條件"), depth: 0 });
const model = defineModel<ConditionGroup | null | undefined>();
const NEW = "\u0000new";
const OPS = [["=", tr("等於")], ["!=", tr("不等於")], [">", tr("大於")], [">=", tr("大於等於")], ["<", tr("小於")], ["<=", tr("小於等於")]] as const;
const typing = ref<number | null>(null);
const vFocus = { mounted: (el: HTMLElement) => el.focus() };
const leaves = computed(() => model.value?.leaves ?? []);
const groups = computed(() => model.value?.groups ?? []);
const val = (e: Event) => (e.target as HTMLInputElement).value;
const known = (key: string) => props.fields.find((f) => f.key === key);
const choices = (l: ConditionLeaf) => (/[<>]/.test(l.op) ? null : known(l.field)?.choices ?? null);
const write = (l: ConditionLeaf[], g: ConditionGroup[]) => (model.value = l.length + g.length ? { operator: model.value?.operator ?? "AND", leaves: l, groups: g } : null);
const set = (i: number, patch: Partial<ConditionLeaf>) => write(leaves.value.map((l, x) => (x === i ? { ...l, ...patch } : l)), groups.value);
const setGroup = (i: number, g?: ConditionGroup | null) => write(leaves.value, g ? groups.value.map((x, n) => (n === i ? g : x)) : groups.value.filter((_, n) => n !== i));
function pick(i: number, e: Event) {
  const v = val(e);
  if (v === NEW) { (e.target as HTMLSelectElement).value = leaves.value[i]!.field; typing.value = i; } else set(i, { field: v, value: "" });
}
const blank = (): ConditionLeaf => { const f = props.fields[0]; return { field: f?.key ?? "", op: "=", value: f?.choices?.[0] ?? "" }; };
const add = () => write([...leaves.value, blank()], groups.value);
const addGroup = () => write(leaves.value, [...groups.value, { operator: model.value?.operator === "AND" ? "OR" : "AND", leaves: [blank()], groups: [] }]);
</script>

<style scoped>
.leaf { display: grid; grid-template-columns: minmax(0, 1fr) 6.5rem; gap: 0.3rem; padding: 0.5rem; border: 1px solid var(--ui-border); border-radius: 8px; }
.leaf .tool { justify-self: end; }
</style>
