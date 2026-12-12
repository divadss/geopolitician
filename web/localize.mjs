import { parse } from 'vue/compiler-sfc'

// Compile template copy into ordinary reactive Vue bindings. Keep the underlying
// values of form options, API fields, routes and IDs independent of the language.
export const localize = {
  name: 'worldsim-template-labels',
  enforce: 'pre',
  transform(source, id) {
    if (!id.endsWith('.vue')) return
    const ast = parse(source, { filename:id }).descriptor.template?.ast
    if (!ast) return
    const edits = []
    function change({start,end}, code) { edits.push([start.offset,end.offset,code]) }
    function visit(node) {
      if (node.type === 2 && /[a-z]/i.test(node.content)) {
        const original = node.loc.source
        const space = original.match(/^\s*/)[0]
        const tail = original.match(/\s*$/)[0]
        change(node.loc, space + '{{ $t(' + JSON.stringify(node.content.trim()) + ') }}' + tail)
      }
      if (node.type === 5 && !node.content.content.startsWith('t('))
        change(node.loc, '{{ $t(' + node.content.content + ') }}')
      for (const attr of node.props ?? []) {
        if (attr.type !== 6 || !attr.value || !['placeholder','aria-label','title'].includes(attr.name)) continue
        change(attr.loc, ':' + attr.name + '="$t(' + JSON.stringify(attr.value.content).replaceAll('"','&quot;') + ')"')
      }
      if (node.tag === 'option' && !node.props.some(a => a.arg?.content === 'value' || a.name === 'value')) return
      for (const child of node.children ?? []) visit(child)
    }
    visit(ast)
    for (const [a,b,code] of edits.sort((x,y)=>y[0]-x[0])) source = source.slice(0,a) + code + source.slice(b)
    return { code:source, map:null }
  },
}
