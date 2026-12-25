// 主題切換的共用邏輯：用 View Transition 從 (x, y) 畫一個圓把新主題揭開。
// 手法出自 VitePress 的 appearance toggle（vuejs/vitepress#2347）：在 ::view-transition-new(root)
// 上動畫 clip-path: circle()，半徑取到最遠的角。
type ViewTransitionDoc = Document & {
  startViewTransition?: (cb: () => void | Promise<void>) => { ready: Promise<void> };
};

export function useThemeSwitch() {
  const colorMode = useColorMode();
  const motion = usePreferredReducedMotion();
  const reduced = computed(() => motion.value === "reduce");
  const isDark = computed(() => colorMode.value === "dark");

  const toggleTheme = async (x?: number, y?: number) => {
    const next = isDark.value ? "light" : "dark";
    const doc = document as ViewTransitionDoc;
    if (reduced.value || typeof doc.startViewTransition !== "function") {
      colorMode.preference = next;
      return;
    }
    const cx = x ?? window.innerWidth / 2;
    const cy = y ?? window.innerHeight / 2;
    const r = Math.hypot(Math.max(cx, window.innerWidth - cx), Math.max(cy, window.innerHeight - cy));
    const transition = doc.startViewTransition(async () => {
      colorMode.preference = next;
      await nextTick();
      await nextTick();
    });
    try {
      await transition.ready;
      document.documentElement.animate(
        { clipPath: [`circle(0px at ${cx}px ${cy}px)`, `circle(${r}px at ${cx}px ${cy}px)`] },
        {
          duration: 520,
          easing: "cubic-bezier(0.22, 1, 0.36, 1)",
          pseudoElement: "::view-transition-new(root)",
        },
      );
    } catch {
      /* 瀏覽器中止 transition 時主題已經切換完成，不需處理 */
    }
  };

  return { isDark, toggleTheme };
}
