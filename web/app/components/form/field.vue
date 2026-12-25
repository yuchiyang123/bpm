<template>
  <component :is="grouped ? 'fieldset' : 'div'" class="field" :data-error="error ? '' : undefined">
    <component :is="grouped ? 'legend' : 'label'" v-if="!single" :for="grouped ? undefined : uid" class="field-label">
      {{ c.label || "（沒有標籤）" }}<span v-if="c.required" class="req" title="必填">必填</span>
    </component>
    <p v-if="c.help && !single" :id="`${uid}-help`" class="note field-help">{{ c.help }}</p>

    <input v-if="c.type === 'text'" :id="uid" v-model="text" class="input" type="text" :inputmode="mode" :placeholder="c.placeholder" :maxlength="c.rules?.maxLength" v-bind="aria">
    <textarea v-else-if="c.type === 'textarea'" :id="uid" v-model="text" class="input" :rows="c.props?.rows ?? 3" :placeholder="c.placeholder" :maxlength="c.rules?.maxLength" v-bind="aria" />

    <div v-else-if="isNumber(c.type)" class="num-box">
      <input :id="uid" class="input t-num" type="text" inputmode="decimal" autocomplete="off" :placeholder="c.placeholder" :readonly="!!c.props?.sumFrom" :value="typing ?? (c.type === 'currency' ? formatNumber(model) : (model ?? ''))" v-bind="aria" @focus="typing = model == null ? '' : String(model)" @input="typeNumber" @blur="typing = null">
      <span v-if="c.props?.unit" class="num-unit">{{ c.props.unit }}</span>
    </div>

    <input v-else-if="c.type === 'date' || c.type === 'time'" :id="uid" v-model="text" class="input" :type="c.type" :min="c.rules?.minDate" :max="c.rules?.maxDate" v-bind="aria">
    <div v-else-if="c.type === 'daterange'" class="range">
      <input :value="range.start ?? ''" class="input" type="date" aria-label="開始日期" :max="range.end ?? c.rules?.maxDate" :min="c.rules?.minDate" v-bind="aria" @input="setRange('start', $event)">
      <span aria-hidden="true">到</span>
      <input :value="range.end ?? ''" class="input" type="date" aria-label="結束日期" :min="range.start ?? c.rules?.minDate" :max="c.rules?.maxDate" v-bind="aria" @input="setRange('end', $event)">
    </div>

    <select v-else-if="c.type === 'select'" :id="uid" v-model="text" class="input" v-bind="aria">
      <option value="">{{ c.placeholder || "請選擇" }}</option>
      <option v-for="o in c.options" :key="o.value" :value="o.value">{{ o.label }}</option>
    </select>
    <USelectMenu v-else-if="c.type === 'multiselect'" :id="uid" v-model="list" multiple :items="c.options ?? []" value-key="value" :placeholder="c.placeholder || '可以選多個'" :search-input="{ placeholder: '搜尋選項' }" size="xl" class="w-full multi" v-bind="aria">
      <template #empty>沒有符合的選項</template>
    </USelectMenu>

    <div v-else-if="c.type === 'radio' || c.type === 'checkboxgroup'" class="picks">
      <label v-for="o in c.options" :key="o.value" class="pick">
        <input v-if="c.type === 'radio'" v-model="text" type="radio" :name="uid" :value="o.value" v-bind="aria">
        <input v-else v-model="list" type="checkbox" :value="o.value" v-bind="aria">
        <span>{{ o.label }}</span>
      </label>
      <button v-if="c.type === 'radio' && !c.required && model" type="button" class="tool" @click="model = null">清除</button>
    </div>

    <label v-else-if="c.type === 'checkbox' || c.type === 'switch'" class="single" :class="{ 'is-switch': c.type === 'switch' }">
      <input v-model="flag" type="checkbox" :role="c.type === 'switch' ? 'switch' : undefined" v-bind="aria">
      <span><span class="field-label">{{ c.label }}<span v-if="c.required" class="req">必填</span></span><span v-if="c.help" :id="`${uid}-help`" class="note block">{{ c.help }}</span></span>
    </label>

    <FormFiles v-else-if="c.type === 'file'" v-model="files" :c="c" :preview="preview" />
    <FormTable v-else-if="c.type === 'table'" v-model="rows" :c="c" />

    <p v-if="error" :id="`${uid}-error`" class="error-text" role="alert">{{ error }}</p>
  </component>
</template>

<script setup lang="ts">
import type { FileValue, FormComponent } from "~/types/bpm";

const props = defineProps<{ c: FormComponent; error?: string; preview?: boolean }>();
const model = defineModel<unknown>();
const uid = useId();
const typing = ref<string | null>(null);

const single = computed(() => props.c.type === "checkbox" || props.c.type === "switch");
const grouped = computed(() => ["radio", "checkboxgroup", "daterange", "table", "file"].includes(props.c.type));
const mode = computed(() => ({ email: "email", phone: "tel", url: "url", taxId: "numeric" } as const)[props.c.rules?.format as "email"] ?? "text");
const aria = computed(() => ({
  "aria-invalid": props.error ? true : undefined,
  "aria-required": props.c.required || undefined,
  "aria-describedby": [props.c.help && `${uid}-help`, props.error && `${uid}-error`].filter(Boolean).join(" ") || undefined,
}));

