// Nuxt UI 只用來做選單、視窗和提示；實際色值在 assets/css/main.css
export default defineAppConfig({
  ui: {
    colors: { primary: "blue", secondary: "neutral", success: "green", info: "sky", warning: "amber", error: "red", neutral: "neutral" },
    modal: { slots: { title: "font-semibold text-lg" } },
  },
});
