<template>
  <!-- 每個元件的縮小樣子，不是抽象圖示：看圖就知道放上去長怎樣。內容寫在各元件的 kit/{type}/index.ts -->
  <!-- eslint-disable-next-line vue/no-v-html -->
  <svg viewBox="0 0 48 28" class="glyph" aria-hidden="true" v-html="KIT[type].glyph" />
</template>

<script setup lang="ts">
import type { ComponentType } from "~/types/bpm";
import { KIT } from "~/kit";
defineProps<{ type: ComponentType }>();
</script>

<style scoped>
.glyph { width: 3rem; height: 1.75rem; fill: none; stroke: currentColor; stroke-width: 1.3; stroke-linecap: round; stroke-linejoin: round; }
.glyph :deep(.fill) { fill: currentColor; stroke: none; }
.glyph :deep(.hot) { stroke-width: 1.8; transition: stroke var(--duration-hover) ease; }
</style>
