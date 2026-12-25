<template>
  <div>
    <label class="drop" :class="{ 'is-over': over }" @dragover.prevent="over = true" @dragleave="over = false" @drop.prevent="over = false; add($event.dataTransfer?.files)">
      <input type="file" multiple :accept="accept" :disabled="preview" @change="add(($event.target as HTMLInputElement).files); ($event.target as HTMLInputElement).value = ''">
      <span class="drop-main">{{ busy ? `上傳中，還有 ${busy} 個` : preview ? "正式填表時可以上傳檔案" : "選擇檔案，或拖進來" }}</span>
      <span class="note">最多 {{ c.props?.maxFiles ?? 5 }} 個，每個 {{ c.props?.maxSizeMb ?? 10 }} MB 以內{{ c.props?.accept?.length ? `，${c.props.accept.join("、")}` : "" }}</span>
    </label>
    <ul v-if="model.length" class="files">
      <li v-for="f in model" :key="f.id">
        <span class="files-name">{{ f.name }}</span><span class="note">{{ formatSize(f.size) }}</span>
        <button type="button" class="tool" :aria-label="`移除 ${f.name}`" @click="model = model.filter((x) => x.id !== f.id)">移除</button>
      </li>
    </ul>
    <p v-if="problem" class="error-text" role="alert">{{ problem }}</p>
  </div>
</template>

<script setup lang="ts">
import type { FileValue, FormComponent } from "~/types/bpm";
const props = defineProps<{ c: FormComponent; uid: string; aria: Record<string, unknown>; preview?: boolean }>();
const model = defineModel<FileValue[]>({ required: true });
const session = useSession();
const over = ref(false);
const busy = ref(0);
const problem = ref("");
const accept = computed(() => props.c.props?.accept?.map((x) => `.${x}`).join(","));

async function add(picked?: FileList | null) {
  if (!picked || props.preview) return;
  problem.value = "";
  const files = [...picked];
  if (model.value.length + files.length > (props.c.props?.maxFiles ?? 5)) return void (problem.value = `最多 ${props.c.props?.maxFiles ?? 5} 個檔案`);
  busy.value = files.length;
  for (const file of files) {
    const ext = file.name.split(".").pop()?.toLowerCase() ?? "";
    if (props.c.props?.accept?.length && !props.c.props.accept.includes(ext)) problem.value = `「${file.name}」的檔案類型不接受`;
    else if (file.size > (props.c.props?.maxSizeMb ?? 10) * 1048576) problem.value = `「${file.name}」超過 ${props.c.props?.maxSizeMb ?? 10} MB`;
    else {
      const body = new FormData();
      body.append("file", file);
      try { model.value = [...model.value, await session.api<FileValue>("/files", { method: "POST", body })]; }
      catch (e) { problem.value = (e as Error).message; }
      await nextTick();
    }
    busy.value--;
  }
}
</script>

<style scoped>
.drop { position: relative; display: flex; flex-direction: column; gap: 0.1rem; padding: 0.9rem 1rem; border: 1px dashed var(--ui-border-accented); border-radius: var(--ui-radius); background: var(--ui-bg-elevated); cursor: pointer; transition: border-color var(--duration-micro) ease, transform var(--duration-spring) var(--ease-spring); }
.drop:has(:focus-visible), .drop.is-over { border: 1px solid var(--ui-text-highlighted); }
.drop.is-over { transform: scale(1.01); }
.drop input { position: absolute; inset: 0; opacity: 0; cursor: pointer; }
.drop-main { font-weight: 550; color: var(--ui-text-highlighted); }
.files li { display: flex; align-items: center; gap: 0.75rem; border-bottom: 1px solid var(--ui-border); }
.files-name { flex: 1; overflow-wrap: anywhere; }
</style>
