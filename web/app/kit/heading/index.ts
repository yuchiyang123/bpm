import { tr } from "~/utils/tr";
import type { Kit } from "../define";

export default {
  type: "heading",
  name: tr("標題"), group: tr("版面"), kind: "static",
  create: { props: { level: 2 } },
  glyph: '<path d="M4 9h26" stroke-width="4.500" /><path d="M4 18h36M4 23h24" opacity=".5" />',
} satisfies Kit as Kit;
