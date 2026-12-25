import { tr } from "~/utils/tr";
import type { Kit } from "../define";

export default {
  type: "columns",
  name: tr("分欄"), group: tr("版面"), kind: "container",
  create: () => ({ label: "", slots: [[], []] }),
  glyph: '<rect x="2" y="4" width="20" height="20" rx="2" /><rect x="26" y="4" width="20" height="20" rx="2" />',
} satisfies Kit as Kit;
