// Store centers in CSS pixels. Query only neighboring cells, then apply
// the original exact collision rule, including angle and padding.
export class ScreenIndex<T extends { x: number; y: number }> {
  private cells = new Map<number, Map<number, T[]>>()
  private cellSize = 64
  private maxX = 0
  private maxY = 0

  add(item: T, halfWidth = 0, halfHeight = 0) {
    const col = Math.floor(item.x / this.cellSize), row = Math.floor(item.y / this.cellSize)
    let line = this.cells.get(row)
    if (!line) this.cells.set(row, line = new Map())
    let bucket = line.get(col)
    if (!bucket) line.set(col, bucket = [])
    bucket.push(item)
    this.maxX = Math.max(this.maxX, halfWidth)
    this.maxY = Math.max(this.maxY, halfHeight)
  }

  some(x: number, y: number, w: number, h: number, test: (item: T) => boolean) {
    const dx = w + this.maxX, dy = h + this.maxY
    const right = Math.floor((x + dx) / this.cellSize), bottom = Math.floor((y + dy) / this.cellSize)
    for (let r = Math.floor((y - dy) / this.cellSize); r <= bottom; r++) {
      const line = this.cells.get(r)
      if (!line) continue
      for (let c = Math.floor((x - dx) / this.cellSize); c <= right; c++) {
        if (line.get(c)?.some(test)) return true
      }
    }
    return false
  }
}

// Keep the first marker as the anchor and preserve input priority even
// when two overlapping groups fall on opposite sides of a cell boundary.
export function groupMarkers<T>(items: T[], project: (item: T) => { x: number; y: number }, separation: number) {
  const groups: T[][] = []
  const centers = new ScreenIndex<{ x: number; y: number; index: number }>()
  for (const item of items) {
    const { x, y } = project(item)
    let first = groups.length
    centers.some(x, y, separation, separation, p => {
      if (Math.abs(x - p.x) < separation && Math.abs(y - p.y) < separation) first = Math.min(first, p.index)
      return first === 0
    })
    if (first === groups.length) {
      centers.add({ x, y, index: first })
      groups.push([])
    }
    groups[first]!.push(item)
  }
  return groups
}
