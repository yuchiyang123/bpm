<template>
  <div class="set grid gap-2">
    <label class="f"><span>{{ tr("這個值怎麼來") }}</span>
      <select class="input input--sm" :value="kind" @change="choose(val($event) as Choice)">
        <option v-for="o in choices" :key="o[0]" :value="o[0]">{{ o[1] }}</option>
      </select>
    </label>

    <label v-if="kind === 'sum'" class="f"><span>{{ tr("哪一欄的合計") }}</span>
      <select v-model="p.sumFrom" class="input input--sm"><option v-for="s in sums" :key="s.id" :value="s.id">{{ s.label }}</option></select>
    </label>

    <template v-if="calc?.kind === 'duration'">
      <label class="f"><span>{{ tr("哪一段期間") }}</span><select v-model="calc.from" class="input input--sm"><option v-for="x in of('period', 'daterange')" :key="x.id" :value="x.key">{{ x.label }}</option></select></label>
      <label class="f"><span>{{ tr("算什麼") }}</span>
        <select v-model="calc.measure" class="input input--sm"><option v-if="has('calendar')" value="workdays">{{ tr("工作天數（扣掉假日和休息）") }}</option><option v-if="has('calendar')" value="workhours">{{ tr("工作時數（扣掉假日和休息）") }}</option><option value="days">{{ tr("日曆天數（頭尾都算）") }}</option></select>
      </label>
      <label v-if="calc.measure !== 'days' && of('leavetype').length" class="f"><span>{{ tr("照哪個假別的規則") }}</span>
        <select class="input input--sm" :value="calc.typeKey ?? ''" @change="calc!.typeKey = val($event) || undefined"><option value="">{{ tr("不用") }}</option><option v-for="x in of('leavetype')" :key="x.id" :value="x.key">{{ x.label }}</option></select>
      </label>
    </template>

    <template v-else-if="calc?.kind === 'formula'">
      <label class="f"><span>{{ tr("算式") }}</span><textarea ref="expr" v-model="calc.expr" class="input input--sm t-num" rows="2" :placeholder="tr('單價 * 數量')" /></label>
      <div v-if="terms.length" class="terms"><button v-for="t in terms" :key="t" type="button" class="tool" @click="insert(t)">{{ t }}</button></div>
      <p class="note">{{ tr("可以用 + - * / 和括號，還有 ROUND、MIN、MAX、SUM。") }}</p>
    </template>

    <template v-else-if="calc?.kind === 'lookup'">
      <label class="f"><span>{{ tr("誰的資料") }}</span><select class="input input--sm" :value="calc.of ?? ''" @change="calc!.of = val($event) || undefined"><option value="">{{ tr("申請人") }}</option><option v-for="x in of('employee')" :key="x.id" :value="x.key">{{ tr("{0}選的人", x.label) }}</option></select></label>
      <label class="f"><span>{{ tr("帶出什麼") }}</span>
        <select class="input input--sm" :value="custom ? 'custom' : calc.field" @change="calc!.field = val($event) === 'custom' ? 'custom:' : val($event)"><option v-for="x in LOOKUPS.filter((l) => l[0] !== 'manager' || !calc!.of)" :key="x[0]" :value="x[0]">{{ x[1] }}</option></select>
      </label>
      <label v-if="custom" class="f"><span>{{ tr("自訂欄位的名稱") }}</span><input class="input input--sm" :value="calc.field!.slice(7)" :placeholder="tr('匯入員工時保留的欄位')" @change="calc!.field = `custom:${val($event).trim()}`"></label>
    </template>

    <label v-else-if="calc?.kind === 'balance'" class="f"><span>{{ tr("哪個假別") }}</span><select v-model="calc.typeKey" class="input input--sm"><option v-for="x in of('leavetype')" :key="x.id" :value="x.key">{{ x.label }}</option></select></label>

    <template v-else-if="calc?.kind === 'when'">
      <div v-for="(x, i) in calc.cases" :key="i" class="card">
        <DesignVisibility v-model="x.when" :self="c" :add-text="tr('加上條件')" />
        <label class="f"><span>{{ tr("成立時填") }}</span><input v-model="x.value" class="input input--sm"></label>
        <button type="button" class="tool justify-self-end" :disabled="calc.cases!.length < 2" @click="calc!.cases!.splice(i, 1)">{{ tr("刪除這一組") }}</button>
      </div>
      <button type="button" class="tool justify-self-start" @click="calc.cases!.push({ when: null, value: '' })">{{ tr("再加一組") }}</button>
      <label class="f"><span>{{ tr("都不成立時填") }}</span><input v-model="calc.else" class="input input--sm"></label>
    </template>

    <label v-if="calc" class="ck"><input v-model="target.required" type="checkbox">{{ tr("算不出來就不能送出") }}</label>
  </div>
