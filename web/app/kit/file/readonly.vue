<template>
  <ul>
    <li v-for="f in (value as FileValue[])" :key="f.id"><button type="button" class="link-ink ro-file" @click="get(f)">{{ f.name }}</button> <span class="note">{{ formatSize(f.size) }}</span></li>
  </ul>
</template>

<script setup lang="ts">
import type { FileValue, FormComponent } from "~/types/bpm";
defineProps<{ c: FormComponent; value: unknown }>();
const session = useSession();
const notice = useNotice();
const get = (f: FileValue) => session.download(`/files/${f.id}`, f.name).catch(() => notice.fail(new Error(tr("檔案下載失敗"))));
</script>

<style scoped>
.ro-file { cursor: pointer; color: var(--ui-text-highlighted); text-align: left; overflow-wrap: anywhere; text-decoration: underline; text-underline-offset: 0.2em; text-decoration-color: var(--ui-border-accented); }
</style>
