<template>
  <div class="pc">
    <PersonAvatar :user="user" :name="name" :photo-id="info?.photoId" :size="52" />
    <div class="min-w-0">
      <p class="pc-name">{{ card?.name ?? name }}</p>
      <p class="note">{{ [info?.department, info?.title].filter(Boolean).join("・") }}</p>
      <p v-if="card" class="pc-on" :class="{ 'is-on': card.online }">{{ !card.active ? tr("已離職") : card.online ? tr("在線") : tr("離線") }}</p>
    </div>
    <p v-if="problem" class="error-text pc-all" role="alert">{{ problem }}</p>
    <dl v-else class="pc-all">
      <dt>{{ tr("工號") }}</dt><dd>{{ info?.id }}</dd>
      <dt>{{ tr("最近登入") }}</dt><dd>{{ !card ? "…" : card.loginAt ? formatTime(card.loginAt) : tr("還沒登入過") }}</dd>
      <dt>{{ tr("分機") }}</dt><dd>{{ !card ? "…" : card.extension || tr("沒有填") }}</dd>
      <dt>Email</dt><dd><a v-if="card?.email" class="link-ink" :href="`mailto:${card.email}`">{{ card.email }}</a><template v-else>{{ card ? tr("沒有填") : "…" }}</template></dd>
    </dl>
  </div>
</template>

<script setup lang="ts">
// 打開時才去拿，在線和登入時間才是最新的。
import type { CasePerson, PersonCard } from "~/types/bpm";
const props = defineProps<{ user: string; name: string; info?: CasePerson }>();
const session = useSession();
const card = ref<PersonCard | null>(null);
const problem = ref("");
onMounted(async () => { try { card.value = await session.api<PersonCard>("/people/card", { query: { user: props.user } }); } catch (e) { problem.value = (e as Error).message; } });
</script>

<style scoped>
.pc { display: grid; grid-template-columns: auto 1fr; align-items: center; gap: 0.75rem; width: 17.5rem; max-width: 90vw; padding: 1rem; }
.pc-name { font-weight: 700; color: var(--ui-text-highlighted); overflow-wrap: anywhere; }
.pc-on { display: flex; align-items: center; gap: 0.4rem; font-size: 0.8125rem; color: var(--ui-text-muted); }
.pc-on::before { content: ""; width: 0.5rem; height: 0.5rem; border-radius: 50%; border: 1.5px solid var(--ui-text-dimmed); }
.pc-on.is-on { color: var(--ui-success); }
.pc-on.is-on::before { border-color: var(--ui-success); background: var(--ui-success); }
.pc-all { grid-column: 1 / -1; }
dl { display: grid; grid-template-columns: auto 1fr; gap: 0.3rem 1rem; padding-top: 0.75rem; border-top: 1px solid var(--ui-border); font-size: 0.875rem; }
dt { color: var(--ui-text-muted); }
dd { color: var(--ui-text-highlighted); overflow-wrap: anywhere; }
</style>
