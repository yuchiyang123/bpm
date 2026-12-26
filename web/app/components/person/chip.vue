<template>
  <UPopover v-if="user && info" :mode="touch ? 'click' : 'hover'" :open-delay="250" :content="{ side: 'top', align: 'start' }">
    <button v-if="plain" type="button" class="chip is-plain"><b>{{ name }}</b></button>
    <button v-else type="button" class="chip"><PersonAvatar :user="user" :name="name" :photo-id="info.photoId" /><span><span class="chip-at">{{ [info.department, info.id].filter(Boolean).join(" ") }}</span> <b>{{ name }}</b></span></button>
    <template #content><PersonCard :user="user" :name="name" :info="info" /></template>
  </UPopover>
  <span v-else class="chip"><PersonAvatar v-if="user && !plain" :user="user" :name="name" /><b>{{ name }}</b></span>
</template>

<script setup lang="ts">
// 部門、工號、姓名；滑過去（觸控是點一下）看個人資料。不在員工名單裡的只有名字。
import type { CasePerson } from "~/types/bpm";
defineProps<{ user?: string; name: string; info?: CasePerson; /** 只寫名字 */ plain?: boolean }>();
const touch = useMediaQuery("(hover: none)");
</script>

<style scoped>
.chip { display: inline-flex; align-items: center; gap: 0.5rem; min-height: 2rem; text-align: left; color: var(--ui-text-highlighted); overflow-wrap: anywhere; }
.is-plain { min-height: 1.75rem; }
button.chip { cursor: pointer; }
button.chip:hover b { text-decoration: underline; text-underline-offset: 0.2em; }
.chip-at { color: var(--ui-text-toned); }
b { font-weight: 600; }
</style>
