<template>
  <div>
    <div class="top">
      <div class="flex items-center gap-2">
        <button type="button" class="tool" :aria-label="tr('前一年')" @click="year--">←</button>
        <h2 class="t-h2 t-num">{{ year }}</h2>
        <button type="button" class="tool" :aria-label="tr('後一年')" @click="year++">→</button>
      </div>
      <fieldset class="week"><legend class="sr-only">{{ tr("每週固定休假") }}</legend><span class="note">{{ tr("每週固定休") }}</span>
        <label v-for="(d, i) in WEEK" :key="d" class="ck"><input type="checkbox" :checked="off.has(i)" @change="toggle(i)">{{ d }}</label>
      </fieldset>
    </div>
    <p v-if="ready && !days.size" class="note mt-3">{{ tr("這一年還沒有假日資料，現在只會扣掉每週固定休假。可以到「匯入」放入人事行政總處的辦公日曆。") }}</p>
    <p class="note mt-3">{{ tr("藍色是國定假日，灰色是每週固定休，有框線的是補班。點一天就能修改。已經送出的案件不會重算。") }}</p>

    <div class="sheet year mt-4">
      <section v-for="m in 12" :key="m">
        <h3 class="t-num">{{ tr("{0} 月", m) }}</h3>
        <div class="month">
          <span v-for="d in WEEK" :key="d" class="wd" aria-hidden="true">{{ d }}</span>
          <button v-for="d in monthDays(m)" :key="d.date" type="button" :style="d.day === 1 ? { gridColumnStart: d.week + 1 } : undefined" class="t-num" :class="{ 'is-off': !d.work, 'is-makeup': d.work && off.has(d.week), 'is-named': d.name }" :aria-label="tr('{0} 月 {1} 日，{2}{3}', m, d.day, d.work ? tr('上班') : tr('放假'), d.name ? tr('，{0}', d.name) : '')" :title="d.name || undefined" @click="pick(d)">{{ d.day }}</button>
        </div>
      </section>
    </div>

    <UModal v-model:open="open" :title="chosen?.date ?? ''" :description="tr('改了只影響之後送出的申請。')">
      <template #body>
        <form id="day" class="grid gap-4" @submit.prevent="save">
          <div class="seg justify-self-start" role="radiogroup" :aria-label="tr('這一天')"><button type="button" role="radio" class="tool" :aria-checked="!work" @click="work = false">{{ tr("放假") }}</button><button type="button" role="radio" class="tool" :aria-checked="work" @click="work = true">{{ tr("上班") }}</button></div>
          <label class="f"><span>{{ tr("名稱") }}</span><input v-model.trim="name" class="input" maxlength="100" :placeholder="tr('例如：公司旅遊')"></label>
        </form>
      </template>
      <template #footer>
        <div class="flex w-full justify-end gap-2">
          <button v-if="chosen && days.has(chosen.date)" type="button" class="tool mr-auto" @click="clear">{{ tr("恢復成一般日子") }}</button>
          <button type="button" class="btn-ink btn-ink--ghost btn-ink--sm" @click="open = false">{{ tr("取消") }}</button><button type="submit" form="day" class="btn-ink btn-ink--sm">{{ tr("儲存") }}</button>
        </div>
      </template>
    </UModal>
  </div>
</template>

<script setup lang="ts">
import type { CalendarDay, Company } from "~/types/bpm";
const props = defineProps<{ company: Company }>();
const emit = defineEmits<{ changed: [] }>();
const session = useSession();
const notice = useNotice();
const year = ref(new Date().getFullYear());
const days = ref(new Map<string, CalendarDay>());
const ready = ref(false);
const off = computed(() => new Set(props.company.setting.weeklyOff.split(",").filter(Boolean).map(Number)));

type Day = { date: string; day: number; week: number; work: boolean; name: string };
const monthDays = (m: number): Day[] => Array.from({ length: new Date(year.value, m, 0).getDate() }, (_, i) => {
  const date = `${year.value}-${String(m).padStart(2, "0")}-${String(i + 1).padStart(2, "0")}`;
  const week = new Date(year.value, m - 1, i + 1).getDay();
  const own = days.value.get(date);
  return { date, day: i + 1, week, work: own ? own.isWorkday : !off.value.has(week), name: own?.name ?? "" };
});
async function load() {
  const y = year.value;
  try { const r = await session.api<CalendarDay[]>("/company/calendar", { query: { year: y } }); if (y === year.value) { days.value = new Map(r.map((d) => [d.date, d])); ready.value = true; } } catch (e) { notice.fail(e); }
}
watch(year, () => { ready.value = false; days.value = new Map(); load(); });
onMounted(load);

const open = ref(false);
const chosen = ref<Day | null>(null);
const work = ref(false);
const name = ref("");
function pick(d: Day) { chosen.value = d; work.value = d.work; name.value = d.name; open.value = true; }
async function act(run: () => Promise<unknown>, done: string) {
  try { await run(); open.value = false; notice.ok(done); await load(); } catch (e) { notice.fail(e); }
}
const save = () => act(() => session.api("/company/calendar", { method: "PUT", body: { date: chosen.value!.date, isWorkday: work.value, name: name.value } }), tr("日曆改好了"));
const clear = () => act(() => session.api(`/company/calendar/${chosen.value!.date}`, { method: "DELETE" }), tr("恢復了"));
async function toggle(i: number) {
  const next = new Set(off.value);
  if (!next.delete(i)) next.add(i);
  try { await session.api("/company/setting", { method: "PUT", body: { ...props.company.setting, weeklyOff: [...next].join(",") } }); } catch (e) { notice.fail(e); }
  emit("changed");
}
</script>

<style scoped>
.top { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 0.75rem 2rem; }
.week { display: flex; flex-wrap: wrap; align-items: center; gap: 0.2rem 0.9rem; }
.year { display: grid; grid-template-columns: repeat(auto-fill, minmax(15.5rem, 1fr)); gap: 2rem 2.25rem; }
h3 { margin-bottom: 0.4rem; font-weight: 600; color: var(--ui-text-highlighted); }
.month { display: grid; grid-template-columns: repeat(7, 1fr); gap: 2px; }
.wd { text-align: center; font-size: 0.75rem; color: var(--ui-text-muted); }
.month button { position: relative; aspect-ratio: 1; min-height: 2rem; border: 1px solid transparent; border-radius: 5px; font-size: 0.875rem; color: var(--ui-text); cursor: pointer; }
.month .is-off { background: var(--ui-bg-accented); color: var(--ui-text-muted); }
.month .is-off.is-named { background: color-mix(in oklab, var(--ui-primary) 16%, transparent); color: var(--ui-primary); font-weight: 600; }
.month .is-makeup { border-color: var(--ui-text-highlighted); font-weight: 600; }
@media (hover: hover) { .month button:hover { border-color: var(--ui-text-highlighted); } }
</style>
