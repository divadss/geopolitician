declare const __ATLAS_REVISION__: string

export function mapAsset(name: string) {
  return '/maps/' + name + '?v=' + __ATLAS_REVISION__
}
