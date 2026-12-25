<template>
  <div v-if="!c" class="props">
    <h2 class="t-h3">表單</h2>
    <label class="f"><span>名稱</span><input v-model="designer.draft.name" class="input input--sm" maxlength="100"></label>
    <label class="f"><span>說明</span><textarea v-model="designer.draft.description" class="input input--sm" rows="3" maxlength="500" /></label>
    <label class="f"><span>案件標題用哪個欄位</span>
      <select class="input input--sm" :value="designer.draft.schema.titleKey ?? ''" @change="designer.draft.schema.titleKey = val($event) || null">
        <option value="">表單名稱</option><option v-for="x in titleFields" :key="x.id" :value="x.key">{{ x.label }}</option>
      </select>
    </label>
    <p class="note mt-6">選一個元件就能改它的設定。</p>
    <dl class="keys">
      <dt><kbd>↑</kbd> <kbd>↓</kbd></dt><dd>選上一個、下一個</dd>
      <dt><kbd>Alt</kbd> <kbd>↑</kbd> <kbd>↓</kbd></dt><dd>移動元件</dd>
      <dt><kbd>Alt</kbd> <kbd>←</kbd> <kbd>→</kbd></dt><dd>改寬度</dd>
      <dt><kbd>Ctrl</kbd> <kbd>D</kbd></dt><dd>複製</dd>
      <dt><kbd>Delete</kbd></dt><dd>刪除</dd>
      <dt><kbd>Ctrl</kbd> <kbd>Z</kbd></dt><dd>復原，加 Shift 重做</dd>
    </dl>
  </div>

  <div v-else :key="c.id" class="props">
    <h2 class="t-h3 flex items-center justify-between">{{ COMPONENT_NAMES[c.type] }}<button type="button" class="tool" @click="designer.selectedId = null">完成</button></h2>
    <p v-for="i in problems" :key="i.message" class="error-text mt-2">{{ i.message }}</p>

    <template v-if="c.type === 'paragraph'">
      <label class="f"><span>內容</span><textarea v-model="p.text" class="input input--sm" rows="5" /></label>
    </template>
    <label v-else-if="c.type !== 'divider' && c.type !== 'columns'" class="f"><span>{{ c.type === "button" ? "按鈕文字" : isInput(c) ? "標籤" : "標題" }}</span><input v-model="c.label" class="input input--sm" maxlength="100"></label>

    <div v-if="c.type === 'heading'" class="f"><span>大小</span>
      <div class="seg"><button v-for="l in [2, 3]" :key="l" type="button" class="tool" :aria-pressed="(p.level ?? 2) === l" @click="p.level = l">{{ l === 2 ? "大" : "小" }}</button></div>
    </div>
    <div v-if="c.type === 'columns'" class="f"><span>欄數</span>
      <div class="seg"><button v-for="n in [2, 3, 4]" :key="n" type="button" class="tool" :aria-pressed="c.slots!.length === n" @click="columns(n)">{{ n }}</button></div>
    </div>

    <template v-if="c.type === 'button'">
      <label class="f"><span>按下去</span><select v-model="p.action" class="input input--sm"><option value="submit">送出</option><option value="draft">存草稿</option><option value="reset">重設</option><option value="custom">填入一個值</option></select></label>
      <template v-if="p.action === 'custom'">
        <label class="f"><span>填到</span><select v-model="p.setField" class="input input--sm"><option v-for="x in settable" :key="x.id" :value="x.key">{{ x.label }}</option></select></label>
        <label class="f"><span>值</span><input v-model="p.setValue" class="input input--sm"></label>
        <label class="ck"><input v-model="p.thenSubmit" type="checkbox">填完直接送出</label>
      </template>
      <div class="f"><span>樣式</span><div class="seg"><button v-for="v in (['solid', 'outline'] as const)" :key="v" type="button" class="tool" :aria-pressed="(p.variant ?? 'solid') === v" @click="p.variant = v">{{ v === "solid" ? "實心" : "外框" }}</button></div></div>
    </template>

    <template v-if="isInput(c)">
      <label class="f"><span>欄位代號</span><input class="input input--sm" :value="c.key" :aria-invalid="!KEY_PATTERN.test(c.key) || undefined" @change="designer.renameKey(c!, val($event).trim())"></label>
      <label class="f"><span>說明</span><input v-model="c.help" class="input input--sm" maxlength="300"></label>
      <label v-if="hasPlaceholder" class="f"><span>提示字</span><input v-model="c.placeholder" class="input input--sm" maxlength="100"></label>
      <label v-if="!p.sumFrom" class="ck"><input v-model="c.required" type="checkbox">必填</label>
    </template>
    <label v-else-if="c.type === 'section'" class="f"><span>說明</span><input v-model="c.help" class="input input--sm" maxlength="300"></label>

    <div v-if="isChoice(c)" class="f"><span>選項</span><DesignOptions :model-value="c.options ?? []" @update:model-value="setOptions" /></div>

    <div v-if="c.type === 'table'" class="f"><span>表格欄位</span>
      <div v-for="(col, i) in c.columns" :key="i" class="col">
        <input class="input input--sm" :value="col.label" :aria-label="`第 ${i + 1} 欄名稱`" @change="renameColumn(col, val($event))">
        <select v-model="col.type" class="input input--sm" :aria-label="`${col.label}的型別`" @change="col.type === 'select' ? (col.options ??= options('選項1', '選項2')) : delete col.options"><option v-for="t in columnTypes" :key="t[0]" :value="t[0]">{{ t[1] }}</option></select>
        <DesignOptions v-if="col.type === 'select'" v-model="col.options!" class="col-wide" />
        <div class="col-wide flex flex-wrap items-center gap-x-4">
          <label class="ck"><input v-model="col.required" type="checkbox">必填</label>
          <label v-if="isNumber(col.type)" class="ck"><input v-model="col.sum" type="checkbox">顯示合計</label>
          <button type="button" class="tool ml-auto" :disabled="c.columns!.length < 2" @click="c.columns!.splice(i, 1)">刪除</button>
        </div>
      </div>
      <button type="button" class="tool justify-self-start" @click="addColumn">新增欄位</button>
    </div>

    <details v-if="isInput(c)" class="more" open>
      <summary>格式與檢查</summary>
      <label v-if="isNumber(c.type) && sums.length" class="f"><span>自動計算</span><select class="input input--sm" :value="p.sumFrom ?? ''" @change="p.sumFrom = val($event) || undefined; if (p.sumFrom) c!.required = false"><option value="">不用，自己填</option><option v-for="s in sums" :key="s.id" :value="s.id">{{ s.label }}的合計</option></select></label>
      <div v-if="pairs" class="pair">
        <label v-for="x in pairs.fields" :key="x.key" class="f"><span>{{ x.label }}</span><input class="input input--sm" :type="pairs.type" :value="r[x.key] ?? ''" @change="setRule(x.key, val($event))"></label>
      </div>
      <template v-if="c.type === 'text'">
        <label class="f"><span>格式</span><select v-model="r.format" class="input input--sm"><option :value="undefined">不限</option><option value="email">Email</option><option value="phone">電話</option><option value="url">網址</option><option value="taxId">統一編號</option><option value="custom">自訂規則</option></select></label>
        <template v-if="r.format === 'custom'">
          <label class="f"><span>正規表示式</span><input v-model="r.pattern" class="input input--sm t-num" placeholder="[A-Z]{2}\d{4}"></label>
          <label class="f"><span>不符合時顯示</span><input v-model="r.patternMessage" class="input input--sm"></label>
        </template>
      </template>
      <div v-if="isNumber(c.type)" class="pair">
        <label class="f"><span>小數位數</span><input class="input input--sm" type="number" min="0" max="6" :value="p.decimals ?? ''" @change="p.decimals = num(val($event))"></label>
        <label class="f"><span>單位</span><input v-model="p.unit" class="input input--sm" placeholder="元、台"></label>
      </div>
      <div v-if="c.type === 'checkbox' || c.type === 'switch'" class="pair">
        <label class="f"><span>打開時流程看到</span><input v-model="p.trueValue" class="input input--sm" placeholder="是"></label>
        <label class="f"><span>關閉時流程看到</span><input v-model="p.falseValue" class="input input--sm" placeholder="否"></label>
      </div>
      <template v-if="c.type === 'file'">
        <div class="pair">
          <label class="f"><span>最多幾個</span><input class="input input--sm" type="number" min="1" max="20" :value="p.maxFiles ?? 5" @change="p.maxFiles = num(val($event)) || 5"></label>
          <label class="f"><span>每個幾 MB</span><input class="input input--sm" type="number" min="1" max="10" :value="p.maxSizeMb ?? 10" @change="p.maxSizeMb = Math.min(10, num(val($event)) || 10)"></label>
        </div>
        <label class="f"><span>可以傳的副檔名，用逗號隔開</span><input class="input input--sm" :value="p.accept?.join(', ')" placeholder="不限" @change="p.accept = val($event).split(/[,，\s]+/).map((x) => x.replace('.', '').toLowerCase()).filter(Boolean)"></label>
      </template>
      <div v-if="hasDefault && !p.sumFrom" class="f"><span>預設值</span><FormField :c="{ ...c, label: c.type === 'switch' || c.type === 'checkbox' ? '預設打開' : '', required: false, help: '', id: 'default' }" :model-value="defaultValue(c)" class="no-label" @update:model-value="c!.default = $event" /></div>
    </details>

    <details class="more" open>
      <summary>位置</summary>
      <div class="f"><span>寬度</span>
        <div class="seg"><button v-for="w in WIDTHS" :key="w[0]" type="button" class="tool" :aria-pressed="c.width === w[0]" @click="c.width = w[0]">{{ w[1] }}</button></div>
      </div>
      <div class="flex gap-1 mt-2"><button type="button" class="tool" @click="designer.nudge(c.id, -1)">往上移</button><button type="button" class="tool" @click="designer.nudge(c.id, 1)">往下移</button></div>
    </details>

    <details v-if="isInput(c) || c.type === 'button'" class="more" open>
      <summary>由誰填</summary>
      <DesignOwner v-model="c.stages" />
    </details>
    <details class="more" :open="!!c.visibleWhen">
      <summary>什麼時候顯示</summary>
      <DesignVisibility v-model="c.visibleWhen" :self="c" />
    </details>
    <div class="flex gap-1 mt-6"><button type="button" class="tool" @click="designer.duplicate(c.id)">複製</button><button type="button" class="tool" @click="designer.remove(c.id)">刪除</button></div>
  </div>
