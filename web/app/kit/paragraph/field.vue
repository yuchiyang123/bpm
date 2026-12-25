<template>
  <p class="para">{{ c.props?.text }}</p>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
defineProps<{ c: FormComponent }>();
</script>

<style scoped>
.para { white-space: pre-wrap; color: var(--ui-text-toned); max-width: 40em; }
</style>
