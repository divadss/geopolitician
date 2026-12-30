import type {InjectionKey,Ref} from 'vue'
import type {AtlasCountry,AtlasRegion,World} from './api'
export const atlasContext:InjectionKey<{
  points:Ref<Map<string,{country:AtlasCountry;region?:AtlasRegion}>>
  world:Ref<World|undefined>
}> = Symbol('geographic-context')
