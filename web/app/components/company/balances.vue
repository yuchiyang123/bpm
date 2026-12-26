<template>
  <div>
    <input v-model="q" type="search" class="input search" :placeholder="tr('找姓名、編號或部門')" :aria-label="tr('搜尋員工')">
    <p class="note mt-3">{{ tr("一次列出最多 50 位員工的有額度假別。剩餘是今天的數字，「簽核中」已經先從剩餘裡保留。") }}</p>
    <div class="scroll mt-4">
      <table>
        <thead><tr><th>{{ tr("員工") }}</th><th>{{ tr("假別") }}</th><th class="num">{{ tr("剩餘") }}</th><th class="num">{{ tr("今年已請") }}</th><th class="num">{{ tr("簽核中") }}</th><th><span class="sr-only">{{ tr("操作") }}</span></th></tr></thead>
        <tbody>
          <tr v-for="r in rows" :key="`${r.employeeId}-${r.leaveTypeId}`">
            <td><b>{{ r.name }}</b> <span class="note">{{ r.department }}</span></td><td>{{ r.typeName }}<span v-if="r.basis" class="note block">{{ r.basis }}</span></td>
            <td class="num">{{ tr("{0} 天", r.leftDays) }}<span v-if="r.expiring" class="note block">{{ r.expiring }}</span></td><td class="num">{{ r.usedDays || "" }}</td><td class="num">{{ r.heldDays || "" }}</td>
            <td class="num"><button type="button" class="tool" :aria-label="tr('調整{0}的{1}', r.name, r.typeName)" @click="show(r)">{{ tr("調整") }}</button></td>
          </tr>
        </tbody>
      </table>
      <p v-if="ready && !rows.length" class="note mt-4">{{ tr("沒有資料。先在「假別」啟用要有額度的假別。") }}</p>
    </div>

    <UModal v-model:open="open" :title="chosen ? tr('{0}的額度', chosen.name) : ''" :description="tr('依年資給的由系統自動算。這裡發放或扣減是另外加上去，每次都留一筆紀錄。')">
      <template #body>
        <form id="grant" class="grid grid-cols-2 gap-4" @submit.prevent="give">
          <label class="f"><span>{{ tr("假別") }}</span><select v-model="form.leaveTypeId" class="input input--sm"><option v-for="t in quota" :key="t.id" :value="t.id">{{ t.name }}</option></select></label>
          <label class="f"><span>{{ tr("天數，扣減請填負數") }}</span><input v-model.number="form.days" type="number" step="any" class="input input--sm" required></label>
          <label class="f"><span>{{ tr("生效日") }}</span><input v-model="form.validFrom" type="date" class="input input--sm" required></label>
          <label class="f"><span>{{ tr("到期日") }}</span><input v-model="form.validTo" type="date" class="input input--sm" required></label>
          <label class="f col-span-2"><span>{{ tr("原因") }}</span><input v-model.trim="form.note" class="input input--sm" maxlength="200" required></label>
        </form>
        <p v-if="problem" class="error-text mt-3" role="alert">{{ problem }}</p>
        <template v-if="history">
          <h3 class="t-h3 mt-6">{{ tr("發放紀錄") }}</h3>
          <ul class="log"><li v-for="(g, i) in history.grants" :key="i"><span>{{ nameOf(g.leaveTypeId) }} <b class="t-num">{{ g.days > 0 ? "+" : "" }}{{ g.days }}</b> {{ tr("天") }}</span><span class="note">{{ g.validFrom }}～{{ g.validTo }}・{{ g.note }}・{{ g.createdBy }}</span></li></ul>
          <template v-if="history.records.length"><h3 class="t-h3 mt-6">{{ tr("請假紀錄") }}</h3><ul class="log"><li v-for="r in history.records" :key="r.caseId"><span>{{ r.text }}</span><span class="note">{{ { held: tr("簽核中"), approved: tr("已核准"), cancelled: tr("已取消") }[r.state] }}</span></li></ul></template>
        </template>
      </template>
      <template #footer><div class="flex w-full justify-end gap-2"><button type="button" class="btn-ink btn-ink--ghost btn-ink--sm" @click="open = false">{{ tr("關閉") }}</button><button type="submit" form="grant" class="btn-ink btn-ink--sm" :disabled="busy">{{ tr("記一筆") }}</button></div></template>
    </UModal>
  </div>
</template>

<script setup lang="ts">
import type { BalanceRow, Company, Grants } from "~/types/bpm";
const props = defineProps<{ company: Company }>();
const session = useSession();
const notice = useNotice();
const q = ref("");
const rows = ref<BalanceRow[]>([]);
const ready = ref(false);
const open = ref(false);
const busy = ref(false);
const problem = ref("");
const chosen = ref<BalanceRow | null>(null);
const history = ref<Grants | null>(null);
const year = new Date().getFullYear();
const form = reactive({ leaveTypeId: "", days: 1 as number | "", validFrom: `${year}-01-01`, validTo: `${year}-12-31`, note: "" });
const quota = computed(() => props.company.leaveTypes.filter((t) => t.usesQuota));
const nameOf = (id: string) => rows.value.find((r) => r.leaveTypeId === id)?.typeName ?? props.company.leaveTypes.find((t) => t.id === id)?.name ?? id;

let ticket = 0;
async function load() {
  const turn = ++ticket;
  try { const r = await session.api<BalanceRow[]>("/company/balances", { query: { q: q.value || undefined } }); if (turn === ticket) { rows.value = r; ready.value = true; } } catch (e) { notice.fail(e); }
}
watch(q, useDebounceFn(load, 250));
onMounted(load);
const loadHistory = async () => { history.value = await session.api<Grants>("/company/grants", { query: { employeeId: chosen.value!.employeeId } }); };
async function show(r: BalanceRow) {
  chosen.value = r;
  history.value = null;
  problem.value = "";
  Object.assign(form, { leaveTypeId: r.leaveTypeId, days: 1, note: "" });
  open.value = true;
  try { await loadHistory(); } catch (e) { problem.value = (e as Error).message; }
}
async function give() {
  busy.value = true;
  try {
    await session.api("/company/grants", { method: "POST", body: { ...form, employeeId: chosen.value!.employeeId } });
    problem.value = "";
    form.note = "";
    notice.ok(tr("額度記好了"));
    await Promise.all([loadHistory(), load()]);
  } catch (e) { problem.value = (e as Error).message; } finally { busy.value = false; }
}
</script>

<style scoped>
.search { max-width: 28rem; }
.scroll { position: relative; overflow-x: auto; border: 1px solid var(--ui-border); border-radius: 0.5rem; background: var(--ui-bg-elevated); }
thead { background: var(--ui-bg-muted); }
th:first-child, td:first-child { padding-left: 1.25rem; }
.scroll > .note { padding: 0 1.25rem 1rem; }
table { width: 100%; min-width: 34rem; font-variant-numeric: tabular-nums; }
th { font-size: 0.8125rem; font-weight: 500; text-align: left; color: var(--ui-text-muted); }
th, td { padding: 0.45rem 0.75rem 0.45rem 0; border-bottom: 1px solid var(--ui-border); }
td b { font-weight: 600; color: var(--ui-text-highlighted); }
.num { text-align: right; padding-right: 0.5rem; }
.log { font-size: 0.9375rem; }
.log li { display: flex; flex-wrap: wrap; justify-content: space-between; gap: 0 1rem; padding: 0.4rem 0; border-bottom: 1px solid var(--ui-border); }
</style>
