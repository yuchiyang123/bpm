<template>
  <UModal v-model:open="open" :title="tr('{0}的離職結算', person.name)" :description="tr('算出沒休完的假要折多少錢。薪資只拿來算這一次，不會存起來。')">
    <template #body>
      <form id="settle" class="grid grid-cols-2 gap-4" @submit.prevent="run">
        <label class="f"><span>{{ tr("最後工作日") }}</span><input v-model="form.lastDay" type="date" class="input input--sm" required></label>
        <label class="f"><span>{{ tr("薪資算法") }}</span><select v-model="form.hourly" class="input input--sm"><option :value="false">{{ tr("月薪") }}</option><option :value="true">{{ tr("時薪") }}</option></select></label>
        <label class="f col-span-2"><span>{{ form.hourly ? tr("時薪（元）") : tr("離職前最近一個月正常工作時間的工資（元）") }}</span><input v-model.number="form.amount" type="number" min="0" step="any" class="input input--sm" :placeholder="tr('不填就只算天數')"></label>
      </form>
      <p v-if="problem" class="error-text mt-3" role="alert">{{ problem }}</p>
      <template v-if="result">
        <p class="note mt-6">{{ tr("年資 {0}{1}", result.seniority, result.dayWage != null ? tr("，一日工資 {0} 元", result.dayWage.toLocaleString()) : "") }}</p>
        <ul class="lines">
          <li v-for="(l, i) in result.lines" :key="i"><span><b>{{ l.typeName }}</b> {{ tr("還有 {0} 天（{1} 小時）", l.days, l.hours) }}<span class="note block">{{ l.how }}</span></span><span class="t-num">{{ l.pay != null ? tr("{0} 元", l.pay.toLocaleString()) : "" }}</span></li>
          <li v-if="!result.lines.length"><span>{{ tr("沒有要結算的假。") }}</span></li>
        </ul>
        <ul v-if="result.notes.length" class="notes"><li v-for="n in result.notes" :key="n">{{ n }}</li></ul>
        <p class="note mt-4">{{ tr("資遣費、預告工資、最後一個月薪水和加班費不在這裡。金額請人資或會計確認後再發。") }}</p>
      </template>
    </template>
    <template #footer><div class="flex w-full justify-end gap-2"><button type="button" class="btn-ink btn-ink--ghost btn-ink--sm" @click="open = false">{{ tr("關閉") }}</button><button type="submit" form="settle" class="btn-ink btn-ink--sm" :disabled="busy">{{ tr("計算") }}</button></div></template>
  </UModal>
</template>

<script setup lang="ts">
import type { Employee, Settlement } from "~/types/bpm";
const props = defineProps<{ person: Employee }>();
const open = defineModel<boolean>("open", { required: true });
const session = useSession();
const busy = ref(false);
const problem = ref("");
const result = ref<Settlement | null>(null);
const form = reactive({ lastDay: "", hourly: false, amount: "" as number | "" });
watch(open, (v) => { if (v) { Object.assign(form, { lastDay: props.person.endDate ?? "", hourly: false, amount: "" }); result.value = null; problem.value = ""; } });
watch(form, () => (result.value = null)); // 改了條件，舊的結果就不算數
async function run() {
  busy.value = true;
  try { result.value = await session.api<Settlement>("/company/settlement", { method: "POST", body: { ...form, amount: form.amount === "" ? null : form.amount, employeeId: props.person.id } }); problem.value = ""; }
  catch (e) { problem.value = (e as Error).message; } finally { busy.value = false; }
}
</script>

<style scoped>
.lines { margin-top: 0.5rem; border-top: 1px solid var(--ui-border); }
.lines li { display: flex; justify-content: space-between; gap: 1rem; padding: 0.6rem 0; border-bottom: 1px solid var(--ui-border); }
.lines b { font-weight: 600; color: var(--ui-text-highlighted); }
.notes { margin-top: 0.9rem; padding-left: 1.1rem; list-style: disc; font-size: 0.9375rem; }
</style>
