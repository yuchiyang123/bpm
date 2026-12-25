import type { Kit } from "../define";

export default {
  type: "divider",
  name: "分隔線", group: "版面", kind: "static",
  create: { label: "" },
  glyph: '<path d="M4 6h40M4 22h40" opacity=".35" /><path d="M2 14h44" class="hot" />',
} satisfies Kit as Kit;
