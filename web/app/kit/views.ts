// 每種元件的畫面檔，照資料夾名稱找。和 index.ts 分開，測試才不用讀 .vue。
import type { Component } from "vue";
import type { ComponentType } from "~/types/bpm";
import { KIT } from ".";

const pick = (files: Record<string, Component>, name: string) => (type: ComponentType): Component | undefined =>
  files[`./${type}/${name}.vue`] ?? files[`./${KIT[type]?.like}/${name}.vue`];
export const fieldView = pick(import.meta.glob<Component>("./*/field.vue", { eager: true, import: "default" }), "field");
export const readonlyView = pick(import.meta.glob<Component>("./*/readonly.vue", { eager: true, import: "default" }), "readonly");
export const settingsView = pick(import.meta.glob<Component>("./*/settings.vue", { eager: true, import: "default" }), "settings");
