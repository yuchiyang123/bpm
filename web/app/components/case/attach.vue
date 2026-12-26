<template>
  <div class="f"><span>{{ tr("附件（可以不附）") }}</span><FileField ref="field" v-model="files" :c="spec" uid="attach" :aria="{ 'aria-label': tr('附件') }" /></div>
</template>

<script setup lang="ts">
import type { FileValue, FormComponent } from "~/types/bpm";
import FileField from "~/kit/file/field.vue";
const files = defineModel<FileValue[]>({ required: true });
const busy = defineModel<boolean>("busy", { default: false });
const spec = { id: "attach", type: "file", key: "", label: "", width: 12, props: { maxFiles: 5, maxSizeMb: 10 } } as FormComponent;
const field = useTemplateRef("field");
watch(() => !!field.value?.busy, (v) => (busy.value = v));
</script>
