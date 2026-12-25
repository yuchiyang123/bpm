<template>
  <nav class="dock" :class="{ 'dock--inline': inline }" :aria-label="tr('主導覽')">
    <div ref="bar" class="dock-bar" @pointerover="hover" @pointerleave="hovered = null">
      <span class="dock-pill" :class="{ 'is-on': pill.on, 'is-still': still }" :style="{ transform: `translateX(${pill.x}px)`, width: `${pill.w}px` }" aria-hidden="true" />
      <NuxtLink v-for="i in items" :key="i.to" :to="i.to" class="dock-item" :data-to="i.to" :aria-current="active === i.to ? 'page' : undefined">
        {{ i.name }}<span v-if="i.count" class="dock-count t-num" :aria-label="tr('{0} 件待辦', i.count)">{{ i.count }}</span>
      </NuxtLink>
    </div>
  </nav>
</template>

<script setup lang="ts">
// 一顆膠囊跟著游標在項目之間滑，離開後回到目前所在的頁
defineProps<{ inline?: boolean }>();
const session = useSession();
const route = useRoute();
const bar = useTemplateRef("bar");
const hovered = ref<string | null>(null);
const still = ref(true);
const pill = reactive({ x: 0, w: 0, on: false });

const items = computed(() => [
  { to: "/", name: tr("工作台"), count: session.todos.length },
  { to: "/cases", name: tr("案件"), count: 0 },
  ...(session.me?.isDesigner ? [{ to: "/forms", name: tr("表單設計"), count: 0 }] : []),
  ...(session.me?.isHr ? [{ to: "/company", name: tr("公司資料"), count: 0 }] : []),
]);
const active = computed(() => (route.path.startsWith("/cases") ? "/cases" : route.path.startsWith("/forms") ? "/forms" : route.path.startsWith("/company") ? "/company" : "/"));
const hover = (e: PointerEvent) => {
  if (e.pointerType !== "mouse") return;
  const to = (e.target as HTMLElement).closest<HTMLElement>("[data-to]")?.dataset.to;
  if (to) hovered.value = to;
};
const place = () => {
  const el = bar.value?.querySelector<HTMLElement>(`[data-to="${hovered.value ?? active.value}"]`);
  pill.on = !!el;
  if (el) Object.assign(pill, { x: el.offsetLeft, w: el.offsetWidth });
};
watch([hovered, active, items], () => nextTick(place));
useResizeObserver(bar, place);
onMounted(() => { place(); setTimeout(() => (still.value = false), 50); });
</script>

<style scoped>
.dock { position: fixed; inset: auto 0 max(1rem, env(safe-area-inset-bottom)); z-index: 30; display: flex; justify-content: center; pointer-events: none; }
.dock--inline { position: static; }
.dock-bar { position: relative; display: flex; padding: 0.3rem; border: 1px solid var(--ui-border); border-radius: var(--radius-pill); background: var(--ui-bg-elevated); box-shadow: var(--shadow-float); pointer-events: auto; }
.dock--inline .dock-bar { border: 0; background: transparent; box-shadow: none; }
.dock-pill { position: absolute; left: 0; top: 0.3rem; bottom: 0.3rem; border-radius: var(--radius-pill); background: var(--ui-bg-accented); opacity: 0; transition: transform var(--duration-spring) var(--ease-spring), width var(--duration-spring) var(--ease-spring), opacity var(--duration-micro) ease; }
.dock-pill.is-on { opacity: 1; }
.dock-pill.is-still { transition: none; }
.dock-item { position: relative; display: inline-flex; align-items: center; gap: 0.4rem; min-height: 2.75rem; padding: 0 1.1rem; border-radius: var(--radius-pill); font-size: 0.9375rem; color: var(--ui-text-toned); white-space: nowrap; }
.dock--inline .dock-item { min-height: 2.25rem; padding: 0 0.9rem; font-size: 0.875rem; }
.dock-item[aria-current] { color: var(--ui-text-highlighted); font-weight: 600; }
.dock-count { min-width: 1.25rem; padding: 0.15rem 0.3rem; border-radius: var(--radius-pill); background: var(--ui-primary); color: #fff; font-size: 0.6875rem; line-height: 1; text-align: center; }
.dark .dock-count { color: #0e0e0c; }
@media (prefers-reduced-motion: reduce) { .dock-pill { transition: none; } }
@media (max-width: 480px) { .dock:not(.dock--inline) .dock-bar { max-width: calc(100vw - 1rem); } .dock:not(.dock--inline) .dock-item { padding-inline: 0.7rem; white-space: normal; text-align: center; line-height: 1.2; } }
</style>
