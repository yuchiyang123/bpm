const apiTarget = process.env.BPM_API ?? "http://127.0.0.1:5240";

export default defineNuxtConfig({
  compatibilityDate: "2025-07-15",
  ssr: false,
  devtools: { enabled: false },
  modules: ["@pinia/nuxt", "@vueuse/nuxt", "@nuxt/ui"],
  css: ["~/assets/css/main.css", "~/assets/css/bpm.css"],

  // 正式環境由 .NET 同一個 port 提供靜態檔與 /api；開發時才需要代理
  nitro: {
    preset: "static",
    devProxy: { "/api": { target: `${apiTarget}/api`, changeOrigin: true } },
  },

  app: {
    head: {
      title: "表單流程",
      htmlAttrs: { lang: "zh-Hant-TW" },
      meta: [
        { name: "viewport", content: "width=device-width, initial-scale=1, viewport-fit=cover" },
        { name: "description", content: "拖曳組表單，照流程圖一關一關簽核。" },
      ],
      link: [
        {
          rel: "preload",
          as: "font",
          type: "font/woff2",
          href: "/fonts/bricolage-grotesque-latin-var-v1.woff2",
          crossorigin: "anonymous",
        },
      ],
    },
  },

  typescript: { strict: true, typeCheck: false },

  // 字型策略同主站：中文用系統字，Bricolage 自己託管，另外兩個 latin 字型建置時下載後自託管
  fonts: {
    families: [
      { name: "Noto Sans TC", provider: "none" },
      { name: "PingFang TC", provider: "none" },
      { name: "Microsoft JhengHei", provider: "none" },
      { name: "Bricolage Grotesque", provider: "none" },
      { name: "Bricolage Fallback", provider: "none" },
      { name: "Instrument Serif", weights: [400], styles: ["normal", "italic"], subsets: ["latin"] },
      { name: "Geist Mono", weights: ["400 600"], styles: ["normal"], subsets: ["latin"] },
    ],
  },

  // 圖示全部打包進來，不向外部 API 要
  icon: { provider: "none", clientBundle: { scan: true, sizeLimitKb: 512 } },

  ui: {
    experimental: { componentDetection: true },
    theme: { colors: ["primary", "secondary", "success", "info", "warning", "error", "neutral"] },
  },

  devServer: { port: 3240, host: "127.0.0.1" },
});
