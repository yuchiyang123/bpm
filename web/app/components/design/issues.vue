<template>
  <div>
    <p v-if="!issues" class="note">{{ tr("檢查中") }}</p>
    <p v-else-if="!issues.length" class="note">{{ tr("沒有發現問題，可以發布。") }}</p>
    <ul v-else class="list">
      <li v-for="i in sorted" :key="i.code + i.ref + i.message">
        <button type="button" :class="`is-${i.level}`" @click="emit('go', i)"><b>{{ i.level === "error" ? tr("要修") : tr("留意") }}</b><span>{{ i.message }}</span></button>
      </li>
    </ul>
  </div>
</template>

<script setup lang="ts">
import type { Issue } from "~/types/bpm";
const props = defineProps<{ issues: Issue[] | null }>();
const emit = defineEmits<{ go: [issue: Issue] }>();
const sorted = computed(() => props.issues?.toSorted((a, b) => a.level.localeCompare(b.level)));
</script>

<style scoped>
.list { border-top: 1px solid var(--ui-border); }
button { display: grid; grid-template-columns: 2.5rem 1fr; gap: 0.5rem; width: 100%; padding: 0.55rem 0; border-bottom: 1px solid var(--ui-border); text-align: left; font-size: 0.9375rem; line-height: 1.55; cursor: pointer; }
b { font-weight: 600; color: var(--ui-text-muted); }
.is-error b { color: var(--ui-primary); }
@media (hover: hover) { button:hover span { text-decoration: underline; text-underline-offset: 0.2em; } }
</style>