</template>

<script setup lang="ts">
// 欄位的值由誰決定：自己填，或由系統算。計算都在後端做，這裡只存設定。
import type { CalcKind, FormCalc, FormComponent } from "~/types/bpm";
import { KIT } from "~/kit";
type Choice = "" | "sum" | CalcKind;
const props = defineProps<{ c: FormComponent }>();
const designer = inject(designerKey)!;
const session = useSession();
const area = useTemplateRef<HTMLTextAreaElement>("expr");
const target = computed(() => props.c);
const p = computed(() => props.c.props!);
const calc = computed(() => p.value.calc);
const kind = computed<Choice>(() => (p.value.sumFrom ? "sum" : calc.value?.kind ?? ""));
const custom = computed(() => calc.value?.field?.startsWith("custom:"));
const val = (e: Event) => (e.target as HTMLInputElement).value;
const has = (f: string) => session.me?.features.includes(f);

const LOOKUPS = [["name", tr("姓名")], ["id", tr("員工編號")], ["department", tr("部門")], ["title", tr("職稱")], ["manager", tr("直屬主管")], ["email", "Email"], ["hireDate", tr("到職日")], ["custom", tr("自訂欄位")]] as const;
const others = computed(() => inputsOf(designer.draft.schema).filter((x) => x.id !== props.c.id));
const of = (...types: string[]) => others.value.filter((x) => types.includes(x.type));
const sums = computed(() => of("table").flatMap((t) => (t.columns ?? []).filter((x) => isNumber(x.type)).map((x) => ({ id: `${t.key}.${x.key}`, label: `${t.label}／${x.label}` }))));
const terms = computed(() => [...others.value.filter((x) => isNumber(x.type)).map((x) => x.key), ...sums.value.map((s) => `SUM(${s.id})`)]);

// 沒有可用的來源就不列出來，免得選了才發現沒東西可選；正在用的一定列
const choices = computed(() => {
  const can = KIT[props.c.type].calc ?? [];
  const all: [Choice, string, boolean | undefined][] = [
    ["", tr("填表的人自己填"), true],
    ["sum", tr("表格某一欄的合計"), isNumber(props.c.type) && sums.value.length > 0],
    ["duration", tr("從日期期間算天數或時數"), has("calc") && of("period", "daterange").length > 0],
    ["formula", tr("用算式算"), has("calc")],
    ["lookup", tr("從員工資料帶出"), has("calc")],
    ["balance", tr("假別的剩餘天數"), has("leave") && of("leavetype").length > 0],
    ["when", tr("依條件填入"), has("calc")],
  ];
  return all.filter(([k, , ok]) => k === kind.value || (ok && (!k || k === "sum" || can.includes(k as CalcKind))));
});
function choose(k: Choice) {
  const x = p.value;
  x.calc = undefined;
  x.sumFrom = undefined;
  if (k === "sum") { x.sumFrom = sums.value[0]?.id; target.value.required = false; }
  else if (k) x.calc = ({
    duration: () => ({ kind: k, from: of("period", "daterange")[0]?.key, measure: has("calendar") ? "workdays" : "days", typeKey: of("leavetype")[0]?.key }),
    formula: () => ({ kind: k, expr: "" }), lookup: () => ({ kind: k, field: "department" }),
    balance: () => ({ kind: k, typeKey: of("leavetype")[0]?.key }), when: () => ({ kind: k, cases: [{ when: null, value: "" }], else: "" }),
  } as Record<CalcKind, () => FormCalc>)[k]();
}
async function insert(t: string) {
  const at = area.value?.selectionStart ?? calc.value!.expr!.length;
  const old = calc.value!.expr ?? "";
  calc.value!.expr = old.slice(0, at) + t + old.slice(area.value?.selectionEnd ?? at);
  await nextTick();
  area.value?.focus();
  area.value?.setSelectionRange(at + t.length, at + t.length);
}
</script>

<style scoped>
.set { padding-block: 0.2rem; }
.terms { display: flex; flex-wrap: wrap; gap: 0.25rem; }
.terms .tool { border: 1px solid var(--ui-border); }
</style>
