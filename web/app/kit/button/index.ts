import type { Kit } from "../define";

export default {
  type: "button",
  name: "按鈕", group: "版面", kind: "static",
  create: { label: "送出", width: 3, props: { action: "submit", variant: "solid" } },
  glyph: '<rect x="8" y="7" width="32" height="14" rx="7" class="fill" />',
} satisfies Kit as Kit;
