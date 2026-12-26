<template>
  <div>
    <div class="top">
      <input v-model="q" type="search" class="input" :placeholder="tr('找姓名、編號、部門或職稱')" :aria-label="tr('搜尋員工')">
      <button type="button" class="btn-ink btn-ink--sm" @click="edit()">{{ tr("新增員工") }}</button>
    </div>
    <p v-if="data && data.total > data.items.length" class="note mt-3">{{ tr("共 {0} 位，只列出前 {1} 位，請用搜尋縮小範圍。", data.total, data.items.length) }}</p>
    <p v-if="data && !data.items.length" class="note mt-6">{{ q ? tr("沒有符合的員工。") : tr("還沒有員工，可以從「匯入」一次放進來。") }}</p>
    <div v-else class="rows mt-4">
      <div class="row row-head line" aria-hidden="true"><span>{{ tr("編號") }}</span><span>{{ tr("姓名") }}</span><span>{{ tr("部門") }}</span><span>{{ tr("直屬主管") }}</span><span>{{ tr("簽核代理人") }}</span></div>
      <button v-for="e in data?.items" :key="e.id" type="button" class="row line" @click="edit(e)">
        <span class="t-num note">{{ e.id }}</span>
        <span><span class="row-title">{{ e.name }}</span><span class="note block">{{ e.title }}{{ e.active ? "" : tr("・已離職") }}</span></span>
        <span>{{ e.department }}</span>
        <span>{{ e.managerName ?? "" }}</span>
        <span>{{ e.delegateName ?? "" }}</span>
      </button>
    </div>

    <UModal v-model:open="open" :title="isNew ? tr('新增員工') : form.name" :description="tr('主管用來決定請假由誰簽。代理人在主管請假期間，或你指定的日期內，可以代簽。')">
      <template #body>
        <form id="employee" class="grid2" @submit.prevent="save">
          <div class="photo wide">
            <PersonAvatar :user="form.userId" :name="form.name || '?'" :photo-id="form.photoId" :preview="preview" :size="56" />
            <label class="btn-ink btn-ink--ghost btn-ink--sm pickphoto">{{ tr("選頭像") }}<input type="file" accept="image/*" :disabled="busy" @change="pickPhoto"></label>
            <button v-if="form.photoId" type="button" class="tool" @click="form.photoId = null; preview = ''">{{ tr("移除") }}</button>
          </div>
          <label class="f"><span>{{ tr("員工編號") }}</span><input v-model.trim="form.id" class="input input--sm" :disabled="!isNew" required maxlength="50"></label>
          <label class="f"><span>{{ tr("姓名") }}</span><input v-model.trim="form.name" class="input input--sm" required maxlength="100"></label>
          <label class="f"><span>{{ tr("部門") }}</span><input v-model.trim="form.department" class="input input--sm" maxlength="100"></label>
          <label class="f"><span>{{ tr("職稱") }}</span><input v-model.trim="form.title" class="input input--sm" maxlength="100"></label>
          <div class="f"><span>{{ tr("直屬主管") }}</span><PersonPicker :model-value="ref_('manager')" @update:model-value="setRef('manager', $event)" /></div>
          <div class="f"><span>{{ tr("簽核代理人") }}</span><PersonPicker :model-value="ref_('delegate')" @update:model-value="setRef('delegate', $event)" /></div>
          <label class="f"><span>{{ tr("代理從") }}</span><input v-model="form.delegateFrom" type="date" class="input input--sm" :disabled="!form.delegateId"></label>
          <label class="f"><span>{{ tr("代理到") }}</span><input v-model="form.delegateTo" type="date" class="input input--sm" :disabled="!form.delegateId"></label>
          <label class="f"><span>{{ tr("到職日") }}</span><input v-model="form.hireDate" type="date" class="input input--sm"></label>
          <label class="f"><span>{{ tr("年資起算日（和到職日不同才填）") }}</span><input v-model="form.seniorityDate" type="date" class="input input--sm"></label>
          <label class="f"><span>{{ tr("最後工作日（離職才填）") }}</span><input v-model="form.endDate" type="date" class="input input--sm"></label>
          <label class="f"><span>{{ tr("每週工時（部分工時才填）") }}</span><input v-model.number="form.weeklyHours" type="number" min="0.5" max="60" step="0.5" class="input input--sm" :placeholder="tr('空白就是全時')"></label>
          <label class="f"><span>{{ tr("固定班別") }}</span><select v-model="form.shiftId" class="input input--sm"><option :value="null">{{ tr("公司預設") }}</option><option v-for="s in company.shifts" :key="s.id" :value="s.id">{{ s.name }}</option></select></label>
          <label class="f"><span>{{ tr("登入帳號") }}</span><input v-model.trim="form.userId" class="input input--sm" :placeholder="tr('空白就用員工編號')" maxlength="100"></label>
          <label class="f"><span>Email</span><input v-model.trim="form.email" type="email" class="input input--sm" maxlength="200"></label>
          <label class="f"><span>{{ tr("分機") }}</span><input v-model.trim="form.extension" class="input input--sm" maxlength="20"></label>
          <label class="ck"><input v-model="form.active" type="checkbox">{{ tr("在職") }}</label>
          <p v-if="form.weeklyHours" class="note wide">{{ tr("特休照每週工時的比例給。固定班別要選他實際上班的時間；不是每天都上班的人，要在班表排休，請假天數才會對。") }}</p>
          <dl v-if="Object.keys(form.custom).length" class="extra"><template v-for="(v, k) in form.custom" :key="k"><dt>{{ k }}</dt><dd>{{ v }}</dd></template></dl>
        </form>
        <p v-if="problem" class="error-text mt-3" role="alert">{{ problem }}</p>
      </template>
      <template #footer><div class="flex w-full justify-end gap-2"><button v-if="!isNew && session.me?.features.includes('leave')" type="button" class="tool mr-auto" @click="open = false; settling = true">{{ tr("離職結算") }}</button><button type="button" class="btn-ink btn-ink--ghost btn-ink--sm" @click="open = false">{{ tr("取消") }}</button><button type="submit" form="employee" class="btn-ink btn-ink--sm" :disabled="busy">{{ tr("儲存") }}</button></div></template>
    </UModal>
    <CompanySettle v-model:open="settling" :person="form" />
  </div>
