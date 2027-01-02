<script setup lang="ts">
import {computed} from 'vue'
import Glyph from '../observer/AtlasGlyph.vue'
import {ink} from './ink'
const props=defineProps<{kind:string}>()
const stamp=computed(()=>{
 const k=props.kind.toLowerCase()
 if(/war|battle|attack|army|bombard/.test(k))return ['conflicts',1] as const
 if(/vote|elect|minister|government|regime|constitutional/.test(k))return ['office',3] as const
 if(/diplom|pact|treaty|peace|sanction/.test(k))return ['relations',4] as const
 if(/econom|price|trade|tax|budget/.test(k))return ['economy',2] as const
 if(/protest|migration|unrest|civil/.test(k))return ['people',6] as const
 return ['news',0] as const
})
</script>
<template>
  <span :style="{color:ink(stamp[1]),verticalAlign:'middle'}"><Glyph :name="stamp[0]" /></span>
</template>
