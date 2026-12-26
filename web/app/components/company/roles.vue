<template>
  <div>
    <input v-model="q" type="search" class="input search" :placeholder="tr('找角色或人')" :aria-label="tr('找角色或人')">
    <p v-if="data && !shown.length" class="note mt-6">{{ tr("沒有符合的角色或人。") }}</p>
    <div v-else-if="data" class="rows mt-4">
      <div class="row row-head line" aria-hidden="true"><span>{{ tr("角色") }}</span><span>{{ tr("有這個角色的人") }}</span></div>
      <button v-for="r in shown" :key="r.id" type="button" class="row line" @click="edit(r)">
        <span class="row-title">{{ r.name }}</span>
        <span v-if="names(r)">{{ names(r) }}</span>
        <span v-else-if="r.waiting" class="error-text">{{ tr("沒有人，有 {0} 件在等", r.waiting) }}</span>
        <span v-else class="note">{{ tr("沒有人") }}</span>
      </button>
    </div>
    <details v-if="data?.changes.length" class="log">
      <summary>{{ tr("異動紀錄") }}</summary>
      <ul>
        <li v-for="c in data.changes" :key="c.id"><time class="note t-num" :datetime="c.at">{{ formatTime(c.at) }}</time><span>{{ c.added ? tr("{0} 把 {1} 加入「{2}」", c.byName, c.name, c.role) : tr("{0} 把 {1} 移出「{2}」", c.byName, c.name, c.role) }}</span></li>
      </ul>
    </details>

    <UModal v-model:open="open" :title="role?.name" :description="tr('有這個角色的人，都能處理交給這個角色的關卡。')">
      <template #body>
        <ul v-if="people.length" class="people">
          <li v-for="p in people" :key="p.key">
            <span><b>{{ p.name }}</b> <span class="note">{{ [p.department, p.employeeId ?? p.userId, !p.active && tr("已離職")].filter(Boolean).join(" ") }}</span></span>
            <span v-if="p.fixed" class="note">{{ tr("設定檔指定") }}</span>
            <button v-else type="button" class="tool" :aria-label="tr('移除{0}', p.name)" @click="drop(p)">{{ tr("移除") }}</button>
          </li>
        </ul>
        <p v-else class="note">{{ tr("沒有人") }}</p>
        <PersonPicker :key="added.length" :model-value="null" :placeholder="tr('加一個人')" class="mt-3" @update:model-value="add" />
        <p v-if="losing" class="error-text mt-3">{{ tr("儲存後你就不是流程管理員了，不能再進來改。") }}</p>
        <p v-if="problem" class="error-text mt-3" role="alert">{{ problem }}</p>
      </template>
      <template #footer><div class="flex w-full justify-end gap-2"><button type="button" class="btn-ink btn-ink--ghost btn-ink--sm" @click="open = false">{{ tr("取消") }}</button><button type="button" class="btn-ink btn-ink--sm" :disabled="busy || (!added.length && !removed.length)" @click="save">{{ tr("儲存") }}</button></div></template>
    </UModal>
  </div>
</template>

<script setup lang="ts">
// 誰有哪些角色。只有流程管理員看得到這一頁。
import type { RoleHolder, RoleMembers } from "~/types/bpm";
import type { RefValue } from "~/kit/define";
const session = useSession();
const notice = useNotice();
const data = ref<RoleMembers | null>(null);
const q = ref("");
const open = ref(false);
const busy = ref(false);
const problem = ref("");
type RoleRow = RoleMembers["roles"][number];
const role = ref<RoleRow | null>(null);
const added = ref<RefValue[]>([]);
const removed = ref<string[]>([]);

const names = (r: RoleRow) => {
  const all = r.people.filter((p) => p.active).map((p) => p.name);
  const some = all.slice(0, 5).join(tr("、"));
  return all.length > 5 ? tr("{0} 等 {1} 人", some, all.length) : some;
};
const shown = computed(() => {
  const text = q.value.trim().toLowerCase();
  return (data.value?.roles ?? []).filter((r) => !text || r.name.toLowerCase().includes(text) || r.people.some((p) => p.name.toLowerCase().includes(text) || p.employeeId?.toLowerCase().includes(text)));
});
type Shown = RoleHolder & { key: string; isNew?: boolean };
const people = computed<Shown[]>(() => [
  ...(role.value?.people ?? []).filter((p) => !removed.value.includes(p.userId)).map((p) => ({ ...p, key: p.userId })),
  ...added.value.map((p) => ({ key: `+${p.id}`, userId: "", name: p.name, employeeId: p.id, department: "", active: true, fixed: false, isNew: true })),
]);
const losing = computed(() => role.value?.id === "designer" && removed.value.includes(session.me?.id ?? ""));

async function load() {
  try { data.value = await session.api<RoleMembers>("/role-members"); } catch (e) { notice.fail(e); }
}
onMounted(load);
function edit(r: RoleRow) { role.value = r; added.value = []; removed.value = []; problem.value = ""; open.value = true; }
function add(p?: RefValue | null) {
  if (!p) return;
  const old = role.value!.people.find((x) => x.employeeId === p.id);
  if (old) removed.value = removed.value.filter((u) => u !== old.userId);
  else if (added.value.every((x) => x.id !== p.id)) added.value = [...added.value, { id: p.id, name: p.name }];
}
function drop(p: Shown) {
  if (p.isNew) added.value = added.value.filter((x) => x.id !== p.employeeId);
  else removed.value = [...removed.value, p.userId];
}
async function save() {
  busy.value = true;
  problem.value = "";
  const mine = losing.value;
  try {
    await session.api(`/role-members/${encodeURIComponent(role.value!.id)}`, { method: "PUT", body: { add: added.value.map((p) => p.id), remove: removed.value } });
    open.value = false;
    notice.ok(tr("角色存好了"));
    // 可能改到自己的角色：選單和待辦要跟著變
    session.users = [];
    await session.load();
    if (!mine) await load();
  } catch (e) { problem.value = (e as Error).message; } finally { busy.value = false; }
}
</script>

<style scoped>
.search { max-width: 28rem; }
.line { width: 100%; grid-template-columns: minmax(0, 12rem) minmax(0, 1fr); text-align: left; cursor: pointer; }
.people li { display: flex; align-items: center; justify-content: space-between; gap: 1rem; min-height: 2.75rem; border-bottom: 1px solid var(--ui-border); }
.log { margin-top: 1.5rem; }
.log summary { font-size: 0.9375rem; font-weight: 600; color: var(--ui-text-highlighted); cursor: pointer; }
.log li { display: flex; flex-wrap: wrap; gap: 0 1rem; padding: 0.35rem 0; font-size: 0.9375rem; }
@media (max-width: 700px) { .line { grid-template-columns: minmax(0, 1fr); } }
</style>