</template>

<script setup lang="ts">
import type { Company, Employee, FileValue } from "~/types/bpm";
import type { RefValue } from "~/kit/define";
defineProps<{ company: Company }>();
const session = useSession();
const notice = useNotice();
const q = ref("");
const data = ref<{ total: number; items: Employee[] } | null>(null);
const open = ref(false);
const settling = ref(false);
const isNew = ref(false);
const busy = ref(false);
const problem = ref("");
const blank = (): Employee => ({ id: "", userId: "", name: "", department: "", title: "", email: "", extension: "", photoId: null, active: true, custom: {}, managerId: null, delegateId: null, delegateFrom: null, delegateTo: null, hireDate: null, seniorityDate: null, endDate: null, weeklyHours: null, shiftId: null });
const form = ref<Employee>(blank());

const preview = ref("");
async function pickPhoto(e: Event) {
  const input = e.target as HTMLInputElement;
  const file = input.files?.[0];
  input.value = "";
  if (!file) return;
  busy.value = true;
  problem.value = "";
  try {
    const small = await squarePhoto(file).catch(() => { throw new Error(tr("看不懂這張圖片，請換 JPG 或 PNG。")); });
    const body = new FormData();
    body.append("file", small);
    form.value.photoId = (await session.api<FileValue>("/files", { method: "POST", body })).id;
    preview.value = URL.createObjectURL(small);
  } catch (x) { problem.value = (x as Error).message; } finally { busy.value = false; }
}

let ticket = 0;
async function load() {
  const turn = ++ticket;
  try { const r = await session.api<{ total: number; items: Employee[] }>("/company/employees", { query: { q: q.value || undefined } }); if (turn === ticket) data.value = r; } catch (e) { notice.fail(e); }
}
watch(q, useDebounceFn(load, 200));
onMounted(load);

function edit(e?: Employee) {
  isNew.value = !e;
  form.value = { ...blank(), ...(e ? JSON.parse(JSON.stringify(e)) : {}) };
  problem.value = "";
  preview.value = "";
  open.value = true;
}
const ref_ = (k: "manager" | "delegate"): RefValue | null => (form.value[`${k}Id`] ? { id: form.value[`${k}Id`]!, name: form.value[`${k}Name`] ?? form.value[`${k}Id`]! } : null);
const setRef = (k: "manager" | "delegate", v?: RefValue | null) => { form.value[`${k}Id`] = v?.id ?? null; form.value[`${k}Name`] = v?.name; };
async function save() {
  busy.value = true;
  const f = form.value;
  const off = !f.delegateId;
  try {
    await session.api(`/company/employees/${encodeURIComponent(f.id)}`, { method: "PUT", body: { ...f, delegateFrom: off ? null : f.delegateFrom || null, delegateTo: off ? null : f.delegateTo || null, hireDate: f.hireDate || null, seniorityDate: f.seniorityDate || null, endDate: f.endDate || null, weeklyHours: Number(f.weeklyHours) || null } });
    open.value = false;
    notice.ok(tr("員工資料存好了"));
    await load();
  } catch (e) { problem.value = (e as Error).message; } finally { busy.value = false; }
}
</script>

<style scoped>
.top { display: flex; flex-wrap: wrap; gap: 0.75rem; }
.top .input { flex: 1 1 16rem; max-width: 28rem; }
.line { width: 100%; grid-template-columns: 5rem minmax(0, 1.4fr) minmax(0, 1.2fr) minmax(0, 0.8fr) minmax(0, 0.8fr); text-align: left; cursor: pointer; }
.grid2 { display: grid; grid-template-columns: 1fr 1fr; gap: 0.85rem 1rem; }
.wide { grid-column: 1 / -1; }
.photo { display: flex; align-items: center; gap: 0.75rem; }
.pickphoto { position: relative; }
.pickphoto:has(:focus-visible) { outline: 2px solid var(--ui-primary); outline-offset: 2px; }
.pickphoto input { position: absolute; inset: 0; opacity: 0; cursor: pointer; }
.extra { grid-column: 1 / -1; display: grid; grid-template-columns: auto 1fr; gap: 0.2rem 1rem; padding-top: 0.75rem; border-top: 1px solid var(--ui-border); font-size: 0.875rem; }
.extra dt { color: var(--ui-text-muted); }
@media (max-width: 700px) { .line { grid-template-columns: 4rem minmax(0, 1fr); } .line > :nth-child(n + 3) { grid-column: 2; } .line > :empty { display: none; } }
@media (max-width: 480px) { .grid2 { grid-template-columns: 1fr; } }
</style>
