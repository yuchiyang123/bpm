<template>
  <button type="button" class="tool" :aria-label="dark ? tr('切換成淺色模式') : tr('切換成深色模式')" @click="mode.preference = dark ? 'light' : 'dark'">{{ dark ? tr("淺色") : tr("深色") }}</button>
</template>

<script setup lang="ts">
const mode = useColorMode();
const dark = computed(() => mode.value === "dark");
</script>
