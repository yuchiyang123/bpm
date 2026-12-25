<template>
  <div>
    <div class="seg" role="radiogroup" :aria-label="label">
      <button type="button" role="radio" class="tool" :aria-checked="!model" @click="model = null">{{ none }}</button>
      <button type="button" role="radio" class="tool" :aria-checked="!!model" @click="model ??= { roles: [], departments: [], people: [] }">{{ tr("指定的人") }}</button>
    </div>
    <div v-if="model" class="box">
      <p class="note">{{ tr("符合任何一項就算。") }}</p>
      <div v-if="departments.length" class="group"><p class="cap">{{ tr("部門") }}</p><label v-for="d in departments" :key="d" class="ck"><input type="checkbox" :checked="model.departments.includes(d)" @change="toggle('departments', d)">{{ d }}</label></div>
      <div class="group"><p class="cap">{{ tr("角色") }}</p><label v-for="r in roles" :key="r.id" class="ck"><input type="checkbox" :checked="model.roles.includes(r.id)" @change="toggle('roles', r.id)">{{ r.name }}</label></div>
      <div class="group"><p class="cap">{{ tr("個別的人") }}</p>
        <span v-for="p in model.people" :key="p.id" class="person">{{ p.name }}<button type="button" class="tool" :aria-label="tr('移除{0}', p.name)" @click="model.people = model.people.filter((x) => x.id !== p.id)">{{ tr("移除") }}</button></span>
        <PersonPicker :key="model.people.length" :model-value="null" :placeholder="tr('加一個人')" class="w-full" @update:model-value="add" />
      </div>
      <p v-if="!model.roles.length && !model.departments.length && !model.people.length" class="error-text">{{ tr("還沒選，現在{0}。", empty) }}</p>
    </div>
  </div>
</template>

<script setup lang="ts">
import type { Audience } from "~/types/bpm";
import type { RefValue } from "~/kit/define";
defineProps<{ label: string; none: string; empty: string }>();
const model = defineModel<Audience | null | undefined>();
const roles = useRoles();
const session = useSession();
const all = ref<string[]>([]);
/** 部門改名或沒人之後還是列出來，才取消得掉。 */
const departments = computed(() => [...new Set([...all.value, ...(model.value?.departments ?? [])])]);
function toggle(key: "roles" | "departments", v: string) {
  const list = model.value![key];
  model.value![key] = list.includes(v) ? list.filter((x) => x !== v) : [...list, v];
}
function add(p?: RefValue | null) { if (p && model.value!.people.every((x) => x.id !== p.id)) model.value!.people = [...model.value!.people, { id: p.id, name: p.name }]; }
onMounted(async () => { try { all.value = await session.api<string[]>("/departments"); } catch { /* 沒有公司資料時就只選角色 */ } });
</script>

<style scoped>
.box { display: grid; gap: 0.75rem; margin-top: 0.6rem; }
.group { display: flex; flex-wrap: wrap; gap: 0 1rem; }
.cap { flex-basis: 100%; font-size: 0.8125rem; color: var(--ui-text-toned); }
.person { display: inline-flex; align-items: center; font-size: 0.9375rem; }
</style>
