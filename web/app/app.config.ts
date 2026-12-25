// Nuxt UI 主題對應：色階定義在 assets/css/main.css 的 @theme（paper / seal …）
export default defineAppConfig({
  ui: {
    colors: {
      primary: "seal",
      secondary: "paper",
      success: "moss",
      info: "indigo-ink",
      warning: "ochre",
      error: "seal",
      neutral: "paper",
    },
    button: {
      slots: {
        base: "font-medium rounded-full transition-[color,background-color,border-color,scale] duration-200 active:scale-[0.97]",
      },
      defaultVariants: {
        size: "md",
      },
    },
    badge: {
      slots: {
        base: "font-mono tracking-[0.06em]",
      },
      defaultVariants: {
        variant: "outline",
      },
    },
    modal: {
      slots: {
        content: "rounded-[14px] ring-0 border border-default shadow-[var(--shadow-float)]",
        title: "font-serif font-bold text-lg",
      },
    },
    toast: {
      slots: {
        root: "rounded-[14px] ring-0 border border-default shadow-[var(--shadow-float)]",
      },
    },
    skeleton: {
      base: "rounded-md animate-none bg-accented",
    },
  },
});
