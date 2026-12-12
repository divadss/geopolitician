declare const __ATLAS_REVISION__: string

export function mapAsset(name: string) {
  return '/maps/' + name + '?v=' + __ATLAS_REVISION__
}

export function flagAsset(id: string, sprite: 'catalog' | 'territorial' = 'catalog') {
  if (['ca-qc', 'au-wa', 'ca-ab', 'us-hi'].includes(id)) sprite = 'territorial'
  if (id.startsWith('sim-') || ['cat', 'bas', 'tib', 'cor', 'fla', 'ace', 'krd'].includes(id))
    return '/flags/successors.svg?v=' + __ATLAS_REVISION__ + '#flag-' + id
  return '/flags/' + sprite + '.svg?v=' + __ATLAS_REVISION__ + '#flag-' + id
}
