<template>
  <!-- 每個元件的縮小樣子，不是抽象圖示：看圖就知道放上去長怎樣 -->
  <svg viewBox="0 0 48 28" class="glyph" aria-hidden="true">
    <template v-if="type === 'text'"><rect x="2" y="8" width="44" height="12" rx="2" /><path d="M7 11.5v5" class="hot" /></template>
    <template v-else-if="type === 'textarea'"><rect x="2" y="3" width="44" height="22" rx="2" /><path d="M7 9h30M7 14h34M7 19h18" /></template>
    <template v-else-if="type === 'number'"><rect x="2" y="8" width="44" height="12" rx="2" /><path d="M7 12l2-1v6M13 12q0-1 1.6-1t1.6 1.2T13 17h3.4" /></template>
    <template v-else-if="type === 'currency'"><rect x="2" y="8" width="44" height="12" rx="2" /><path d="M11 11.5H7.500q-1 0-1 1.2t1 1.200h2.500q1 0 1 1.300t-1 1.300H6.500M8.700 10v8" class="hot" /><path d="M27 17h14" /></template>
    <template v-else-if="type === 'date'"><rect x="13" y="4" width="22" height="21" rx="2" /><path d="M13 10h22M19 2v4M29 2v4" /><rect x="26" y="17" width="4" height="4" class="fill" /></template>
    <template v-else-if="type === 'time'"><circle cx="24" cy="14" r="11" /><path d="M24 7.500V14l4.500 3" class="hot" /></template>
    <template v-else-if="type === 'daterange'"><rect x="2" y="8" width="18" height="12" rx="2" /><rect x="28" y="8" width="18" height="12" rx="2" /><path d="M21.500 14h5" class="hot" /></template>
    <template v-else-if="type === 'radio'"><circle cx="8" cy="8" r="4" /><circle cx="8" cy="8" r="1.500" class="fill" /><circle cx="8" cy="20" r="4" /><path d="M17 8h26M17 20h20" /></template>
    <template v-else-if="type === 'select'"><rect x="2" y="8" width="44" height="12" rx="2" /><path d="M7 14h16" /><path d="M37 12.500l2.500 2.800 2.500-2.800" class="hot" /></template>
    <template v-else-if="type === 'checkboxgroup'"><rect x="4" y="4" width="8" height="8" rx="1.500" /><path d="M6 8l1.700 1.700L10.500 6" class="hot" /><rect x="4" y="16" width="8" height="8" rx="1.500" /><path d="M17 8h26M17 20h20" /></template>
    <template v-else-if="type === 'multiselect'"><rect x="2" y="6" width="44" height="16" rx="2" /><rect x="6" y="10" width="12" height="8" rx="4" class="fill" /><rect x="21" y="10" width="12" height="8" rx="4" /></template>
    <template v-else-if="type === 'checkbox'"><rect x="4" y="9" width="10" height="10" rx="2" /><path d="M6.500 14l2 2.200 3.500-4.500" class="hot" /><path d="M20 14h22" /></template>
    <template v-else-if="type === 'switch'"><rect x="11" y="7" width="26" height="14" rx="7" /><circle cx="30" cy="14" r="4" class="fill" /></template>
    <template v-else-if="type === 'file'"><path d="M16 3h11l6 6v16H16z" /><path d="M27 3v6h6" /><path d="M24.500 21v-7M21.500 16.500l3-3 3 3" class="hot" /></template>
    <template v-else-if="type === 'table'"><rect x="3" y="4" width="42" height="20" rx="2" /><path d="M3 10.500h42M3 17h42M17 4v20M31 4v20" /></template>
    <template v-else-if="type === 'heading'"><path d="M4 9h26" stroke-width="4.500" /><path d="M4 18h36M4 23h24" opacity=".5" /></template>
    <template v-else-if="type === 'paragraph'"><path d="M4 6h40M4 12h36M4 18h40M4 24h20" /></template>
    <template v-else-if="type === 'divider'"><path d="M4 6h40M4 22h40" opacity=".35" /><path d="M2 14h44" class="hot" /></template>
    <template v-else-if="type === 'section'"><rect x="2" y="3" width="44" height="22" rx="3" /><path d="M7 8.500h14" stroke-width="2.500" /><rect x="7" y="13" width="34" height="7" rx="1.500" stroke-dasharray="2 2" /></template>
    <template v-else-if="type === 'columns'"><rect x="2" y="4" width="20" height="20" rx="2" /><rect x="26" y="4" width="20" height="20" rx="2" /></template>
    <template v-else><rect x="8" y="7" width="32" height="14" rx="7" class="fill" /></template>
  </svg>
</template>

<script setup lang="ts">
import type { ComponentType } from "~/types/bpm";
defineProps<{ type: ComponentType }>();
</script>

<style scoped>
.glyph { width: 3rem; height: 1.75rem; fill: none; stroke: currentColor; stroke-width: 1.3; stroke-linecap: round; stroke-linejoin: round; }
.fill { fill: currentColor; stroke: none; }
.hot { stroke-width: 1.8; transition: stroke var(--duration-hover) ease; }
</style>
