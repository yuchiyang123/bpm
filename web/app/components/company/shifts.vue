<template>
  <div class="grid gap-8">
    <section>
      <div class="flex flex-wrap items-end justify-between gap-3">
        <div><h2 class="t-h2">{{ tr("班別") }}</h2><p class="note">{{ tr("下班時間早於上班，就是跨到隔天。跨日的班算在上班那一天。") }}</p></div>
        <button type="button" class="btn-ink btn-ink--sm" @click="edit()">{{ tr("新增班別") }}</button>
      </div>
      <div class="rows mt-4">
        <button v-for="s in company.shifts" :key="s.id" type="button" class="row line" @click="edit(s)">
          <span class="t-num note">{{ s.id }}</span>
          <span class="row-title">{{ s.name }}<span v-if="company.setting.defaultShiftId === s.id" class="note"> {{ tr("公司預設") }}</span></span>
          <span class="t-num">{{ toClock(s.start) }}～{{ s.end <= s.start ? tr("隔天 ") : "" }}{{ toClock(s.end) }}</span>
          <span class="note">{{ tr("{0}・工作 {1} 小時", s.breakStart == null ? tr("沒有休息") : tr("休息 {0}～{1}", toClock(s.breakStart), toClock(s.breakEnd)), formatNumber((s.minutes ?? 0) / 60)) }}</span>
        </button>
      </div>
    </section>

    <section class="sheet">
      <h2 class="t-h2">{{ tr("個人班表") }}</h2>
      <p class="note">{{ tr("有排班的日子照班表算，沒排的照公司日曆。大量排班請用「匯入」。") }}</p>
      <div class="pickers">
        <div class="f who"><span>{{ tr("員工") }}</span><PersonPicker v-model="person" /></div>
        <label class="f"><span>{{ tr("月份") }}</span><input v-model="month" type="month" class="input"></label>
      </div>
      <ol v-if="days.length" class="roster">
        <li v-for="d in days" :key="d.date" :class="{ 'is-off': d.kind === 'off' || d.kind === 'holiday' }">
          <span class="t-num">{{ Number(d.date.slice(8)) }} <small>{{ WEEK[new Date(`${d.date}T00:00:00`).getDay()] }}</small></span>
          <select class="input input--sm" :value="d.scheduled ? d.shiftId ?? '-' : ''" :aria-label="tr('{0} 的班', d.date)" @change="set(d, ($event.target as HTMLSelectElement).value)">
            <option value="">{{ tr("照日曆{0}", d.scheduled ? "" : d.kind === "off" || d.kind === "holiday" ? tr("：{0}", d.name || tr("休")) : tr("：上班")) }}</option><option v-for="s in company.shifts" :key="s.id" :value="s.id">{{ s.name }}</option><option value="-">{{ tr("排休") }}</option>
          </select>
        </li>
      </ol>
    </section>

    <UModal v-model:open="open" :title="isNew ? tr('新增班別') : form.name" :description="tr('改了只影響之後送出的申請。')">
      <template #body>
        <form id="shift" class="grid grid-cols-2 gap-4" @submit.prevent="save">
          <label class="f"><span>{{ tr("代號") }}</span><input v-model.trim="form.id" class="input input--sm" :disabled="!isNew" required maxlength="20"></label>
          <label class="f"><span>{{ tr("名稱") }}</span><input v-model.trim="form.name" class="input input--sm" required maxlength="50"></label>
          <label v-for="k in CLOCKS" :key="k[0]" class="f"><span>{{ k[1] }}</span><input type="time" class="input input--sm" :value="toClock(form[k[0]])" :required="k[2]" @change="form[k[0]] = fromClock(($event.target as HTMLInputElement).value) as number"></label>
          <label class="ck"><input v-model="main" type="checkbox" :disabled="company.setting.defaultShiftId === form.id">{{ tr("當公司預設") }}</label>
        </form>
        <p v-if="problem" class="error-text mt-3" role="alert">{{ problem }}</p>
      </template>
      <template #footer>
        <div class="flex w-full justify-end gap-2">
          <button v-if="!isNew" type="button" class="tool mr-auto" @click="remove">{{ tr("刪除") }}</button>
          <button type="button" class="btn-ink btn-ink--ghost btn-ink--sm" @click="open = false">{{ tr("取消") }}</button><button type="submit" form="shift" class="btn-ink btn-ink--sm">{{ tr("儲存") }}</button>
        </div>
      </template>
    </UModal>
  </div>
