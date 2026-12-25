<template><ConditionEditor v-model="model" :fields="fields" :add-text="addText" /></template>

<script setup lang="ts">
import type { ConditionGroup, FormComponent } from "~/types/bpm";
const props = withDefaults(defineProps<{ self: FormComponent; addText?: string }>(), { addText: tr("加上顯示條件") });
const model = defineModel<ConditionGroup | null | undefined>();
const designer = inject(designerKey)!;
const inside = computed(() => new Set(flatten([props.self]).map((c) => c.id)));
const fields = computed(() => inputsOf(designer.draft.schema).filter((c) => !inside.value.has(c.id) && isMappable(c)).map((c) => ({ key: c.key, label: c.label, choices: choicesOf(c) })));
</script>
