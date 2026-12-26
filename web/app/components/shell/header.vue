<template>
  <header class="head">
    <NuxtLink to="/" class="head-name">{{ tr("表單流程") }}</NuxtLink>
    <ShellNav v-if="session.me?.isAuthenticated" class="head-nav" />
    <div class="head-tools">
      <ShellIdentity v-if="session.me?.devSwitch" />
      <span v-else-if="session.me?.isAuthenticated">{{ session.me.name }}</span>
      <ShellLanguage />
      <UiThemeToggle />
    </div>
  </header>
</template>

<script setup lang="ts">
const session = useSession();
</script>

<style scoped>
.head { display: grid; grid-template-columns: auto minmax(0, 1fr) auto; align-items: center; gap: 0 1.5rem; height: var(--shell-header-h); padding-inline: var(--gutter); border-bottom: 1px solid var(--ui-border); background: var(--ui-bg-elevated); }
.head-name { font-size: 1.0625rem; font-weight: 700; color: var(--ui-text-highlighted); }
.head-tools { grid-column: 3; display: flex; align-items: center; }
/* 手機：導覽放到第二行 */
@media (max-width: 720px) {
  .head { grid-template: 3.25rem 2.75rem / minmax(0, 1fr) auto; gap: 0; }
  .head-tools { grid-column: 2; }
  .head-nav { grid-area: 2 / 1 / 3 / 3; margin-inline: -0.75rem; }
}
</style>