</template>

<script setup lang="ts">
import type { Company, RosterDay, Shift } from "~/types/bpm";
import type { RefValue } from "~/kit/define";
const props = defineProps<{ company: Company }>();
const emit = defineEmits<{ changed: [] }>();
const session = useSession();
const notice = useNotice();
const CLOCKS = [["start", tr("上班"), true], ["end", tr("下班"), true], ["breakStart", tr("休息開始"), false], ["breakEnd", tr("休息結束"), false]] as const;

const open = ref(false);
const isNew = ref(false);
const main = ref(false);
const problem = ref("");
const form = ref<Shift>({ id: "", name: "", start: 540, end: 1080 });
function edit(s?: Shift) {
  isNew.value = !s;
  form.value = s ? { ...s } : { id: "", name: "", start: 540, end: 1080, breakStart: 720, breakEnd: 780 };
  main.value = !!s && props.company.setting.defaultShiftId === s.id;
  problem.value = "";
  open.value = true;
}
async function save() {
  try {
    await session.api(`/company/shifts/${encodeURIComponent(form.value.id)}`, { method: "PUT", body: form.value });
    if (main.value && props.company.setting.defaultShiftId !== form.value.id) await session.api("/company/setting", { method: "PUT", body: { ...props.company.setting, defaultShiftId: form.value.id } });
    open.value = false;
    notice.ok(tr("班別存好了"));
    emit("changed");
  } catch (e) { problem.value = (e as Error).message; }
}
async function remove() {
  try { await session.api(`/company/shifts/${encodeURIComponent(form.value.id)}`, { method: "DELETE" }); open.value = false; notice.ok(tr("班別刪掉了")); emit("changed"); } catch (e) { problem.value = (e as Error).message; }
}

const person = ref<RefValue | null>(null);
const now = new Date();
const month = ref(`${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, "0")}`);
const days = ref<RosterDay[]>([]);
let ticket = 0;
async function load() {
  const turn = ++ticket;
  if (!person.value || !month.value) { days.value = []; return; }
  try {
    const r = await session.api<RosterDay[]>("/company/roster", { query: { employeeId: person.value.id, year: Number(month.value.slice(0, 4)), month: Number(month.value.slice(5)) } });
    if (turn === ticket) days.value = r;
  } catch (e) { notice.fail(e); }
}
watch([person, month], load);
async function set(d: RosterDay, v: string) {
  try { await session.api("/company/roster", { method: "PUT", body: { employeeId: person.value!.id, date: d.date, shiftId: v && v !== "-" ? v : null, clear: !v } }); } catch (e) { notice.fail(e); }
  await load();
}
</script>

<style scoped>
.line { width: 100%; grid-template-columns: 3rem minmax(0, 1fr) minmax(0, 1fr) minmax(0, 1.6fr); text-align: left; cursor: pointer; }
.pickers { display: flex; flex-wrap: wrap; gap: 0.75rem 1rem; margin-top: 1rem; }
.who { flex: 1 1 16rem; max-width: 24rem; }
.roster { display: grid; grid-template-columns: repeat(auto-fill, minmax(12rem, 1fr)); gap: 0.35rem 1.25rem; margin-top: 1.25rem; }
.roster li { display: grid; grid-template-columns: 3rem 1fr; align-items: center; color: var(--ui-text-highlighted); }
.roster .is-off { color: var(--ui-text-muted); }
@media (max-width: 700px) { .line { grid-template-columns: 2.5rem minmax(0, 1fr); } .line > :nth-child(n + 3) { grid-column: 2; } }
</style>
