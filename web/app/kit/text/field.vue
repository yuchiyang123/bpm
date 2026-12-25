<template>
  <input :id="uid" v-model="text" class="input" type="text" :inputmode="mode" :placeholder="c.placeholder" :maxlength="c.rules?.maxLength" v-bind="aria">
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
const props = defineProps<{ c: FormComponent; uid: string; aria: Record<string, unknown> }>();
const model = defineModel<unknown>();
const text = computed({ get: () => (model.value ?? "") as string, set: (v) => (model.value = v === "" ? null : v) });
const mode = computed(() => ({ email: "email", phone: "tel", url: "url", taxId: "numeric" } as const)[props.c.rules?.format as "email"] ?? "text");
</script>
