export type Plot={dates:string[];lines:{name:string;path:string}[];high:number;low:number}
export function chartX(index:number, count:number) {
  return count < 2 ? 320 : 8 + 624 * index / (count - 1)
}
export function chartY(value:number, low:number, high:number) {
  return high === low ? 90 : 170 - 160 * (value - low) / (high - low)
}
export const inks=['#126358','#b34a25','#294daf','#803f88','#7c600c']
export const dashes=['','9 5','2 5','12 4 2 4','18 6']
function pattern(index:number){
  return dashes[index]?.split(' ').filter(Boolean).map(Number) ?? []
}
export function lineSample(index:number){
  let x=0
  const stops=pattern(index).map((length,i)=>{
    const from=x
    x+=length
    return (i%2?'transparent':'currentColor')+' '+from+'px '+x+'px'
  })
  return stops.length?'repeating-linear-gradient(to right,'+stops.join(',')+')':'currentColor'
}
export const night=['#71cfaf','#f6a05d','#8cbaff','#e9a1f2','#f7de74']
export function savePlot(chart:Plot,title:string,format:(v:number)=>string){
  const c=document.createElement('canvas')
  c.width=1560;c.height=680+42*chart.lines.length
  const pen=c.getContext('2d')
  if(!pen)return
  pen.fillStyle='#fffcf2'
  pen.fillRect(0,0,c.width,c.height)
  pen.fillStyle='#19323a'
  pen.font='bold 34px Georgia, serif'
  pen.fillText(title,48,62,1460)
  pen.font='25px sans-serif'
  pen.fillText('Geopolitician   /   '+chart.dates[0]+' – '+chart.dates.at(-1),48,107)
  pen.fillText(format(chart.high),48,168,1400)
  pen.fillText(format(chart.low),48,622,1400)
  pen.save()
  pen.translate(48,180)
  pen.scale(2.28,2.28)
  pen.strokeStyle='#c9cfcb'
  pen.lineWidth=.6
  pen.stroke(new Path2D('M8 10H632M8 90H632M8 170H632'))
  for(const [i,l] of chart.lines.entries()){
    pen.lineWidth=2;pen.lineCap='round'
    pen.setLineDash(pattern(i))
    pen.strokeStyle=inks[i]!
    pen.stroke(new Path2D(l.path))
  }
  pen.restore()
  for(const [i,l] of chart.lines.entries()){
    pen.fillStyle=inks[i]!
    const y=671+i*42
    pen.strokeStyle=inks[i]!
    pen.lineWidth=4
    pen.setLineDash(pattern(i).map(n=>n*2))
    pen.beginPath()
    pen.moveTo(48,y-8)
    pen.lineTo(144,y-8)
    pen.stroke()
    pen.fillText(l.name,166,y,1340)
  }
  c.toBlob(blob=>{
    if(!blob)return
    const a=document.createElement('a')
    a.href=URL.createObjectURL(blob)
    a.download='Geopolitician-'+chart.dates.at(-1)+'.png'
    a.click()
    setTimeout(()=>URL.revokeObjectURL(a.href),30000)
  })
}
