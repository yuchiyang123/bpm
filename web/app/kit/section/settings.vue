<template>
  <div class="set grid gap-3">
    <label class="f"><span>{{ tr("說明") }}</span><input v-model="target.help" class="input input--sm" maxlength="300"></label>
  </div>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
const props = defineProps<{ c: FormComponent }>();
const target = computed(() => props.c);
</script>
