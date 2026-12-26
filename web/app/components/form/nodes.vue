<template>
  <div class="form-grid">
    <template v-for="c in list" :key="c.id">
      <div v-if="ctx.shown.value.has(c.id)" :style="{ '--w': c.width }" :class="{ 'is-button': c.type === 'button' }">
        <fieldset v-if="c.type === 'section'" class="sec">
          <legend v-if="c.label" class="t-h3">{{ c.label }}</legend>
          <p v-if="c.help" class="note mb-3">{{ c.help }}</p>
          <FormNodes :list="c.slots![0]!" />
        </fieldset>
        <div v-else-if="c.type === 'columns'" class="cols" :style="{ '--n': c.slots!.length }">
          <FormNodes v-for="(s, i) in c.slots" :key="i" :list="s" />
        </div>
        <component :is="fieldView(c.type)" v-else-if="!isInput(c)" :c="c" v-bind="c.type === 'button' ? { onPress: () => ctx.press(c) } : {}" />
        <FormReadonly v-else-if="ctx.readonly" :c="c" :value="ctx.values[c.key]" />
        <FormField v-else v-model="ctx.values[c.key]" :c="c" :error="ctx.errors[c.key]" :note="ctx.notes.value[c.key]" :days="ctx.days.value[c.key]" :preview="ctx.preview" />
      </div>
    </template>
  </div>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
import { fieldView } from "~/kit/views";
defineProps<{ list: FormComponent[] }>();
const ctx = inject(formContextKey)!;
</script>

<style scoped>
.sec { padding-top: 1.25rem; border-top: 1px solid var(--ui-border); }
.form-grid > :first-child > .sec { padding-top: 0; border-top: 0; }
.sec legend { float: left; width: 100%; margin-bottom: 1rem; }
.sec legend + * { clear: both; }
.cols { display: grid; grid-template-columns: repeat(var(--n), minmax(0, 1fr)); gap: 1.25rem 1rem; }
@container (max-width: 35rem) { .cols { grid-template-columns: 1fr; } }
</style>