</template>

<script setup lang="ts">
import type { FormOption, FormRules, TableColumn } from "~/types/bpm";
const designer = inject(designerKey)!;
const c = computed(() => designer.selected);
const problems = computed(() => designer.issues?.filter((i) => i.target === "form" && i.ref === c.value?.id) ?? []);
const p = computed(() => c.value!.props!);
const r = computed(() => c.value!.rules!);

const WIDTHS = [[3, "¼"], [4, "⅓"], [6, "½"], [8, "⅔"], [9, "¾"], [12, "整排"]] as const;
const columnTypes = [["text", "文字"], ["number", "數字"], ["currency", "金額"], ["date", "日期"], ["select", "選單"], ["checkbox", "勾選"]] as const;
const val = (e: Event) => (e.target as HTMLInputElement).value;
const num = (s: string) => (s === "" || !Number.isFinite(Number(s)) ? undefined : Number(s));

const inputs = computed(() => inputsOf(designer.draft.schema));
const titleFields = computed(() => inputs.value.filter((x) => x.type === "text" && filledBy(x, null)));
const settable = computed(() => inputs.value.filter((x) => MAPPABLE.has(x.type)));
const sums = computed(() => inputs.value.filter((x) => x.type === "table").flatMap((t) => (t.columns ?? []).filter((x) => isNumber(x.type)).map((x) => ({ id: `${t.key}.${x.key}`, label: `${t.label}／${x.label}` }))));
const hasPlaceholder = computed(() => ["text", "textarea", "number", "currency", "select", "multiselect"].includes(c.value!.type));
const hasDefault = computed(() => !["file", "table", "daterange"].includes(c.value!.type));
const pairs = computed(() => {
  const f = (type: "number" | "date", a: keyof FormRules, la: string, b: keyof FormRules, lb: string) => ({ type, fields: [{ key: a, label: la }, { key: b, label: lb }] });
  switch (c.value!.type) {
    case "text": case "textarea": return f("number", "minLength", "最少字數", "maxLength", "最多字數");
    case "number": case "currency": return p.value.sumFrom ? null : f("number", "min", "最小", "max", "最大");
    case "date": case "daterange": return f("date", "minDate", "最早", "maxDate", "最晚");
    case "checkboxgroup": case "multiselect": return f("number", "minItems", "最少選幾項", "maxItems", "最多選幾項");
    case "table": return f("number", "minItems", "最少幾列", "maxItems", "最多幾列");
    default: return null;
  }
});
const setRule = (k: keyof FormRules, v: string) => ((r.value as Record<string, unknown>)[k] = pairs.value?.type === "date" ? v || undefined : num(v));
function setOptions(next: FormOption[]) {
  const x = c.value!;
  x.options = next;
  const has = (v: unknown) => next.some((o) => o.value === v);
  if (Array.isArray(x.default)) x.default = x.default.filter(has);
  else if (x.default != null && !has(x.default)) x.default = null;
}
function columns(n: number) {
  const slots = c.value!.slots!;
  // 減少欄數時，被收掉的欄位內容併到最後一欄，不會不見
  while (slots.length > n) { const gone = slots.pop()!; slots.at(-1)!.push(...gone); }
  while (slots.length < n) slots.push([]);
}
const columnKeys = () => new Set(c.value!.columns!.map((x) => x.key));
function renameColumn(col: TableColumn, label: string) {
  const old = `${c.value!.key}.${col.key}`;
  const taken = columnKeys();
  taken.delete(col.key);
  col.label = label;
  col.key = uniqueKey(label, taken);
  for (const x of inputs.value) if (x.props?.sumFrom === old) x.props.sumFrom = `${c.value!.key}.${col.key}`;
}
const addColumn = () => { const key = uniqueKey("欄位", columnKeys()); c.value!.columns!.push({ key, label: key, type: "text" }); };
</script>

