<template>
  <component :is="`h${c.props?.level ?? 2}`" :class="(c.props?.level ?? 2) === 2 ? 't-h2' : 't-h3'">{{ c.label }}</component>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
defineProps<{ c: FormComponent }>();
</script>
