<template>
  <ul v-if="node.signers.length" class="signers">
    <li v-for="s in node.signers" :key="s.id">
      <span>{{ s.state === "asked" ? tr("等{0}加簽", s.name) : s.state === "agreed" ? tr("{0}加簽：同意", s.name) : tr("{0}加簽：不同意", s.name) }}</span>
      <span v-if="s.comment" class="text">{{ s.comment }}</span>
      <CaseFiles class="basis-full" :files="s.state === 'asked' ? s.askFiles : s.files" />
      <button v-if="s.state === 'asked' && node.canTransfer" type="button" class="tool" :disabled="busy" @click="emit('cancel', s.id)">{{ tr("取消加簽") }}</button>
    </li>
  </ul>
</template>

<script setup lang="ts">
import type { CaseNode } from "~/types/bpm";
defineProps<{ node: CaseNode; busy: boolean }>();
const emit = defineEmits<{ cancel: [id: number] }>();
</script>

<style scoped>
.signers { margin-top: 0.75rem; border-top: 1px solid var(--ui-border); }
li { display: flex; flex-wrap: wrap; align-items: center; gap: 0 0.75rem; min-height: 2.75rem; border-bottom: 1px solid var(--ui-border); }
.text { flex: 1 1 12rem; color: var(--ui-text-toned); overflow-wrap: anywhere; white-space: pre-wrap; }
</style>
