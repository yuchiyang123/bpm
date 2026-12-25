<template>
  <UApp :toaster="{ position: 'top-center' }">
    <a href="#main" class="skip">{{ tr("跳到內容") }}</a>
    <ShellHeader :work="isWork" :inline="isInline" />
    <main id="main" class="shell-main" :class="{ 'shell-main--work': isInline }">
      <p v-if="session.failed" class="shell-fail" role="alert">
        {{ session.failed }}
        <button class="btn-ink btn-ink--ghost btn-ink--sm" @click="session.load()">{{ tr("再試一次") }}</button>
      </p>
      <div v-else-if="session.me && !session.me.isAuthenticated" class="container-site page">
        <h1 class="t-h1">{{ tr("還沒有登入") }}</h1>
        <p class="t-lead mt-4">{{ tr("伺服器沒有設定登入方式。測試時把") }} <code>Auth__Mode</code> {{ tr("設成") }} <code>DevSwitch</code> {{ tr("就能切換角色。") }}</p>
      </div>
      <!-- 換身分時整頁重來，不留前一個人的資料 -->
      <NuxtPage v-else-if="session.me" :key="session.me.id" :page-key="(r) => r.path" />
    </main>
    <ShellDock v-if="!isInline" />
  </UApp>
</template>

<script setup lang="ts">
const session = useSession();
const route = useRoute();
// 設計器佔滿視窗；填表與案件頁內容長，導覽收進 header 才不會蓋到欄位
const isWork = computed(() => /^\/forms\/\d+/.test(route.path));
const isInline = computed(() => /^\/(forms|cases|apply)\/./.test(route.path));

await session.load();
watch(() => route.fullPath, () => session.refreshTodos());
useIntervalFn(() => { if (!document.hidden) session.refreshTodos(); }, 30_000);
useHead({ htmlAttrs: { lang: htmlLang }, titleTemplate: (t) => (t && t !== tr("表單流程") ? tr("{0}・表單流程", t) : tr("表單流程")) });
</script>
