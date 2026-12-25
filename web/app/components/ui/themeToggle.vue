<template>
  <button
    type="button"
    class="theme-toggle"
    :class="{ 'is-dark': isDark }"
    :aria-label="isDark ? tr('切換成淺色模式') : tr('切換成深色模式')"
    :title="isDark ? tr('淺色模式') : tr('深色模式')"
    @click="toggle($event)"
  >
    <span class="theme-toggle-glyph" aria-hidden="true" />
    <span v-if="label" class="theme-toggle-label">{{ isDark ? tr("深色") : tr("淺色") }}</span>
  </button>
</template>

<script setup lang="ts">
// 主題切換：一顆半滿的圓，切換時轉半圈；畫面用 View Transition 從按鈕位置畫圓揭開新主題。
// 不支援 View Transitions 或使用者要求減少動態時直接切。也可以從外面呼叫 toggleTheme()（指令面板在用）。
withDefaults(defineProps<{ label?: boolean }>(), { label: false });

const { isDark, toggleTheme } = useThemeSwitch();

const toggle = (e: MouseEvent) => {
  // 鍵盤觸發時 clientX/Y 是 0：改從按鈕中心揭開
  const rect = (e.currentTarget as HTMLElement).getBoundingClientRect();
  const fromKeyboard = e.detail === 0;
  toggleTheme(
    fromKeyboard ? rect.left + rect.width / 2 : e.clientX,
    fromKeyboard ? rect.top + rect.height / 2 : e.clientY,
  );
};
</script>

<style scoped>
.theme-toggle {
  display: inline-flex;
  align-items: center;
  gap: 0.5rem;
  min-width: 2.25rem;
  height: 2.25rem;
  padding: 0 0.6rem;
  border: 0;
  border-radius: var(--radius-pill);
  background: transparent;
  color: var(--ui-text-toned);
  font: inherit;
  font-size: 0.8125rem;
  cursor: pointer;
  touch-action: manipulation;
  transition:
    color var(--duration-hover) ease,
    background-color var(--duration-hover) ease,
    transform var(--duration-spring) var(--ease-spring);
}

.theme-toggle:active {
  transform: scale(0.94);
  transition-duration: var(--duration-hover), var(--duration-hover), 90ms;
}

@media (hover: hover) {
  .theme-toggle:hover {
    color: var(--ui-text-highlighted);
    background: var(--ui-bg-accented);
  }
}

.theme-toggle-glyph {
  position: relative;
  flex: none;
  width: 0.875rem;
  height: 0.875rem;
  border: 1.5px solid currentColor;
  border-radius: 50%;
  transition: transform 520ms var(--ease-spring);
}

.theme-toggle-glyph::before {
  content: "";
  position: absolute;
  inset: 1.5px;
  border-radius: 50%;
  background: currentColor;
  clip-path: inset(0 50% 0 0);
}

.is-dark .theme-toggle-glyph {
  transform: rotate(180deg);
}

@media (prefers-reduced-motion: reduce) {
  .theme-toggle,
  .theme-toggle-glyph {
    transition: none;
  }
}
</style>
