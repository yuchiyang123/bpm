<template>
  <div v-if="!c" class="props">
    <h2 class="t-h3">{{ tr("表單") }}</h2>
    <label class="f"><span>{{ tr("名稱") }}</span><input v-model="designer.draft.name" class="input input--sm" maxlength="100"></label>
    <label class="f"><span>{{ tr("說明") }}</span><textarea v-model="designer.draft.description" class="input input--sm" rows="3" maxlength="500" /></label>
    <label class="f"><span>{{ tr("分類") }}</span><input v-model.trim="designer.draft.category" class="input input--sm" maxlength="30" list="form-categories" :placeholder="tr('例如：人事、採購、財務')"></label>
    <datalist id="form-categories"><option v-for="x in [tr('人事'), tr('採購'), tr('財務'), tr('總務'), tr('資訊')]" :key="x" :value="x" /></datalist>
    <p class="note">{{ tr("在「案件」可以照分類找。改了馬上生效，不用重新發布。") }}</p>
    <label class="f"><span>{{ tr("案件標題用哪個欄位") }}</span>
      <select class="input input--sm" :value="designer.draft.schema.titleKey ?? ''" @change="designer.draft.schema.titleKey = val($event) || null">
        <option value="">{{ tr("表單名稱") }}</option><option v-for="x in titleFields" :key="x.id" :value="x.key">{{ x.label }}</option>
      </select>
    </label>
    <details class="more" open>
      <summary>{{ tr("誰看得到、可以申請") }}</summary>
      <DesignAudience v-model="designer.draft.access.apply" :label="tr('誰可以申請')" :none="tr('所有人')" :empty="tr('沒有人可以申請')" />
      <p v-if="designer.draft.access.apply" class="note">{{ tr("其他人的申請清單裡不會出現這張表單，用網址也打不開。已經送出的案件不受影響。") }}</p>
    </details>
    <details class="more" open>
      <summary>{{ tr("誰可以查詢案件") }}</summary>
      <p class="note">{{ tr("申請人、經手的人和流程管理員本來就查得到。這裡加的人只能看，不能簽。") }}</p>
      <div class="f"><span>{{ tr("可以查全部的案件") }}</span><DesignAudience v-model="designer.draft.access.watch" :label="tr('可以查全部的案件')" :none="tr('不另外開放')" :empty="tr('沒有另外開放給誰')" /></div>
      <div class="f"><span>{{ tr("只能查自己部門的案件") }}</span><DesignAudience v-model="designer.draft.access.watchDepartment" :label="tr('只能查自己部門的案件')" :none="tr('不另外開放')" :empty="tr('沒有另外開放給誰')" /></div>
      <label class="ck"><input v-model="designer.draft.access.watchTeam" type="checkbox">{{ tr("主管可以查部屬的案件") }}</label>
      <label class="ck"><input v-model="designer.draft.access.handlersOnlyWhileWaiting" type="checkbox">{{ tr("經手的人處理完就不能再查") }}</label>
    </details>
    <p class="note mt-4">{{ tr("這兩項改了馬上生效，不用重新發布。只想藏某幾個欄位，請選那個元件，設定「誰看得到內容」。") }}</p>
    <p class="note mt-6">{{ tr("選一個元件就能改它的設定。") }}</p>
    <dl class="keys">
      <dt><kbd>↑</kbd> <kbd>↓</kbd></dt><dd>{{ tr("選上一個、下一個") }}</dd>
      <dt><kbd>Alt</kbd> <kbd>↑</kbd> <kbd>↓</kbd></dt><dd>{{ tr("移動元件") }}</dd>
      <dt><kbd>Alt</kbd> <kbd>←</kbd> <kbd>→</kbd></dt><dd>{{ tr("改寬度") }}</dd>
      <dt><kbd>Ctrl</kbd> <kbd>D</kbd></dt><dd>{{ tr("複製") }}</dd>
      <dt><kbd>Delete</kbd></dt><dd>{{ tr("刪除") }}</dd>
      <dt><kbd>Ctrl</kbd> <kbd>Z</kbd></dt><dd>{{ tr("復原，加 Shift 重做") }}</dd>
    </dl>
  </div>

  <div v-else :key="c.id" class="props">
    <h2 class="t-h3 flex items-center justify-between">{{ COMPONENT_NAMES[c.type] }}<button type="button" class="tool" @click="designer.selectedId = null">{{ tr("完成") }}</button></h2>
    <p v-for="i in problems" :key="i.message" class="error-text mt-2">{{ i.message }}</p>

    <label v-if="!['paragraph', 'divider', 'columns'].includes(c.type)" class="f"><span>{{ c.type === "button" ? tr("按鈕文字") : isInput(c) ? tr("標籤") : tr("標題") }}</span><input v-model="c.label" class="input input--sm" maxlength="100"></label>
    <template v-if="isInput(c)">
      <label class="f"><span>{{ tr("欄位代號") }}</span><input class="input input--sm" :value="c.key" :aria-invalid="!KEY_PATTERN.test(c.key) || undefined" @change="designer.renameKey(c!, val($event).trim())"></label>
      <label class="f"><span>{{ tr("說明") }}</span><input v-model="c.help" class="input input--sm" maxlength="300"></label>
      <DesignCalc v-if="kit.calc" :c="c" />
      <template v-if="!isCalculated(c)">
        <label v-if="kit.placeholder" class="f"><span>{{ tr("提示字") }}</span><input v-model="c.placeholder" class="input input--sm" maxlength="100"></label>
        <label class="ck"><input v-model="c.required" type="checkbox">{{ tr("必填") }}</label>
      </template>
    </template>
    <div v-if="kit.choice" class="f"><span>{{ tr("選項") }}</span><DesignOptions :model-value="c.options ?? []" @update:model-value="setOptions" /></div>
    <component :is="settingsView(c.type)" v-if="settingsView(c.type)" :c="c" />

    <details v-if="isInput(c) && !isCalculated(c) && (kit.limits || kit.preset)" class="more" open>
      <summary>{{ tr("檢查與預設值") }}</summary>
      <div v-if="kit.limits" class="pair">
        <label v-for="[key, label] in kit.limits.fields" :key="key" class="f"><span>{{ label }}</span><input class="input input--sm" :type="kit.limits.type" :value="r[key] ?? ''" @change="setRule(key, val($event))"></label>
      </div>
      <div v-if="kit.preset" class="f"><span>{{ tr("預設值") }}</span><FormField :c="{ ...c, label: kit.single ? tr('預設打開') : '', required: false, help: '', id: 'default' }" :model-value="defaultValue(c)" class="no-label" @update:model-value="c!.default = $event" /></div>
    </details>

    <details class="more" open>
      <summary>{{ tr("位置") }}</summary>
      <div class="f"><span>{{ tr("寬度") }}</span>
        <div class="seg"><button v-for="w in WIDTHS" :key="w[0]" type="button" class="tool" :aria-pressed="c.width === w[0]" @click="c.width = w[0]">{{ w[1] }}</button></div>
      </div>
      <div class="flex gap-1 mt-2"><button type="button" class="tool" @click="designer.nudge(c.id, -1)">{{ tr("往上移") }}</button><button type="button" class="tool" @click="designer.nudge(c.id, 1)">{{ tr("往下移") }}</button></div>
    </details>

    <details v-if="isInput(c) || c.type === 'button'" class="more" open>
      <summary>{{ tr("由誰填") }}</summary>
      <DesignOwner v-model="c.stages" />
    </details>
    <details v-if="isInput(c) || isContainer(c)" class="more" :open="!!c.readers">
      <summary>{{ tr("誰看得到內容") }}</summary>
      <DesignReaders v-model="c.readers" :self="c" />
    </details>
    <details class="more" :open="!!c.visibleWhen">
      <summary>{{ tr("什麼時候顯示") }}</summary>
      <DesignVisibility v-model="c.visibleWhen" :self="c" />
    </details>
    <div class="flex gap-1 mt-6"><button type="button" class="tool" @click="designer.duplicate(c.id)">{{ tr("複製") }}</button><button type="button" class="tool" @click="designer.remove(c.id)">{{ tr("刪除") }}</button></div>
  </div>
