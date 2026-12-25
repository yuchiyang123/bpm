<template>
  <button type="button" class="btn-ink w-full" :class="{ 'btn-ink--ghost': c.props?.variant === 'outline' }" @click="$emit('press')">{{ c.label || tr("按鈕") }}</button>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
defineProps<{ c: FormComponent }>();
defineEmits<{ press: [] }>();
</script>
