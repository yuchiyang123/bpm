<template>
  <UPopover v-model:open="open" :content="{ align: 'end', sideOffset: 8 }">
    <button class="who" :aria-label="tr('目前身分：{0}，{1}。切換身分', session.me?.name, session.title)">
      <span class="who-name">{{ session.me?.name || tr("選擇身分") }}</span>
      <span class="who-title">{{ session.title }}</span>
      <span class="who-caret" aria-hidden="true" />
    </button>
    <template #content>
      <div class="who-panel">
        <p class="who-note">{{ tr("測試用：選一個人，用他的身分操作。") }}</p>
        <UInput v-model="q" class="who-search" :placeholder="tr('找員工：姓名、編號或部門')" :aria-label="tr('找員工：姓名、編號或部門')" />
        <ul>
          <li v-for="u in found ?? session.users" :key="u.id">
            <button class="who-item" :aria-current="u.id === session.me?.id || undefined" @click="pick(u)">
              <span>{{ u.name }}</span><span class="who-role">{{ u.title }}</span>
            </button>
          </li>
        </ul>
        <p v-if="found && !found.length" class="who-note">{{ tr("找不到這個人") }}</p>
      </div>
    </template>
  </UPopover>
</template>

<script setup lang="ts">
import type { DevUser } from "~/types/bpm";
const session = useSession();
const open = ref(false);
const q = ref("");
const found = ref<DevUser[] | null>(null);
let timer: ReturnType<typeof setTimeout>;
watch(q, (text) => {
  clearTimeout(timer);
  if (!text.trim()) { found.value = null; return; }
  timer = setTimeout(async () => {
    const list = await session.api<DevUser[]>("/dev/users", { query: { q: text } }).catch(() => []);
    if (q.value === text) found.value = list;
  }, 200);
});
const pick = async (u: DevUser) => {
  open.value = false;
  q.value = "";
  if (!session.users.some((x) => x.id === u.id)) session.users.push(u);
  await session.switchTo(u.id);
};
</script>

<style scoped>
.who { display: inline-flex; align-items: center; gap: 0.5rem; min-height: 2.75rem; padding: 0 0.75rem; border-radius: var(--radius-pill); font-size: 0.875rem; cursor: pointer; white-space: nowrap; transition: background-color var(--duration-hover) ease; }
.who-name { font-weight: 600; color: var(--ui-text-highlighted); }
.who-title { color: var(--ui-text-muted); }
.who-caret { width: 0.4rem; height: 0.4rem; border: solid var(--ui-text-muted); border-width: 0 1.5px 1.5px 0; transform: translateY(-2px) rotate(45deg); transition: transform var(--duration-spring) var(--ease-spring); }
.who[data-state="open"] .who-caret { transform: translateY(1px) rotate(225deg); }
.who-panel { width: 17rem; max-height: min(34rem, 75svh); overflow-y: auto; padding: 0.5rem; }
.who-search { width: 100%; padding: 0 0.6rem 0.5rem; }
.who-note { padding: 0.35rem 0.6rem 0.5rem; font-size: 0.8125rem; color: var(--ui-text-muted); }
.who-item { display: flex; justify-content: space-between; width: 100%; min-height: 2.5rem; align-items: center; padding: 0 0.6rem; border-radius: var(--ui-radius); font-size: 0.9375rem; cursor: pointer; }
.who-item[aria-current] { background: var(--ui-bg-accented); font-weight: 600; }
.who-role { font-size: 0.8125rem; font-weight: 400; color: var(--ui-text-muted); }
@media (hover: hover) { .who:hover { background: var(--ui-bg-accented); } .who-item:hover { background: var(--ui-bg-muted); } }
/* 手機放不下：職稱在展開的清單裡看得到 */
@media (max-width: 480px) { .who { padding: 0 0.5rem; } .who-title { display: none; } }
</style>