</template>

<script setup lang="ts">
import type { FormOption, FormRules } from "~/types/bpm";
import { KIT } from "~/kit";
import { settingsView } from "~/kit/views";
const designer = inject(designerKey)!;
const c = computed(() => designer.selected);
const kit = computed(() => KIT[c.value!.type]);
const problems = computed(() => designer.issues?.filter((i) => i.target === "form" && i.ref === c.value?.id) ?? []);
const r = computed(() => c.value!.rules!);

const WIDTHS = [[3, "¼"], [4, "⅓"], [6, "½"], [8, "⅔"], [9, "¾"], [12, tr("整排")]] as const;
const val = (e: Event) => (e.target as HTMLInputElement).value;
const titleFields = computed(() => inputsOf(designer.draft.schema).filter((x) => x.type === "text" && filledBy(x, null)));
const setRule = (k: keyof FormRules, v: string) => ((r.value as Record<string, unknown>)[k] = kit.value.limits?.type === "date" ? v || undefined : toNumber(v));
function setOptions(next: FormOption[]) {
  const x = c.value!;
  x.options = next;
  const has = (v: unknown) => next.some((o) => o.value === v);
  if (Array.isArray(x.default)) x.default = x.default.filter(has);
  else if (x.default != null && !has(x.default)) x.default = null;
}
</script>

<style scoped>
.props { padding: 1.1rem; }
.props > :deep(.f), .props > :deep(.pair), .props > :deep(.set) { margin-top: 0.9rem; }
.more { margin-top: 1.4rem; padding-top: 0.9rem; border-top: 1px solid var(--ui-border); }
summary { font-size: 0.9375rem; font-weight: 600; color: var(--ui-text-highlighted); cursor: pointer; }
.more > :not(summary) { margin-top: 0.7rem; }
.keys { display: grid; grid-template-columns: auto 1fr; gap: 0.5rem 0.9rem; margin-top: 0.9rem; font-size: 0.875rem; color: var(--ui-text-muted); }
.no-label :deep(> .field-label) { display: none; }
</style>
