import { optionLabel, options, type Kit } from "../define";

export default {
  type: "select",
  name: "下拉選單", placeholder: true, group: "選擇",
  mappable: true, choice: true, preset: true, emptyMessage: "請選擇",
  create: () => ({ options: options("選項一", "選項二") }),
  text: optionLabel,
  glyph: '<rect x="2" y="8" width="44" height="12" rx="2" /><path d="M7 14h16" /><path d="M37 12.500l2.500 2.800 2.500-2.800" class="hot" />',
} satisfies Kit as Kit;
