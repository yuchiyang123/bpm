import { tr } from "~/utils/tr";
import type { Kit } from "../define";

export default {
  type: "time",
  name: tr("時間"), group: tr("日期時間"),
  like: "date", mappable: true, preset: true,
  glyph: '<circle cx="24" cy="14" r="11" /><path d="M24 7.500V14l4.500 3" class="hot" />',
} satisfies Kit as Kit;
