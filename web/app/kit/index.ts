// 所有元件。順序就是元件庫裡的順序。
import type { ComponentType } from "~/types/bpm";
import type { Kit } from "./define";
import textKit from "./text";
import textareaKit from "./textarea";
import numberKit from "./number";
import currencyKit from "./currency";
import dateKit from "./date";
import timeKit from "./time";
import daterangeKit from "./daterange";
import periodKit from "./period";
import radioKit from "./radio";
import selectKit from "./select";
import checkboxgroupKit from "./checkboxgroup";
import multiselectKit from "./multiselect";
import checkboxKit from "./checkbox";
import switchKit from "./switch";
import employeeKit from "./employee";
import leavetypeKit from "./leavetype";
import leaverecordKit from "./leaverecord";
import fileKit from "./file";
import tableKit from "./table";
import headingKit from "./heading";
import paragraphKit from "./paragraph";
import dividerKit from "./divider";
import sectionKit from "./section";
import columnsKit from "./columns";
import buttonKit from "./button";

export const KITS: Kit[] = [
  textKit, textareaKit, numberKit, currencyKit, dateKit, timeKit, daterangeKit,
  periodKit, radioKit, selectKit, checkboxgroupKit, multiselectKit, checkboxKit, switchKit,
  employeeKit, leavetypeKit, leaverecordKit, fileKit, tableKit, headingKit, paragraphKit,
  dividerKit, sectionKit, columnsKit, buttonKit,
];
export const KIT = Object.fromEntries(KITS.map((k) => [k.type, k])) as Record<ComponentType, Kit>;
