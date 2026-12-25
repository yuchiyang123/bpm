<template>
  <div>
    <div class="flex flex-wrap items-end justify-between gap-3">
      <p class="note max-w-[42em]">{{ tr("沒啟用的是常見法定假別的範本，天數與規則要由人資確認後再啟用。啟用後員工才選得到。") }}</p>
      <button type="button" class="btn-ink btn-ink--sm" @click="edit()">{{ tr("新增假別") }}</button>
    </div>
    <div class="rows mt-5">
      <button v-for="t in company.leaveTypes" :key="t.id" type="button" class="row line" :class="{ 'is-dim': !t.enabled }" @click="edit(t)">
        <span><span class="row-title">{{ t.name }}</span><span v-if="t.note" class="note block">{{ t.note }}</span></span>
        <span>{{ t.enabled ? tr("啟用中") : tr("沒有啟用") }}</span>
        <span class="note">{{ rules(t) }}</span>
      </button>
    </div>

    <UModal v-model:open="open" :title="isNew ? tr('新增假別') : form.name" :description="tr('請假規則只影響之後送出的申請；額度怎麼來改了會馬上重算。')">
      <template #body>
        <form id="leave-type" class="grid grid-cols-2 gap-4" @submit.prevent="save">
          <label class="f"><span>{{ tr("代號") }}</span><input v-model.trim="form.id" class="input input--sm" :disabled="!isNew" required maxlength="20"></label>
          <label class="f"><span>{{ tr("名稱") }}</span><input v-model.trim="form.name" class="input input--sm" required maxlength="50"></label>
          <label class="f"><span>{{ tr("最少請多久") }}</span><select v-model="form.unit" class="input input--sm"><option v-for="(n, k) in LEAVE_UNITS" :key="k" :value="k">{{ n }}</option></select></label>
          <label class="f"><span>{{ tr("排列順序") }}</span><input v-model.number="form.sort" type="number" class="input input--sm"></label>
          <label class="f col-span-2"><span>{{ tr("額度怎麼來") }}</span><select v-model="form.grant" class="input input--sm">
            <option value="manual">{{ tr("人資發放或匯入") }}</option><option value="anniversary">{{ tr("依年資，從到職日起算（週年制）") }}</option><option value="calendar">{{ tr("依年資，每年 1/1 起算（曆年制）") }}</option>
          </select></label>
          <label v-if="form.grant !== 'manual'" class="f col-span-2"><span>{{ tr("滿一年後，比法定多給幾天") }}</span><input v-model.number="form.extraDays" type="number" min="0" max="60" step="0.5" class="input input--sm"></label>
          <p v-if="form.grant !== 'manual'" class="note col-span-2">{{ tr("照勞基法第 38 條：半年 3 天、1 年 7 天、2 年 10 天、3 年 14 天、5 年 15 天，滿 10 年起每年加 1 天，最多 30 天。{0}", form.grant === "calendar" ? tr("每年照比例分，除不盡的進位到半小時；離職結算仍要用到職日計算。") : "") }}</p>
          <div class="col-span-2 grid">
            <label class="ck"><input v-model="form.enabled" type="checkbox">{{ tr("啟用") }}</label>
            <label class="ck"><input v-model="form.usesQuota" type="checkbox" :disabled="form.grant !== 'manual'">{{ tr("要有額度才能請") }}</label>
            <label class="ck"><input v-model="form.needsProof" type="checkbox">{{ tr("一定要附證明") }}</label>
            <label class="ck"><input v-model="form.countHolidays" type="checkbox">{{ tr("期間內的假日也算進去") }}</label>
          </div>
          <label class="f col-span-2"><span>{{ tr("給員工看的說明") }}</span><input v-model.trim="form.note" class="input input--sm" maxlength="300"></label>
        </form>
        <p v-if="problem" class="error-text mt-3" role="alert">{{ problem }}</p>
      </template>
      <template #footer><div class="flex w-full justify-end gap-2"><button type="button" class="btn-ink btn-ink--ghost btn-ink--sm" @click="open = false">{{ tr("取消") }}</button><button type="submit" form="leave-type" class="btn-ink btn-ink--sm">{{ tr("儲存") }}</button></div></template>
    </UModal>
  </div>
</template>

<script setup lang="ts">
import type { Company, LeaveType } from "~/types/bpm";
const props = defineProps<{ company: Company }>();
const emit = defineEmits<{ changed: [] }>();
const session = useSession();
const notice = useNotice();
const open = ref(false);
const isNew = ref(false);
const problem = ref("");
const blank = (): LeaveType => ({ id: "", name: "", unit: "hour", usesQuota: false, grant: "manual", extraDays: 0, needsProof: false, countHolidays: false, enabled: true, sort: props.company.leaveTypes.length + 1, note: "" });
const form = ref<LeaveType>(blank());
const rules = (t: LeaveType) => [tr("最少{0}", LEAVE_UNITS[t.unit]), t.grant !== "manual" ? tr("依年資給（{0}）", t.grant === "calendar" ? tr("曆年制") : tr("週年制")) : t.usesQuota ? tr("要有額度") : tr("不限額度"), t.needsProof && tr("要附證明"), t.countHolidays && tr("假日也算")].filter(Boolean).join(tr("、"));
watch(() => form.value.grant, (g) => { if (g !== "manual") form.value.usesQuota = true; });
function edit(t?: LeaveType) { isNew.value = !t; form.value = t ? { ...t } : blank(); problem.value = ""; open.value = true; }
async function save() {
  try {
    await session.api(`/company/leave-types/${encodeURIComponent(form.value.id)}`, { method: "PUT", body: { ...form.value, sort: Number(form.value.sort) || 0, extraDays: Number(form.value.extraDays) || 0 } });
    open.value = false;
    notice.ok(tr("假別存好了"));
    emit("changed");
  } catch (e) { problem.value = (e as Error).message; }
}
</script>

<style scoped>
.line { width: 100%; grid-template-columns: minmax(0, 1.3fr) 6rem minmax(0, 1.2fr); text-align: left; cursor: pointer; }
.is-dim .row-title { font-weight: 400; color: var(--ui-text-muted); }
@media (max-width: 700px) { .line { grid-template-columns: minmax(0, 1fr) auto; } .line > :nth-child(3) { grid-column: 1 / -1; } }
</style>
