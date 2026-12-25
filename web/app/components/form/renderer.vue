<template>
  <form ref="root" class="form-wrap" novalidate @submit.prevent="submit()">
    <FormNodes :list="view === 'stage' ? own : schema.components" />
    <slot :submit="submit" :has-submit="hasSubmit" />
  </form>
</template>

<script setup lang="ts">
// 把表單定義畫出來。
//   fill  申請人填表（stage = null）或整張預覽
//   stage 只列出某一關自己要填的欄位
//   read  唯讀，只列出有填的內容
import type { FormComponent, FormSchema, FormValues } from "~/types/bpm";
import { KIT } from "~/kit";

const props = withDefaults(defineProps<{
  schema: FormSchema; values: FormValues; view?: "fill" | "stage" | "read"; stage?: string | null; serverErrors?: Record<string, string>; preview?: boolean;
  /** 有計算欄位時，請後端用哪一份表單算。 */
  calc?: CalcSource; beforeCalc?: () => Promise<unknown>;
}>(), { view: "fill", stage: null, serverErrors: () => ({}), preview: false, calc: undefined, beforeCalc: undefined });
const emit = defineEmits<{ submit: []; draft: []; reset: [] }>();
const root = useTemplateRef("root");

const errors = reactive<Record<string, string>>({});
watch(() => props.serverErrors, (e) => { Object.assign(errors, e); focusFirst(); });

const hidden = computed(() => hiddenIds(props.schema, props.values));
const own = computed(() => flatten(props.schema.components).filter((c) => (isInput(c) || c.type === "button") && filledBy(c, props.stage)));
const shown = computed(() => {
  const ids = new Set<string>();
  const leaf = (c: FormComponent) => {
    if (props.view === "read") return isInput(c) && displayText(c, props.values[c.key]) !== "" && (!KIT[c.type].single || typeof props.values[c.key] === "boolean");
    return isInput(c) || c.type === "button" ? filledBy(c, props.stage) : true;
  };
  const visit = (c: FormComponent): boolean => {
    if (hidden.value.has(c.id)) return false;
    if (!isContainer(c)) { const ok = leaf(c); if (ok) ids.add(c.id); return ok && (isInput(c) || c.type === "button"); }
    const kids = c.slots!.flat();
    const useful = kids.map(visit).some(Boolean);
    // 裡面都是別關要填的欄位時，連標題一起收掉；純說明的區塊照樣顯示
    if (useful || (props.view === "fill" && !flatten(kids).some(isInput))) ids.add(c.id);
    return useful;
  };
  props.schema.components.forEach(visit);
  return ids;
});
const hasSubmit = computed(() => flatten(props.schema.components).some((c) => c.type === "button" && c.props?.action === "submit" && shown.value.has(c.id)));

// 合計欄位跟著表格變；填過的錯誤一改就重新檢查
const totals = computed(() => inputsOf(props.schema).filter((c) => c.props?.sumFrom && filledBy(c, props.stage)));
watch(() => totals.value.map((c) => { const [t, k] = c.props!.sumFrom!.split("."); return sumColumn(props.values[t!], k!); }), (sums) => {
  if (props.view !== "read") totals.value.forEach((c, i) => (props.values[c.key] = sums[i]));
}, { immediate: true });
const { notes, days } = useCalc({ schema: () => props.schema, values: () => props.values, source: () => (props.view === "read" || !props.calc ? undefined : { ...props.calc, nodeId: props.stage }), before: () => props.beforeCalc?.() ?? Promise.resolve() });
watch(() => props.values, () => {
  for (const key of Object.keys(errors)) {
    const c = own.value.find((x) => x.key === key);
    if (!c || !validateValue(c, props.values[key])) Reflect.deleteProperty(errors, key);
  }
}, { deep: true });

function validate() {
  for (const k of Object.keys(errors)) Reflect.deleteProperty(errors, k);
  for (const c of own.value) {
    const m = isInput(c) && shown.value.has(c.id) ? validateValue(c, props.values[c.key]) : null;
    if (m) errors[c.key] = m;
  }
  focusFirst();
  return Object.keys(errors).length === 0;
}
async function focusFirst() {
  if (!Object.keys(errors).length) return;
  await nextTick();
  const el = root.value?.querySelector<HTMLElement>("[data-error] :is(input, select, textarea, button)");
  el?.focus({ preventScroll: true });
  el?.closest("[data-error]")?.scrollIntoView({ block: "center", behavior: "smooth" });
}
function submit() { if (validate()) emit("submit"); }

provide(formContextKey, {
  get values() { return props.values; },
  errors, shown, notes, days,
  readonly: props.view === "read",
  preview: props.preview,
  press(c) {
    const p = c.props ?? {};
    if (p.action === "draft") return emit("draft");
    if (p.action === "reset") return emit("reset");
    if (p.action === "custom") {
      const target = inputsOf(props.schema).find((x) => x.key === p.setField);
      if (target && !isCalculated(target)) props.values[target.key] = isNumber(target.type) ? Number(p.setValue) : KIT[target.type].single ? p.setValue === (target.props?.trueValue || tr("是")) : p.setValue ?? "";
      if (!p.thenSubmit) return;
    }
    submit();
  },
});
defineExpose({ validate });
</script>
