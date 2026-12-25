<template>
  <header class="head" :class="{ 'head--work': work }">
    <NuxtLink to="/" class="head-name link-ink">{{ tr("表單流程") }}</NuxtLink>
    <ShellDock v-if="inline" inline class="head-dock" />
    <div class="head-tools">
      <ShellIdentity v-if="session.me?.devSwitch" />
      <span v-else-if="session.me?.isAuthenticated">{{ session.me.name }}</span>
      <ShellLanguage />
      <UiThemeToggle />
    </div>
  </header>
</template>

<script setup lang="ts">
defineProps<{ work?: boolean; inline?: boolean }>();
const session = useSession();
</script>

<style scoped>
.head { display: flex; align-items: center; justify-content: space-between; gap: 1rem; height: var(--shell-header-h); padding-inline: var(--gutter); }
.head--work { border-bottom: 1px solid var(--ui-border); }
.head-name { flex: none; font-weight: 650; color: var(--ui-text-highlighted); }
.head-tools { display: flex; align-items: center; gap: 0.25rem; min-width: 0; }
@media (max-width: 720px) { .head-dock { display: none; } }
</style>
