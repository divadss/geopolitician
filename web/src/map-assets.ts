declare const __ATLAS_REVISION__: string

export function mapAsset(name: string) {
  return '/maps/' + name + '?v=' + __ATLAS_REVISION__
}

export function flagAsset(id: string, sprite: 'catalog' | 'territorial' = 'catalog') {
  return '/flags/' + sprite + '.svg?v=' + __ATLAS_REVISION__ + '#flag-' + id
}
