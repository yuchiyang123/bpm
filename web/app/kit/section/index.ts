import { tr } from "~/utils/tr";
import type { Kit } from "../define";

export default {
  type: "section",
  name: tr("區塊"), group: tr("版面"), kind: "container",
  create: () => ({ slots: [[]] }),
  glyph: '<rect x="2" y="3" width="44" height="22" rx="3" /><path d="M7 8.500h14" stroke-width="2.500" /><rect x="7" y="13" width="34" height="7" rx="1.500" stroke-dasharray="2 2" />',
} satisfies Kit as Kit;
