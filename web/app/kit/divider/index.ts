import { tr } from "~/utils/tr";
import type { Kit } from "../define";

export default {
  type: "divider",
  name: tr("分隔線"), group: tr("版面"), kind: "static",
  create: { label: "" },
  glyph: '<path d="M4 6h40M4 22h40" opacity=".35" /><path d="M2 14h44" class="hot" />',
} satisfies Kit as Kit;
