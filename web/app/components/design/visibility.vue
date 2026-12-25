<template>
  <div class="grid gap-2">
    <p v-if="nested" class="note">{{ describeCondition(model) }}（多層條件，只能用 JSON 修改）<button type="button" class="tool" @click="model = null">清除</button></p>
    <template v-else>
      <div v-if="leaves.length > 1" class="seg justify-self-start" role="radiogroup" aria-label="條件之間的關係">
        <button v-for="o in ([['AND', '全部成立'], ['OR', '任一成立']] as const)" :key="o[0]" type="button" role="radio" class="tool" :aria-checked="model!.operator === o[0]" @click="model = { ...model!, operator: o[0] }">{{ o[1] }}</button>
      </div>
      <div v-for="(l, i) in leaves" :key="i" class="leaf">
        <select class="input input--sm" :value="l.field" aria-label="欄位" @change="set(i, { field: val($event), value: '' })">
          <option value="" disabled>選欄位</option><option v-for="f in fields" :key="f.key" :value="f.key">{{ f.label }}</option>
        </select>
        <select class="input input--sm" :value="l.op" aria-label="比較方式" @change="set(i, { op: val($event) })">
          <option v-for="o in ops" :key="o[0]" :value="o[0]">{{ o[1] }}</option>
        </select>
        <select v-if="choices(l.field)" class="input input--sm" :value="l.value" aria-label="值" @change="set(i, { value: val($event) })">
          <option value="">（空白）</option><option v-for="v in choices(l.field)" :key="v" :value="v">{{ v }}</option>
        </select>
        <input v-else class="input input--sm" :value="l.value" placeholder="值" aria-label="值" @change="set(i, { value: val($event) })">
        <button type="button" class="tool" aria-label="刪除這個條件" @click="drop(i)">刪除</button>
      </div>
      <button type="button" class="tool justify-self-start" :disabled="!fields.length" @click="add">{{ leaves.length ? "再加一個條件" : addText }}</button>
    </template>
  </div>
</template>

<script setup lang="ts">
import type { ConditionGroup, ConditionLeaf, FormComponent } from "~/types/bpm";
const props = withDefaults(defineProps<{ self: FormComponent; addText?: string }>(), { addText: "加上顯示條件" });
const model = defineModel<ConditionGroup | null | undefined>();
const designer = inject(designerKey)!;
const ops = [["=", "是"], ["!=", "不是"], [">", "大於"], [">=", "大於等於"], ["<", "小於"], ["<=", "小於等於"]] as const;
const inside = computed(() => new Set(flatten([props.self]).map((c) => c.id)));
const fields = computed(() => inputsOf(designer.draft.schema).filter((c) => !inside.value.has(c.id) && isMappable(c)));
const leaves = computed(() => model.value?.leaves ?? []);
const nested = computed(() => !!model.value?.groups?.length);
const val = (e: Event) => (e.target as HTMLInputElement).value;
const choices = (key: string) => {
  const c = fields.value.find((x) => x.key === key);
  if (!c) return null;
  return c.options?.map((o) => o.value) ?? (c.type === "switch" || c.type === "checkbox" ? [c.props?.trueValue || "是", c.props?.falseValue || "否"] : null);
};
const write = (next: ConditionLeaf[]) => (model.value = next.length ? { operator: model.value?.operator ?? "AND", leaves: next, groups: [] } : null);
const set = (i: number, patch: Partial<ConditionLeaf>) => write(leaves.value.map((l, x) => (x === i ? { ...l, ...patch } : l)));
const drop = (i: number) => write(leaves.value.filter((_, x) => x !== i));
const add = () => { const f = fields.value[0]!; write([...leaves.value, { field: f.key, op: "=", value: choices(f.key)?.[0] ?? "" }]); };
</script>

<style scoped>
.leaf { display: grid; grid-template-columns: 1fr 6.5rem; gap: 0.3rem; padding: 0.5rem; border: 1px solid var(--ui-border); border-radius: 8px; }
.leaf .tool { justify-self: end; }
</style>
