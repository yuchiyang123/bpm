<template>
  <div class="who">
    <USelectMenu v-model="picked" v-model:search-term="q" v-model:open="open" :items="items" by="id" ignore-filter :placeholder="placeholder || tr('選一個人')" :search-input="{ placeholder: tr('找姓名、編號或部門') }" size="xl" class="w-full min-w-0 menu" v-bind="$attrs">
      <template #empty>{{ problem || (busy ? tr("讀取中") : tr("沒有符合的人")) }}</template>
    </USelectMenu>
    <button v-if="model" type="button" class="tool" @click="model = null">{{ tr("清除") }}</button>
  </div>
</template>

<script setup lang="ts">
// 從公司的員工名單找人。輸入文字就請後端搜尋，一次最多 50 位。
import type { Person } from "~/types/bpm";
import type { RefValue } from "~/kit/define";
defineOptions({ inheritAttrs: false });
defineProps<{ placeholder?: string }>();
const model = defineModel<RefValue | null>();
const session = useSession();
const q = ref("");
const open = ref(false);
const busy = ref(false);
const problem = ref("");
const people = ref<Person[]>([]);
const items = computed(() => people.value.map((p) => ({ id: p.id, name: p.name, label: `${p.name}　${[p.department, p.title].filter(Boolean).join(" ")}` })));
const picked = computed({
  get: () => (model.value ? { ...model.value, label: model.value.name } : undefined),
  set: (v) => (model.value = v ? { id: v.id, name: v.name } : null),
});
let ticket = 0;
async function load() {
  const turn = ++ticket;
  busy.value = true;
  try { const r = await session.api<Person[]>("/people", { query: { q: q.value || undefined } }); if (turn === ticket) { people.value = r; problem.value = ""; } }
  catch (e) { if (turn === ticket) problem.value = (e as Error).message; }
  finally { if (turn === ticket) busy.value = false; }
}
watch(q, useDebounceFn(load, 200));
watch(open, (v) => { if (v) load(); });
</script>

<style scoped>
.who { display: flex; align-items: center; gap: 0.25rem; }
.who :deep(.menu) { min-height: 2.75rem; background: var(--ui-bg-elevated); }
</style>
