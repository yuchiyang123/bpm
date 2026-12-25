import { tr } from "~/utils/tr";
import type { Kit } from "../define";

export default {
  type: "paragraph",
  name: tr("說明文字"), group: tr("版面"), kind: "static",
  create: { label: "", props: { text: tr("寫一段給填表人看的說明。") } },
  glyph: '<path d="M4 6h40M4 12h36M4 18h40M4 24h20" />',
} satisfies Kit as Kit;
