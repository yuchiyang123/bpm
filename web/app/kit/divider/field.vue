<template>
  <hr class="line">
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
defineProps<{ c: FormComponent }>();
</script>

<style scoped>
.line { border: 0; border-top: 1px solid var(--ui-border-accented); }
</style>
