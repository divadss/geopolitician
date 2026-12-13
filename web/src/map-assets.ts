declare const __TILED__: boolean
declare const __ATLAS_REVISION__: string

export function mapAsset(name: string) {
  return '/maps/' + name + '?v=' + __ATLAS_REVISION__
}

export function flagAsset(id: string, sprite: 'catalog' | 'territorial' | 'successors' = 'catalog') {
  if (['ca-qc', 'au-wa', 'ca-ab', 'us-hi'].includes(id)) sprite = 'territorial'
  if (id.startsWith('sim-') || ['cat', 'bas', 'tib', 'cor', 'fla', 'ace', 'krd'].includes(id))
    sprite = 'successors'
  const file = __TILED__ && /^[\w-]+$/.test(id) ? sprite + '/' + id : sprite
  return '/flags/' + file + '.svg?v=' + __ATLAS_REVISION__ + '#flag-' + id
}
