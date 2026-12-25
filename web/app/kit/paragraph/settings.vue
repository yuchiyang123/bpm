<template>
  <div class="set grid gap-3">
    <label class="f"><span>{{ tr("內容") }}</span><textarea v-model="p.text" class="input input--sm" rows="5" /></label>
  </div>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
const props = defineProps<{ c: FormComponent }>();
const p = computed(() => props.c.props!);
</script>
