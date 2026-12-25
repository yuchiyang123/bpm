<template>
  <component :is="`h${c.props?.level ?? 2}`" v-if="c.type === 'heading'" :class="(c.props?.level ?? 2) === 2 ? 't-h2' : 't-h3'">{{ c.label }}</component>
  <p v-else-if="c.type === 'paragraph'" class="para">{{ c.props?.text }}</p>
  <hr v-else-if="c.type === 'divider'" class="line">
  <button v-else type="button" class="btn-ink w-full" :class="{ 'btn-ink--ghost': c.props?.variant === 'outline' }" @click="$emit('press')">{{ c.label || "按鈕" }}</button>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
defineProps<{ c: FormComponent }>();
defineEmits<{ press: [] }>();
</script>

<style scoped>
.para { white-space: pre-wrap; color: var(--ui-text-toned); max-width: 40em; }
.line { border: 0; border-top: 1px solid var(--ui-border-accented); }
</style>
