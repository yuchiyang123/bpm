<template>
  <UApp :toaster="{ position: 'top-center' }">
    <a href="#main" class="skip">{{ tr("跳到內容") }}</a>
    <ShellHeader />
    <main id="main" class="shell-main">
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
  </UApp>
</template>

<script setup lang="ts">
const session = useSession();
const route = useRoute();

await session.load();
watch(() => route.fullPath, () => session.refreshTodos());
// 順便讓別人看得到我在線上；分頁在背景時慢一點，但不能停太久，超過三分鐘會變成離線
let beat = 0;
useIntervalFn(() => { if (!document.hidden || ++beat % 4 === 0) session.refreshTodos(); }, 30_000);
useHead({ htmlAttrs: { lang: htmlLang }, titleTemplate: (t) => (t && t !== tr("表單流程") ? tr("{0}・表單流程", t) : tr("表單流程")) });
</script>
