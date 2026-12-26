<template>
  <UModal v-model:open="open" :title="title" :description="tr('部門、角色和人可以一起選，符合任何一項就算。')" :ui="{ content: 'max-w-2xl' }">
    <template #body>
      <div class="tabs" role="tablist" :aria-label="tr('選擇方式')">
        <button type="button" role="tab" class="tab" :aria-selected="tab === 'org'" @click="tab = 'org'">{{ tr("組織圖") }}</button>
        <button type="button" role="tab" class="tab" :aria-selected="tab === 'roles'" @click="tab = 'roles'">{{ tr("角色") }}</button>
      </div>
      <input v-if="tab === 'org'" v-model="q" type="search" class="input input--sm mt-3" :placeholder="tr('找部門、姓名或編號')" :aria-label="tr('找部門、姓名或編號')">
      <div class="list mt-2" role="tabpanel">
        <template v-if="tab === 'org'">
          <p v-if="problem" class="error-text mt-3">{{ problem }}</p>
          <p v-else-if="units && !tree.length" class="note mt-3">{{ q ? tr("沒有符合的部門或人。") : tr("還沒有員工資料，先用角色選。") }}</p>
          <ul v-else><DesignOrgUnit v-for="u in tree" :key="u.name" :unit="u" :picked="draft" :searching="!!q.trim()" @unit="toggleUnits" @person="togglePerson" /></ul>
        </template>
        <label v-for="r in roles" v-else :key="r.id" class="ck role"><input type="checkbox" :checked="draft.roles.includes(r.id)" @change="draft.roles = flip(draft.roles, r.id)"><span>{{ r.name }}</span><span class="note">{{ holders[r.id] }}</span></label>
      </div>
      <div class="chosen">
        <p class="cap">{{ tr("已選") }}</p>
        <p v-if="!chosen.length" class="note">{{ tr("還沒選") }}</p>
        <span v-for="x in chosen" :key="x.kind + x.id" class="chip">{{ x.name }}<button type="button" class="tool" :aria-label="tr('移除{0}', x.name)" @click="drop(x)">{{ tr("移除") }}</button></span>
      </div>
    </template>
    <template #footer><div class="flex w-full justify-end gap-2"><button type="button" class="btn-ink btn-ink--ghost btn-ink--sm" @click="open = false">{{ tr("取消") }}</button><button type="button" class="btn-ink btn-ink--sm" :disabled="!chosen.length" @click="done">{{ tr("確定") }}</button></div></template>
  </UModal>
</template>

<script setup lang="ts">
// 從組織圖或角色選一群人。按確定才改，選到一半不會先生效。
import type { Audience, OrgUnit, RoleMembers } from "~/types/bpm";
const props = defineProps<{ title: string; value?: Audience | null }>();
const emit = defineEmits<{ done: [Audience] }>();
const open = defineModel<boolean>("open", { required: true });
const session = useSession();
const roles = useRoles();
const tab = ref<"org" | "roles">("org");
const q = ref("");
const problem = ref("");
const units = ref<OrgUnit[] | null>(null);
const holders = ref<Record<string, string>>({});
const blank = (): Audience => ({ roles: [], departments: [], people: [] });
const draft = ref<Audience>(blank());

watch(open, async (on) => {
  if (!on) return;
  draft.value = props.value ? { roles: [...props.value.roles], departments: [...props.value.departments], people: [...props.value.people] } : blank();
  q.value = "";
  problem.value = "";
  session.api<RoleMembers>("/role-members").then((r) => (holders.value = Object.fromEntries(r.roles.map((x) => [x.id, x.people.filter((p) => p.active).slice(0, 5).map((p) => p.name).join(tr("、"))])))).catch(() => { /* 只是輔助，看不到名字還是能選 */ });
  try { units.value = await session.api<OrgUnit[]>("/org"); } catch (e) { problem.value = (e as Error).message; }
});
const tree = computed(() => orgTree(units.value ?? [], q.value));
const chosen = computed(() => audienceLabels(draft.value, roles.value));
const flip = (list: string[], v: string) => (list.includes(v) ? list.filter((x) => x !== v) : [...list, v]);
function toggleUnits(names: string[], on: boolean) {
  const rest = draft.value.departments.filter((d) => !names.includes(d));
  draft.value.departments = on ? [...rest, ...names] : rest;
}
function togglePerson(p: { id: string; name: string }) {
  const list = draft.value.people;
  draft.value.people = list.some((x) => x.id === p.id) ? list.filter((x) => x.id !== p.id) : [...list, { id: p.id, name: p.name }];
}
function drop(x: { kind: keyof Audience; id: string }) {
  if (x.kind === "people") draft.value.people = draft.value.people.filter((p) => p.id !== x.id);
  else draft.value[x.kind] = draft.value[x.kind].filter((v) => v !== x.id);
}
function done() { emit("done", draft.value); open.value = false; }
</script>

<style scoped>
.list { height: min(24rem, 45svh); overflow-y: auto; padding: 0.25rem; }
.role { display: flex; gap: 0.5rem; }
.chosen { display: flex; flex-wrap: wrap; align-items: center; gap: 0 1rem; max-height: 8rem; margin-top: 0.75rem; padding-top: 0.75rem; overflow-y: auto; border-top: 1px solid var(--ui-border); }
.cap { flex-basis: 100%; font-size: 0.8125rem; color: var(--ui-text-toned); }
.chip { display: inline-flex; align-items: center; font-size: 0.9375rem; }
</style>
