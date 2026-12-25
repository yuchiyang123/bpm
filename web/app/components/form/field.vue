<template>
  <component :is="kit.grouped && !calculated ? 'fieldset' : 'div'" class="field" :data-error="error ? '' : undefined">
    <component :is="kit.grouped && !calculated ? 'legend' : 'label'" v-if="!kit.single" :for="kit.grouped ? undefined : uid" class="field-label">
      {{ c.label || tr("（沒有標籤）") }}<span v-if="c.required && !calculated" class="req">{{ tr("* 必填") }}</span>
    </component>
    <p v-if="c.help && !kit.single" :id="`${uid}-help`" class="note field-help">{{ c.help }}</p>

    <output v-if="calculated" :id="uid" class="calc" :class="{ 'is-none': !shownText }" v-bind="aria">{{ shownText || tr("自動帶出") }}</output>
    <component :is="fieldView(c.type)" v-else v-model="model" :c="c" :uid="uid" :aria="aria" v-bind="c.type === 'file' ? { preview } : {}" />

    <FormDays v-if="days?.length" :parts="days" />
    <p v-if="note" :id="`${uid}-note`" class="note" role="status">{{ note }}</p>
    <p v-if="error" :id="`${uid}-error`" class="error-text" role="alert">{{ error }}</p>
  </component>
</template>

<script setup lang="ts">
// 欄位的外框：標籤、說明、提醒、錯誤。輸入的部分在 kit/{type}/field.vue
import type { DayPart, FormComponent } from "~/types/bpm";
import { KIT } from "~/kit";
import { fieldView } from "~/kit/views";

const props = defineProps<{ c: FormComponent; error?: string; note?: string; days?: DayPart[]; preview?: boolean }>();
const model = defineModel<unknown>();
const uid = useId();
const kit = computed(() => KIT[props.c.type]);
const calculated = computed(() => isCalculated(props.c));
const shownText = computed(() => displayText(props.c, model.value));
const aria = computed(() => ({
  "aria-invalid": props.error ? true : undefined,
  "aria-required": (props.c.required && !calculated.value) || undefined,
  "aria-describedby": [props.c.help && `${uid}-help`, props.note && `${uid}-note`, props.error && `${uid}-error`].filter(Boolean).join(" ") || undefined,
}));
</script>

<style scoped>
.field { display: flex; flex-direction: column; gap: 0.35rem; min-width: 0; border: 0; padding: 0; margin: 0; }
legend.field-label { margin-bottom: 0.35rem; padding: 0; }
.field-help { margin-top: -0.2rem; }
/* 自動算出來的：沒有框，看得出來不能填 */
.calc { display: flex; align-items: center; min-height: 2.75rem; padding: 0.4rem 0.75rem; border-left: 2px solid var(--ui-text-highlighted); background: var(--ui-bg-muted); font-size: 1.0625rem; font-weight: 600; color: var(--ui-text-highlighted); font-variant-numeric: tabular-nums; overflow-wrap: anywhere; }
.calc.is-none { border-color: var(--ui-border-accented); font-size: 0.9375rem; font-weight: 400; color: var(--ui-text-muted); }
</style>
