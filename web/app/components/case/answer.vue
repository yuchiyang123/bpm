<template>
  <form class="grid gap-3" @submit.prevent>
    <h2 class="t-h2">{{ tr("請你加簽：{0}", node.name) }}</h2>
    <p>{{ tr("{0}：{1}", signer.askedBy ?? "", signer.reason) }}</p>
    <label class="f"><span>{{ tr("意見（不同意時要寫）") }}</span><textarea v-model.trim="comment" class="input" rows="2" maxlength="500" /></label>
    <div class="flex flex-wrap gap-2">
      <button type="button" class="btn-ink" :disabled="busy" @click="emit('answer', true, comment)">{{ tr("同意") }}</button>
      <button type="button" class="btn-ink btn-ink--ghost" :disabled="busy || !comment" @click="emit('answer', false, comment)">{{ tr("不同意") }}</button>
    </div>
  </form>
</template>

<script setup lang="ts">
import type { CaseNode, CaseSigner } from "~/types/bpm";
defineProps<{ node: CaseNode; signer: CaseSigner; busy: boolean }>();
const emit = defineEmits<{ answer: [agree: boolean, comment: string] }>();
const comment = ref("");
</script>

<style scoped>
textarea { height: auto; padding-block: 0.5rem; }
</style>
