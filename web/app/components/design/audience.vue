<template>
  <div class="who">
    <p v-if="!model">{{ none }}</p>
    <p v-else-if="!labels.length" class="error-text">{{ tr("還沒選，現在{0}。", empty) }}</p>
    <p v-else>{{ labels.join(tr("、")) }}</p>
    <div class="acts">
      <button type="button" class="btn-ink btn-ink--ghost btn-ink--sm" :aria-label="tr('{0}：選人', label)" @click="open = true">{{ model ? tr("修改") : tr("選人") }}</button>
      <button v-if="model" type="button" class="tool" @click="model = null">{{ tr("改成{0}", none) }}</button>
    </div>
    <DesignOrgPicker v-model:open="open" :title="label" :value="model" @done="model = $event" />
  </div>
</template>

<script setup lang="ts">
import type { Audience } from "~/types/bpm";
defineProps<{ label: string; none: string; empty: string }>();
const model = defineModel<Audience | null | undefined>();
const roles = useRoles();
const open = ref(false);
const labels = computed(() => (model.value ? audienceLabels(model.value, roles.value).map((x) => x.name) : []));
</script>

<style scoped>
.who { display: grid; gap: 0.4rem; font-size: 0.9375rem; color: var(--ui-text-highlighted); overflow-wrap: anywhere; }
.acts { display: flex; flex-wrap: wrap; align-items: center; gap: 0.25rem 0.5rem; }
</style>
