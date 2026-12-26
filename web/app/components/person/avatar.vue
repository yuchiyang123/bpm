<template>
  <span class="avatar" :style="{ '--s': `${size ?? 28}px` }" aria-hidden="true"><img v-if="preview || src" :src="preview || src" alt=""><template v-else>{{ initial }}</template></span>
</template>

<script setup lang="ts">
const props = defineProps<{ user: string; name: string; photoId?: string | null; size?: number; preview?: string }>();
const src = usePhoto(() => props.user, () => (props.preview ? null : props.photoId));
// 中文名字取最後一個字，英文取第一個字母
const initial = computed(() => { const n = props.name.split(/[（(]/)[0]!.trim(); return /^[\x00-\u024f]/.test(n) ? n.charAt(0).toUpperCase() : n.slice(-1); });
</script>

<style scoped>
.avatar { flex: none; display: inline-grid; place-items: center; width: var(--s); height: var(--s); overflow: hidden; border-radius: 50%; background: var(--ui-bg-accented); color: var(--ui-text-toned); font-size: calc(var(--s) * 0.45); font-weight: 600; line-height: 1; }
img { width: 100%; height: 100%; object-fit: cover; }
</style>
