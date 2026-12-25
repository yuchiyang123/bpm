<template>
  <div class="pre">
    <div class="pre-bar">
      <label class="flex items-center gap-2"><span class="note">{{ tr("以誰的角度看") }}</span>
        <select v-model="stage" class="input input--sm" style="width: auto"><option value="">{{ tr("申請人") }}</option><option v-for="s in stages" :key="s.id" :value="s.id">{{ s.stageName }}</option></select>
      </label>
      <div class="seg"><button v-for="w in WIDTHS" :key="w[0]" type="button" class="tool" :aria-pressed="width === w[0]" @click="width = w[0]">{{ w[1] }}</button></div>
    </div>
    <div class="pre-sheet" :style="{ maxWidth: `${width}px` }">
      <h1 class="t-h2">{{ designer.draft.name }}</h1>
      <p class="note mt-1 mb-8">{{ designer.draft.description }}</p>
      <FormRenderer :key="stage" :schema="designer.draft.schema" :values="values" :view="stage ? 'stage' : 'fill'" :stage="stage || null" preview :calc="{ draftId: designer.id }" :before-calc="designer.save" @submit="notice.ok(tr('檢查通過'), tr('這是預覽，沒有真的送出。'))" @draft="notice.ok(tr('這是預覽，不會存草稿'))" @reset="reset">
        <template #default="{ submit, hasSubmit }"><button v-if="!hasSubmit" type="button" class="btn-ink mt-6" @click="submit">{{ stage ? tr("完成這一關") : tr("送出申請") }}</button></template>
      </FormRenderer>
    </div>
  </div>
</template>

<script setup lang="ts">
import type { FormValues } from "~/types/bpm";
const designer = inject(designerKey)!;
const notice = useNotice();
const WIDTHS = [[832, tr("電腦")], [375, tr("手機")]] as const;
const width = ref<number>(832);
const stage = ref("");
const values = ref<FormValues>({});
const reset = () => (values.value = initialValues(designer.draft.schema));
reset();
const stages = computed(() => designer.flow?.nodes.filter((n) => inputsOf(designer.draft.schema).some((c) => c.stages?.includes(n.id))).toSorted((a, b) => a.positionY - b.positionY) ?? []);
</script>

<style scoped>
.pre { height: 100%; overflow-y: auto; padding: 1.25rem var(--gutter) 4rem; }
.pre-bar { display: flex; flex-wrap: wrap; justify-content: center; gap: 0.75rem 1.5rem; margin-bottom: 1.5rem; }
.pre-sheet { margin-inline: auto; padding: clamp(1.1rem, 4vw, 2.5rem); border: 1px solid var(--ui-border); border-radius: var(--radius-card); background: var(--ui-bg); transition: max-width var(--duration-spring) var(--ease-spring); }
</style>
