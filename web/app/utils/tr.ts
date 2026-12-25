/**
 * 語系。原文（繁體中文）就是索引，沒翻到的就顯示原文；{0}、{1} 是帶進去的內容。
 * 換語系會重新整理頁面，所以不管寫在哪裡（包含檔案最外層）都能直接用。
 */
import en from "../lang/en.json";
import ja from "../lang/ja.json";
import vi from "../lang/vi.json";
import cn from "../lang/zh-CN.json";

/** 新增語系：加一個檔案放進 lang/ 和 api/lang/，在這裡登記。 */
export const LANGS = [
  { id: "zh-TW", name: "繁體中文", short: "繁中", html: "zh-Hant-TW" }, { id: "zh-CN", name: "简体中文", short: "简中", html: "zh-Hans" },
  { id: "en", name: "English", short: "EN", html: "en" }, { id: "ja", name: "日本語", short: "日本語", html: "ja" }, { id: "vi", name: "Tiếng Việt", short: "VI", html: "vi" },
] as const;
type LangId = (typeof LANGS)[number]["id"];
const KEY = "bpm:lang";
const DICTS: Record<string, Record<string, string>> = { en, ja, vi, "zh-CN": cn };

function pick(): LangId {
  if (typeof window === "undefined") return "zh-TW"; // 測試
  const saved = localStorage.getItem(KEY);
  if (LANGS.some((l) => l.id === saved)) return saved as LangId;
  // 沒選過就照瀏覽器；繁體以外的中文看簡體
  for (const l of navigator.languages) {
    if (/^zh/i.test(l)) return /cn|sg|hans/i.test(l) ? "zh-CN" : "zh-TW";
    const hit = LANGS.find((x) => x.id === l.slice(0, 2));
    if (hit) return hit.id;
  }
  return "zh-TW";
}
export const lang = pick();
export const htmlLang = LANGS.find((l) => l.id === lang)!.html;
export function setLang(id: string) { localStorage.setItem(KEY, id); location.reload(); }

const dict = DICTS[lang];
export const tr = (text: string, ...args: unknown[]) => {
  const s = dict?.[text] ?? text;
  return args.length ? s.replace(/\{(\d)\}/g, (_, i) => String(args[Number(i)] ?? "")) : s;
};
