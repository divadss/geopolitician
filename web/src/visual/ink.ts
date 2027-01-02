import { prefs } from '../observer/preferences'
const night=['#79b9f4','#ef907c','#78d1b4','#edc36a','#c09af2','#9cca6b','#ed8abb','#70cfde','#f2ac72','#a5a9ed','#d5d479','#d897a0']
const day=['#24659d','#ae4030','#137561','#975800','#7746a4','#54761d','#ab387a','#09748c','#bd5610','#595ba9','#827019','#964c64']
const accessible=['#56b4e9','#e69f00','#009e73','#cc79a7','#f0e442','#0072b2','#d55e00','#a1b5b8','#a38de4','#b8e4d8','#ce9e7a','#829faa']
export const ink=(i:number)=> i<0?'#88959b':(prefs.contrast?accessible:prefs.theme==='light'?day:night)[i] ??
  'hsl('+Math.round(i*137.508%360)+' 56% '+(prefs.theme==='light'?38:70)+'%)'
