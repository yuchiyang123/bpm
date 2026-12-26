<template>
  <nav class="nav" :aria-label="tr('主導覽')">
    <NuxtLink v-for="i in items" :key="i.to" :to="i.to" class="nav-item" :aria-current="active === i.to ? 'page' : undefined">
      {{ i.name }}<span v-if="i.count" class="nav-count t-num" :aria-label="tr('{0} 件待辦', i.count)">{{ i.count }}</span>
    </NuxtLink>
  </nav>
</template>

<script setup lang="ts">
const session = useSession();
const route = useRoute();
const items = computed(() => [
  { to: "/", name: tr("工作台"), count: session.todos.length },
  { to: "/cases", name: tr("案件"), count: 0 },
  ...(session.me?.isDesigner ? [{ to: "/forms", name: tr("表單設計"), count: 0 }, { to: "/mails", name: tr("通知信"), count: 0 }] : []),
  ...(session.me?.isHr ? [{ to: "/company", name: tr("公司資料"), count: 0 }] : []),
]);
const active = computed(() => ["/cases", "/forms", "/mails", "/company"].find((p) => route.path.startsWith(p)) ?? "/");
</script>

<style scoped>
.nav { display: flex; align-self: stretch; gap: 0.25rem; overflow-x: auto; scrollbar-width: none; }
.nav-item { display: inline-flex; align-items: center; gap: 0.4rem; padding: 0 0.75rem; border-bottom: 2px solid transparent; font-size: 0.9375rem; color: var(--ui-text-toned); white-space: nowrap; }
.nav-item:focus-visible { outline-offset: -2px; }
.nav-item[aria-current] { border-color: var(--ui-primary); color: var(--ui-text-highlighted); font-weight: 600; }
.nav-count { min-width: 1.25rem; padding: 0.15rem 0.35rem; border-radius: 1rem; background: var(--button); color: #fff; font-size: 0.75rem; line-height: 1; text-align: center; }
@media (max-width: 420px) { .nav { gap: 0; } .nav-item { padding-inline: 0.6rem; } }
@media (hover: hover) { .nav-item:hover { color: var(--ui-text-highlighted); } }
</style>
