<template>
  <UDropdownMenu :items="items" :content="{ align: 'end' }">
    <button type="button" class="tool" :aria-label="tr('語言：{0}', now.name)">{{ now.short }}</button>
  </UDropdownMenu>
</template>

<script setup lang="ts">
const route = useRoute();
const now = LANGS.find((l) => l.id === lang)!;
const items = LANGS.map((l) => ({ label: l.name, type: "checkbox" as const, checked: l.id === lang, onSelect: () => choose(l.id) }));
function choose(id: string) {
  // 填到一半的內容不會留著，先問一聲
  if (id === lang || (/^\/(apply|cases)\/./.test(route.path) && !window.confirm(tr("換語言會重新整理，還沒存的內容會不見。要換嗎？")))) return;
  setLang(id);
}
</script>
