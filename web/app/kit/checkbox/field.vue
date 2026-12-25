<template>
  <label class="single">
    <input v-model="flag" type="checkbox" :class="c.type === 'switch' ? 'toggle' : 'mark'" :role="c.type === 'switch' ? 'switch' : undefined" v-bind="aria">
    <span><span class="field-label">{{ c.label }}<span v-if="c.required" class="req">{{ tr("* 必填") }}</span></span><span v-if="c.help" :id="`${uid}-help`" class="note block">{{ c.help }}</span></span>
  </label>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
defineProps<{ c: FormComponent; uid: string; aria: Record<string, unknown> }>();
const model = defineModel<unknown>();
const flag = computed({ get: () => model.value === true, set: (v) => (model.value = v) });
</script>

<style scoped>
.single { display: flex; align-items: flex-start; gap: 0.7rem; min-height: 2.75rem; padding-block: 0.55rem; cursor: pointer; }
.mark { margin-top: 0.2rem; }
.toggle { flex: none; appearance: none; width: 2.6rem; height: 1.5rem; border-radius: var(--radius-pill); background: var(--ui-border-accented); cursor: pointer; transition: background-color var(--duration-hover) ease; }
.toggle::after { content: ""; display: block; width: 1.1rem; height: 1.1rem; margin: 0.2rem; border-radius: 50%; background: var(--ui-bg-elevated); transition: transform var(--duration-spring) var(--ease-spring); }
.toggle:checked { background: var(--ui-text-highlighted); }
.toggle:checked::after { transform: translateX(1.1rem); }
</style>