<style scoped>
.props { padding: 1.1rem; }
.f { display: grid; gap: 0.3rem; margin-top: 0.9rem; min-width: 0; }
.f > span { font-size: 0.8125rem; color: var(--ui-text-toned); }
.f .seg { justify-self: start; }
.pair { display: grid; grid-template-columns: 1fr 1fr; gap: 0.6rem; align-items: end; }
.ck { display: inline-flex; align-items: center; gap: 0.5rem; min-height: 2.25rem; margin-top: 0.4rem; font-size: 0.9375rem; cursor: pointer; }
.ck input { width: 1.1rem; height: 1.1rem; accent-color: var(--ui-text-highlighted); }
.more { margin-top: 1.4rem; padding-top: 0.9rem; border-top: 1px solid var(--ui-border); }
summary { font-size: 0.9375rem; font-weight: 600; color: var(--ui-text-highlighted); cursor: pointer; }
.more > :not(summary) { margin-top: 0.7rem; }
.col { display: grid; grid-template-columns: 1fr 5.5rem; gap: 0.3rem; padding: 0.5rem; border: 1px solid var(--ui-border); border-radius: 8px; }
.col-wide { grid-column: 1 / -1; }
.col .ck { margin: 0; }
.keys { display: grid; grid-template-columns: auto 1fr; gap: 0.5rem 0.9rem; margin-top: 0.9rem; font-size: 0.875rem; color: var(--ui-text-muted); }
.no-label :deep(> .field-label) { display: none; }
</style>