const text = computed({ get: () => (model.value ?? "") as string, set: (v) => (model.value = v === "" ? null : v) });
const flag = computed({ get: () => model.value === true, set: (v) => (model.value = v) });
const asArray = <T>() => computed<T[]>({ get: () => (Array.isArray(model.value) ? model.value : []), set: (v) => (model.value = v) });
const list = asArray<string>();
const files = asArray<FileValue>();
const rows = asArray<Record<string, unknown>>();
const range = computed(() => (model.value ?? {}) as { start?: string | null; end?: string | null });
const setRange = (k: "start" | "end", e: Event) => (model.value = { start: null, end: null, ...range.value, [k]: (e.target as HTMLInputElement).value || null });

function typeNumber(e: Event) {
  const s = (e.target as HTMLInputElement).value;
  typing.value = s;
  const n = Number(s.replace(/,/g, ""));
  // 打到一半的「-」「1.」先不動；看不懂的字原樣留著讓檢查指出來
  model.value = s.trim() === "" ? null : Number.isFinite(n) ? n : s;
}
</script>

<style scoped>
.field { display: flex; flex-direction: column; gap: 0.35rem; min-width: 0; border: 0; padding: 0; margin: 0; }
.field-label { font-size: 0.9375rem; font-weight: 550; color: var(--ui-text-highlighted); line-height: 1.5; }
legend.field-label { margin-bottom: 0.35rem; padding: 0; }
.field-help { margin-top: -0.2rem; }
.req { margin-left: 0.4rem; font-size: 0.75rem; font-weight: 400; color: var(--ui-text-muted); }
.num-box { position: relative; }
.num-box input:read-only { background: var(--ui-bg-muted); }
.num-unit { position: absolute; right: 0.75rem; top: 50%; transform: translateY(-50%); font-size: 0.875rem; color: var(--ui-text-muted); pointer-events: none; }
.range { display: grid; grid-template-columns: 1fr auto 1fr; align-items: center; gap: 0.5rem; }
@container (max-width: 24rem) { .range { grid-template-columns: 1fr; } }
.picks { display: flex; flex-wrap: wrap; gap: 0.5rem; }
.pick { position: relative; display: inline-flex; align-items: center; gap: 0.55rem; min-height: 2.75rem; padding: 0 0.95rem; border: 1px solid var(--ui-border-accented); border-radius: var(--ui-radius); background: var(--ui-bg-elevated); cursor: pointer; transition: border-color var(--duration-micro) ease, transform var(--duration-spring) var(--ease-spring); }
.pick:active { transform: scale(0.97); }
.pick:has(:checked) { border-color: var(--ui-text-highlighted); box-shadow: inset 0 0 0 1px var(--ui-text-highlighted); }
.pick:has(:focus-visible) { outline: 2px solid var(--ui-primary); outline-offset: 2px; }
.pick input:focus-visible { outline: none; }
input[type="radio"], input[type="checkbox"]:not([role]) { flex: none; appearance: none; display: grid; place-items: center; width: 1.1rem; height: 1.1rem; border: 1.5px solid var(--ui-text-muted); background: transparent; cursor: pointer; }
input[type="radio"] { border-radius: 50%; }
input[type="checkbox"]:not([role]) { border-radius: 4px; }
input[type="radio"]::after { content: ""; width: 0.5rem; height: 0.5rem; border-radius: 50%; background: var(--ui-text-highlighted); transform: scale(0); transition: transform var(--duration-spring) var(--ease-spring); }
input[type="checkbox"]:not([role])::after { content: ""; width: 0.3rem; height: 0.58rem; margin-top: -0.12rem; border: solid var(--ui-bg); border-width: 0 2px 2px 0; transform: rotate(45deg) scale(0); transition: transform var(--duration-spring) var(--ease-spring); }
input:checked { border-color: var(--ui-text-highlighted); }
input[type="checkbox"]:not([role]):checked { background: var(--ui-text-highlighted); }
input[type="radio"]:checked::after { transform: scale(1); }
input[type="checkbox"]:not([role]):checked::after { transform: rotate(45deg) scale(1); }
.single { display: flex; align-items: flex-start; gap: 0.7rem; min-height: 2.75rem; padding-block: 0.55rem; cursor: pointer; }
.single input { margin-top: 0.2rem; }
input[role="switch"] { flex: none; appearance: none; width: 2.6rem; height: 1.5rem; margin-top: 0; border-radius: var(--radius-pill); background: var(--ui-border-accented); cursor: pointer; transition: background-color var(--duration-hover) ease; }
input[role="switch"]::after { content: ""; display: block; width: 1.1rem; height: 1.1rem; margin: 0.2rem; border-radius: 50%; background: var(--ui-bg-elevated); transition: transform var(--duration-spring) var(--ease-spring); }
input[role="switch"]:checked { background: var(--ui-text-highlighted); }
input[role="switch"]:checked::after { transform: translateX(1.1rem); }
.multi { min-height: 2.75rem; background: var(--ui-bg-elevated); }
</style>
