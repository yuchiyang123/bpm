import type { Kit } from "../define";

export default {
  type: "paragraph",
  name: "說明文字", group: "版面", kind: "static",
  create: { label: "", props: { text: "寫一段給填表人看的說明。" } },
  glyph: '<path d="M4 6h40M4 12h36M4 18h40M4 24h20" />',
} satisfies Kit as Kit;
