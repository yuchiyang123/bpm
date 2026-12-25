<template>
  <UModal v-model:open="open" :title="title" :description="description">
    <slot />
    <template #footer>
      <div class="flex w-full justify-end gap-2">
        <button class="btn-ink btn-ink--ghost btn-ink--sm" @click="open = false">{{ tr("取消") }}</button>
        <button class="btn-ink btn-ink--sm" @click="open = false; emit('confirm')">{{ action }}</button>
      </div>
    </template>
  </UModal>
</template>

<script setup lang="ts">
defineProps<{ title: string; description: string; action: string }>();
const emit = defineEmits<{ confirm: [] }>();
const open = ref(false);
</script>
