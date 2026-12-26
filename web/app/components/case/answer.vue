<template>
  <form class="grid gap-3" @submit.prevent>
    <h2 class="t-h2">{{ tr("請你加簽：{0}", node.name) }}</h2>
    <p>{{ tr("{0}：{1}", signer.askedBy ?? "", signer.reason) }}</p>
    <CaseFiles :files="signer.askFiles" />
    <label class="f"><span>{{ tr("意見（不同意時要寫）") }}</span><textarea v-model.trim="comment" class="input" rows="2" maxlength="500" /></label>
    <CaseAttach v-model="files" v-model:busy="uploading" />
    <div class="flex flex-wrap gap-2">
      <button type="button" class="btn-ink" :disabled="busy || uploading" @click="answer(true)">{{ tr("同意") }}</button>
      <button type="button" class="btn-ink btn-ink--ghost" :disabled="busy || uploading || !comment" @click="answer(false)">{{ tr("不同意") }}</button>
    </div>
  </form>
</template>

<script setup lang="ts">
import type { CaseNode, CaseSigner, FileValue } from "~/types/bpm";
defineProps<{ node: CaseNode; signer: CaseSigner; busy: boolean }>();
const emit = defineEmits<{ answer: [body: { agree: boolean; comment: string; files: string[] }] }>();
const comment = ref("");
const files = ref<FileValue[]>([]);
const uploading = ref(false);
const answer = (agree: boolean) => emit("answer", { agree, comment: comment.value, files: files.value.map((f) => f.id) });
</script>

<style scoped>
textarea { height: auto; padding-block: 0.5rem; }
</style>
