<script setup lang="ts">
import {computed,ref,shallowRef,watch} from 'vue'
import {request} from './api'
import {mapAsset} from './map-assets'
import {shapes} from './atlas-silhouette'
import {commerceName as label,type CommerceView,type TradeRow} from './commerce'
import {dated,decimal,place,ratio,tx} from './states/catalog'
import {normalizeSearch} from './states/powers'
import {tradeContents,tradeShipments} from './trade-shipments'
import {valueRanks} from './value-ranking'
import {durationLabel,numberFormat,periodLabel} from './format'

const props=defineProps<{worldId:string;country:string;period:string;archive:string}>()
const dialog=ref<HTMLDialogElement>()
const opened=ref(false)
const busy=ref(false)
const failed=ref(false)
const retry=ref(0)
const sector=ref('Chips')
const partner=ref('')
const tab=ref('flows')
const marketView=computed(()=>tab.value!=='domestic'&&tab.value!=='losses')
const mode=ref<'bought'|'sold'|'supplierShare'>('bought')
const sort=ref<'imports'|'exports'|'supplierShare'|'price'|'days'>('exports')
const search=ref('')
const regionQuery=ref('')
const regionOrder=ref<'delivered'|'distributed'|'access'|'price'>('delivered')
const data=shallowRef<CommerceView>()
const map=ref('')
const book=computed(()=>data.value?.book)
const product=computed(()=>book.value?.products.find(x=>x.id===sector.value))
const physical=computed(()=>!['IT','Finance','Freight','Insurance','Licences'].includes(sector.value))
const rows=computed(()=>data.value?.rows??[])
const selected=computed(()=>rows.value.find(r=>r.id===partner.value))
const invoice=computed(()=>book.value?.invoices.find(x=>x.seller===partner.value))
const bill=computed(()=>mode.value==='bought'?invoice.value:selected.value?.sale)
const imports=computed(()=>{
  // Use the invoices even for an archived month settled under older budget rules.
  let net=0,freight=0,duty=0
  for (const purchase of book.value?.invoices??[]) {
    net+=purchase.amount
    freight+=purchase.freight
    duty+=purchase.duty
  }
  const cost=net+freight+duty
  const approved=data.value?.orders?.approvedUsd
  const balance=approved===undefined?null:approved-cost
  return {net,freight,duty,cost,approved,balance:balance!==null&&Math.abs(balance)<1e-8?0:balance}
})
const pointName=(id:string)=>rows.value.some(r=>r.id===id)?place(id):label(id)
const contents=computed(()=>tradeContents(bill.value))
const shipments=computed(()=>physical.value?tradeShipments(bill.value,contents.value):[])
const home=computed(()=>rows.value.find(r=>r.id===props.country))
const periods=computed(()=>book.value?.history.map(h=>{
  const k=book.value!.products.findIndex(p=>p.id===sector.value)
  return {month:h.month,balance:(h.exports[k]??0)-(h.imports[k]??0),price:h.prices[k]??1}
})??[])
const amplitude=computed(()=>Math.max(.0001,...periods.value.map(x=>Math.abs(x.balance))))
const digits=numberFormat({maximumSignificantDigits:4}).format
const money=(n:number)=>digits(n)+' mil. USD'
const risk=computed(()=>book.value?.products.slice(0,15).filter(p=>p.demand>0&&(p.unmet>0||p.days<7||p.supplierShare>.65))
  .sort((a,b)=>a.days-b.days)??[])
const countryRanks=computed(()=>{
  const key=sort.value
  const format=key==='supplierShare'?ratio:key==='price'||key==='days'?decimal:money
  return valueRanks(rows.value,r=>r[key],format,false)
})
const ranked=computed(()=>{
  const query=normalizeSearch(search.value)
  return query?countryRanks.value.filter(r=>normalizeSearch(r.id+' '+place(r.id)).includes(query)):countryRanks.value
})
const moved=computed(()=>book.value?.regions.reduce((sum,r)=>sum+r.delivered,0)??0)
const regions=computed(()=>{
  const key=regionOrder.value
  const direction=key==='access'?1:-1
  return [...book.value?.regions??[]].sort((a,b)=>direction*(a[key]-b[key])||a.region.localeCompare(b.region))
})
const districts=computed(()=>{
  const query=normalizeSearch(regionQuery.value)
  return query?regions.value.filter(r=>normalizeSearch(r.region+' '+place(r.region)).includes(query)):regions.value
})
const flows=computed(()=>rows.value.filter(r=>r.id!==props.country&&r[mode.value]>0).sort((a,b)=>b[mode.value]-a[mode.value]))
const max=computed(()=>flows.value[0]?.[mode.value]||1)
const shown=computed(()=>mode.value==='supplierShare'?flows.value:flows.value.filter((r,i)=>i<16||r.id===partner.value))
const x=(r:TradeRow)=>(180+(r.longitude??0))*2
const y=(r:TradeRow)=>(90-(r.latitude??0))*2
function arc(r:TradeRow,h:TradeRow){
  const u=x(r),v=x(h),a=y(r),b=y(h)
  const dest=Math.abs(u-v)>360?v+(u>v?720:-720):v
  const path=(shift:number)=>'M'+(u+shift)+','+a+' Q'+((u+dest)/2+shift)+','+Math.max(3,Math.min(a,b)-Math.abs(u-dest)*.19)+' '+(dest+shift)+','+b
  return path(0)+(dest!==v?path(dest>v?-720:720):'')
}
const previous=ref<{month:string;totals:Record<string,number>}>()
function visit(view:CommerceView){
  if(props.archive)return
  const key=['commerce',props.worldId,view.branchId,props.country].join('.')
  try {
    const saved=localStorage.getItem(key)
    const last=saved?JSON.parse(saved):null
    previous.value=last?.month<view.month&&last.totals?last:undefined
    const totals=Object.fromEntries(view.book.products.map(p=>[p.id,p.exports-p.imports]))
    localStorage.setItem(key,JSON.stringify({month:view.month,totals}))
  }catch{previous.value=undefined}
}
const difference=computed(()=>{
  const p=product.value,old=previous.value?.totals[sector.value]
  return p&&typeof old==='number'?p.exports-p.imports-old:null
})
function show(){
  data.value=undefined
  previous.value=undefined
  dialog.value?.showModal()
  opened.value=true
}
watch([opened,sector,()=>props.period,()=>props.country,()=>props.archive,()=>props.worldId,retry],async([open,productId],_,cleanup)=>{
  if(!open)return
  const controller=new AbortController()
  const signal=controller.signal
  cleanup(()=>controller.abort())
  busy.value=true
  failed.value=false
  try{
    const query=new URLSearchParams({country:props.country,product:productId})
    if(props.archive)query.set('date',props.archive)
    const [result,land]=await Promise.all([
      request<CommerceView>('/'+encodeURIComponent(props.worldId)+'/commerce?'+query,{signal}),
      map.value?null:fetch(mapAsset('countries.geojson'),{signal}).then(r=>r.json()).catch(()=>null)
    ])
    if(signal.aborted)return
    if(land)map.value=shapes(land)
    if(data.value?.month!==result.month)visit(result)
    data.value=result
    if(!partner.value||!flows.value.some(r=>r.id===partner.value))partner.value=flows.value[0]?.id??''
  }catch{if(!signal.aborted)failed.value=true}
  finally{if(!signal.aborted)busy.value=false}
})
watch(mode,()=>{partner.value=flows.value[0]?.id??''})
watch(()=>props.country,()=>{regionQuery.value='';search.value=''})
watch(physical,goods=>{if(!goods&&sort.value==='days')sort.value='exports'})
const tabs=computed(()=>[
  ['flows',tx('Trade routes','Obchodní směry')],['goods',tx('Supply and prices','Zásoby a ceny')],
  ['domestic',tx('Regions','Regiony')],['rank',tx('Rankings','Žebříčky')],['losses',tx('Orders and payments','Objednávky a platby')]
] as const)
</script>
<template>
  <button class="commerce-open" type="button" aria-haspopup="dialog" @click="show">{{ tx('World trade','Světový obchod') }} <span aria-hidden="true">↗</span></button>
  <Teleport to="body">
    <dialog ref="dialog" aria-labelledby="commerce-heading" @close="opened=false" @keydown.stop>
      <div class="top">
        <div><small>{{ place(country) }} · {{ periodLabel(data?.month??period) }}</small>
          <h2 id="commerce-heading">{{ tx('World trade','Světový obchod') }}</h2></div>
        <select v-if="book&&marketView" v-model="sector" :aria-label="tx('Market','Trh')">
          <option v-for="p in book.products" :key="p.id" :value="p.id">{{ label(p.id) }}</option>
        </select>
        <button class="close" :aria-label="tx('Close','Zavřít')" @click="dialog?.close()">×</button>
      </div>
      <nav :aria-label="tx('Trade views','Přehledy obchodu')">
        <button v-for="[key,name] in tabs" :key="key" :aria-pressed="tab===key" @click="tab=key">{{ name }}</button>
      </nav>
      <main v-if="opened" :aria-busy="busy">
        <p v-if="failed" role="alert">{{ tx('No market report is available for this date.','Pro toto datum není přehled dostupný.') }}
          <button @click="retry++">{{ tx('Retry','Zkusit znovu') }}</button></p>
        <p v-else-if="busy" role="status">{{ tx('Loading market…','Načítám trh…') }}</p>
        <template v-else-if="book&&product">
          <div v-if="marketView" class="strip">
            <div>{{ tx('Imports','Dovoz') }}<strong>{{ money(product.imports) }}</strong></div>
            <div>{{ tx('Exports','Vývoz') }}<strong>{{ money(product.exports) }}</strong></div>
            <div>{{ tx('Balance','Saldo') }}<strong :class="{warning:product.exports<product.imports}">{{ money(product.exports-product.imports) }}</strong></div>
            <div>{{ tx('Main supplier','Hlavní dodavatel') }}<strong>{{ place(product.supplier) }} · {{ ratio(product.supplierShare) }}</strong></div>
          </div>
          <p v-if="marketView&&previous&&difference!==null">{{ tx('Balance change since last visit','Změna salda od poslední návštěvy') }} · {{ periodLabel(previous.month) }} · {{ money(difference) }}</p>
          <template v-if="tab==='flows'">
            <div class="switch">
              <button v-for="key in (['bought','sold','supplierShare'] as const)" :key="key" :aria-pressed="mode===key" @click="mode=key">
                {{ key==='bought'?tx('Imports from','Dovoz z'):key==='sold'?tx('Exports to','Vývoz do'):tx('Dependence','Závislost') }}
              </button>
            </div>
            <div class="split">
              <div>
                <svg v-if="home" viewBox="0 0 720 360" :aria-label="label(sector)" role="group">
                  <path :d="map" fill="#314c59" stroke="#142934" stroke-width=".6" />
                  <template v-if="mode!=='supplierShare'">
                    <path
                      v-for="r in shown" :key="r.id" :d="arc(r,home)" fill="none"
                      :stroke="r.id===partner?'#ffe89a':mode==='bought'?'#65d6c1':'#85b9fa'"
                      :stroke-width=".8+3*r[mode]/max" :opacity="r.id===partner?1:.54"
                    />
                    <circle :cx="x(home)" :cy="y(home)" r="5" fill="#fff" />
                  </template>
                  <circle
                    v-for="r in shown" :key="r.id" :cx="x(r)" :cy="y(r)" :r="r.id===partner?6:3.5"
                    :fill="mode!=='supplierShare'?'#d7effa':r.supplierShare>.65?'#ffa36e':'#64cbbd'"
                    :stroke="r.id===partner?'#ffe89a':'#152731'" stroke-width="1.5" @click="partner=r.id"
                  >
                    <title>{{ place(r.id) }} · {{ mode==='supplierShare'?ratio(r.supplierShare):money(r[mode]) }}</title>
                  </circle>
                </svg>
                <small>{{ mode==='supplierShare'?tx('Orange indicates a single supplier above 65% of imports.','Oranžová označuje země s více než 65 % dovozu od jednoho dodavatele.'):tx('Largest bilateral flows. Line thickness shows value.','Největší obchodní toky. Tloušťka čáry značí hodnotu.') }}</small>
              </div>
              <div class="partners">
                <small>{{ mode==='supplierShare'?tx('Largest supplier','Hlavní dodavatel'):'mil. USD' }}</small>
                <button v-for="r in flows" :key="r.id" :aria-pressed="r.id===partner" @click="partner=r.id">
                  <span>{{ place(r.id) }}</span><b>{{ mode==='supplierShare'?ratio(r.supplierShare):digits(r[mode]) }}</b>
                </button>
                <p v-if="!flows.length">{{ tx('No flows this month.','Tento měsíc bez obchodů.') }}</p>
              </div>
            </div>
            <section v-if="selected">
              <h3>{{ place(partner) }} · {{ label(sector) }}</h3>
              <p v-if="mode==='supplierShare'">{{ tx('Largest supplier','Hlavní dodavatel') }} · {{ place(selected.supplier) }} · {{ ratio(selected.supplierShare) }}</p>
              <template v-else>
                <p>{{ tx('Imports','Dovoz') }} {{ money(selected.bought) }} · {{ tx('Exports','Vývoz') }} {{ money(selected.sold) }}</p>
                <h4 v-if="bill">{{ tx('Monthly invoice for all markets','Měsíční faktura za všechny trhy') }} · {{ mode==='bought'?tx('Imports','Dovoz'):tx('Exports','Vývoz') }}</h4>
                <small v-else>{{ tx('No invoice in this direction this month.','Tento měsíc v tomto směru nevznikla žádná faktura.') }}</small>
                <dl v-if="bill">
                  <div class="invoice-value">
                    <dt>{{ tx('Invoice value','Hodnota faktury') }}</dt><dd>{{ money(bill.amount) }}</dd>
                    <dd v-if="contents && contents.goods>=1e-8 && contents.services>=1e-8" class="charges">
                      <span>{{ tx('Goods','Zboží') }} {{ money(contents.goods) }}</span>
                      <span>{{ tx('Services','Služby') }} {{ money(contents.services) }}</span>
                    </dd>
                  </div>
                  <div><dt>{{ tx('Invoice currency','Měna faktury') }}</dt><dd>{{ digits(bill.amount*bill.fx) }} mil. {{ bill.currency }}</dd></div>
                  <div v-for="(shipment,index) in shipments" :key="index" class="dispatch">
                    <dt>{{ index?tx('Second route','Druhá trasa'):tx('Route','Trasa') }}</dt>
                    <dd>{{ label(shipment.mode) }}<template v-if="shipment.via"> · {{ pointName(shipment.via) }}</template> · {{ durationLabel(shipment.days,'day') }}</dd>
                    <dd v-if="shipment.amount!=null" class="charges">
                      <span>{{ tx('Goods','Zboží') }} {{ money(shipment.amount) }}</span>
                      <span>{{ tx('Freight','Dopravné') }} {{ money(shipment.freight) }}</span>
                    </dd>
                  </div>
                  <div><dt>{{ tx('Insured','Pojištěno') }}</dt><dd>{{ money(bill.insured) }}</dd></div>
                  <div><dt>{{ tx('Offset','Započteno') }}</dt><dd>{{ money(bill.netted) }}</dd></div>
                  <div><dt>{{ tx('Freight charge','Dopravné') }}</dt><dd>{{ money(bill.freight) }}</dd></div>
                  <div><dt>{{ tx('Duty','Clo') }}</dt><dd>{{ money(bill.duty) }}</dd></div>
                  <div><dt>{{ tx('Total cost to buyer','Celkový náklad kupujícího') }}</dt><dd>{{ money(bill.amount+bill.freight+bill.duty) }}</dd></div>
                  <div><dt>{{ tx('Deferred','Odložená platba') }}</dt><dd>{{ money(bill.deferred) }}</dd></div>
                  <div><dt>{{ tx('Overdue','Po splatnosti') }}</dt><dd>{{ money(bill.arrears) }}</dd></div>
                  <div v-if="mode==='bought'&&invoice?.forward"><dt>{{ tx('Contract through','Smlouva do') }} {{ dated(invoice.until) }}</dt><dd>{{ money(invoice.forward) }}</dd></div>
                  <div v-if="mode==='bought'&&invoice&&invoice.origin!==partner"><dt>{{ tx('Includes goods from','Zahrnuje zboží ze země') }}</dt><dd>{{ place(invoice.origin) }}</dd></div>
                </dl>
              </template>
            </section>
          </template>
          <template v-if="tab==='goods'">
            <dl>
              <div v-if="physical"><dt>{{ tx('Days of supply / target','Dny zásob / cíl') }}</dt><dd>{{ decimal(product.days) }} / {{ product.target }}</dd></div>
              <div v-if="physical"><dt>{{ tx('In transit, base prices','Na cestě ve výchozích cenách') }}</dt><dd>{{ money(product.transit) }}</dd></div>
              <div><dt>{{ tx('Shortfall','Nedostatek') }}</dt><dd>{{ ratio(product.unmet/Math.max(.000001,product.demand)) }}</dd></div>
              <div><dt>{{ tx('Domestic / world price index','Domácí / světový cenový index') }}</dt><dd>{{ decimal(product.price) }} / {{ decimal(product.worldPrice) }}</dd></div>
              <div><dt>{{ tx('Freight / duty','Přepravné / clo') }}</dt><dd>{{ money(product.freight) }} / {{ money(product.duty) }}</dd></div>
            </dl>
            <h3>{{ tx('Monthly balance','Měsíční saldo') }} · mil. USD</h3>
            <div class="bars">
              <div v-for="p in periods" :key="p.month" :title="periodLabel(p.month)+' · '+money(p.balance)">
                <i :style="{height:Math.abs(p.balance)*47/amplitude+'%',bottom:p.balance>=0?'50%':'auto',top:p.balance<0?'50%':'auto'}" :class="{deficit:p.balance<0}" />
              </div>
            </div>
            <small v-if="periods.length">{{ periodLabel(periods[0]!.month) }}<template v-if="periods.length>1"> — {{ periodLabel(periods.at(-1)!.month) }}</template></small>
            <details><summary>{{ tx('Monthly values and price index','Měsíční hodnoty a cenový index') }}</summary>
              <dl><div v-for="p in periods" :key="p.month"><dt>{{ periodLabel(p.month) }}</dt><dd>{{ money(p.balance) }} · {{ decimal(p.price) }}</dd></div></dl>
            </details>
            <h3>{{ tx('Low inventories, shortages or supplier dependence','Nízké zásoby, nedostatek nebo závislost na dodavateli') }}</h3>
            <div class="switch">
              <button v-for="p in risk" :key="p.id" :aria-pressed="sector===p.id" @click="sector=p.id">{{ label(p.id) }} · {{ durationLabel(p.days,'day') }} · {{ ratio(p.supplierShare) }}</button>
              <small v-if="!risk.length">{{ tx('No critical products.','Žádné kritické položky.') }}</small>
            </div>
          </template>
          <template v-if="tab==='rank'">
            <div class="switch">
              <input v-model="search" type="search" :placeholder="tx('Find a country','Najít zemi')" :aria-label="tx('Find a country','Najít zemi')">
              <select v-model="sort" :aria-label="tx('Sort by','Seřadit podle')">
                <option value="exports">{{ tx('Exports','Vývoz') }}</option><option value="imports">{{ tx('Imports','Dovoz') }}</option>
                <option value="price">{{ tx('Price index','Cenový index') }}</option><option value="supplierShare">{{ tx('Dependence','Závislost') }}</option>
                <option v-if="physical" value="days">{{ tx('Days of supply','Dny zásob') }}</option>
              </select>
            </div>
            <ol>
              <li v-for="r in ranked" :key="r.id">
                <button :disabled="r.id===country" @click="partner=r.id;tab='flows'">{{ r.rank }}. {{ place(r.id) }}</button>
                <b>{{ r.label }}</b>
              </li>
            </ol>
            <p v-if="!ranked.length" role="status">{{ tx('No matching countries.','Žádná země neodpovídá hledání.') }}</p>
          </template>
          <template v-if="tab==='domestic'">
            <h3>{{ tx('Regional distribution across all goods','Regionální rozdělení veškerého zboží') }}</h3>
            <p>{{ tx('Interregional deliveries at base prices','Dodávky mezi regiony ve stálých cenách') }} · <strong>{{ money(moved) }}</strong></p>
            <div class="switch region-filters">
              <input v-model="regionQuery" type="search" :placeholder="tx('Find a region','Najít region')" :aria-label="tx('Find a region','Najít region')">
              <select v-model="regionOrder" :aria-label="tx('Sort regions by','Řazení regionů')">
                <option value="delivered">{{ tx('Most received','Nejvíc přijato') }}</option>
                <option value="distributed">{{ tx('Most sent','Nejvíc odesláno') }}</option>
                <option value="access">{{ tx('Lowest access','Nejhorší dostupnost') }}</option>
                <option value="price">{{ tx('Highest price index','Nejvyšší cenový index') }}</option>
              </select>
            </div>
            <p v-if="!districts.length" role="status">{{ tx('No matching regions.','Žádný region neodpovídá hledání.') }}</p>
            <details v-for="r in districts" :key="r.region" class="market-region" :data-region="r.region">
              <summary>
                <span class="region-line">
                  <strong>{{ place(r.region) }}</strong>
                  <span v-if="r.distributed>0">{{ tx('Sent','Odesláno') }} {{ money(r.distributed) }}</span>
                  <span v-else-if="r.delivered>0">{{ tx('Received','Přijato') }} {{ money(r.delivered) }}</span>
                  <span v-else>{{ tx('No transfers','Bez převozů') }}</span>
                  <span>{{ tx('Access','Dostupnost') }} {{ ratio(r.access) }}</span>
                  <span>{{ tx('Price index','Cenový index') }} {{ decimal(r.price) }}</span>
                </span>
              </summary>
              <dl>
                <div v-if="r.from"><dt>{{ tx('Supplying region','Dodávající region') }}</dt><dd>{{ place(r.from) }}</dd></div>
                <div><dt>{{ tx('Received from other regions','Z ostatních regionů') }}</dt><dd>{{ money(r.delivered) }}</dd></div>
                <div><dt>{{ tx('Sent to other regions','Do ostatních regionů') }}</dt><dd>{{ money(r.distributed) }}</dd></div>
                <div><dt>{{ tx('Warehouse capacity','Skladová kapacita') }}</dt><dd>{{ money(r.warehouse) }}</dd></div>
                <div><dt>{{ tx('Margin','Marže') }}</dt><dd>{{ ratio(r.margin) }}</dd></div>
                <div><dt>{{ tx('Informal supply / losses','Neformální dodávky / ztráty') }}</dt><dd>{{ money(r.informal) }} / {{ money(r.lost) }}</dd></div>
              </dl>
            </details>
          </template>
          <template v-if="tab==='losses'">
            <h3>{{ tx('Import budget across all markets','Rozpočet dovozu na všech trzích') }}</h3>
            <dl>
              <template v-if="data?.orders">
                <div><dt>{{ tx('Requested budget','Požadovaný rozpočet') }}</dt><dd>{{ money(data.orders.requestedUsd) }}</dd></div>
                <div v-if="data.orders.fundedUsd!==data.orders.approvedUsd"><dt>{{ tx('Funding before currency limits','Krytí před devizovým omezením') }}</dt><dd>{{ money(data.orders.fundedUsd) }}</dd></div>
              </template>
              <div v-if="imports.approved!==undefined"><dt>{{ tx('Approved budget','Schválený rozpočet') }}</dt><dd>{{ money(imports.approved) }}</dd></div>
              <div><dt>{{ tx('Invoice value','Hodnota faktur') }}</dt><dd>{{ money(imports.net) }}</dd></div>
              <div><dt>{{ tx('Freight charges','Dopravné') }}</dt><dd>{{ money(imports.freight) }}</dd></div>
              <div><dt>{{ tx('Import duties','Dovozní clo') }}</dt><dd>{{ money(imports.duty) }}</dd></div>
              <div><dt>{{ tx('Total import cost','Celkový náklad dovozu') }}</dt><dd><strong>{{ money(imports.cost) }}</strong></dd></div>
              <div v-if="imports.balance!==null">
                <dt>{{ imports.balance<0?tx('Over budget','Překročení rozpočtu'):tx('Unused budget','Nevyčerpaný rozpočet') }}</dt>
                <dd>{{ money(Math.abs(imports.balance)) }}</dd>
              </div>
            </dl>
            <h3>{{ tx('Difference from the requested budget','Rozdíl proti požadovanému rozpočtu') }}</h3>
            <dl>
              <template v-if="data?.orders">
                <div><dt>{{ tx('Insufficient funds','Nedostupné financování') }}</dt><dd>{{ money(data.orders.requestedUsd-data.orders.fundedUsd) }}</dd></div>
                <div v-if="data.orders.fundedUsd!==data.orders.approvedUsd"><dt>{{ tx('Currency limits','Devizová omezení') }}</dt><dd>{{ money(data.orders.fundedUsd-data.orders.approvedUsd) }}</dd></div>
              </template>
              <div v-else><dt>{{ tx('Unapproved amount','Neschválená částka') }}</dt><dd>{{ money(book.unfunded) }}</dd></div>
              <div><dt>{{ tx('Currency restrictions and lost partners','Devizová omezení a ztráta partnerů') }}</dt><dd>{{ money(book.blocked) }}</dd></div>
              <div><dt>{{ tx('Transport limits','Dopravní omezení') }}</dt><dd>{{ money(book.transportLoss) }}</dd></div>
              <div><dt>{{ tx('Supply, prices and unused allowance','Nabídka, ceny a nevyužitá rezerva') }}</dt><dd>{{ money(book.supplyGap) }}</dd></div>
            </dl>
            <h3>{{ tx('Payments across all markets','Platby na všech trzích') }}</h3>
            <dl>
              <div><dt>{{ tx('Re-exports','Reexport') }}</dt><dd>{{ money(book.reexports) }}</dd></div>
              <div><dt>{{ tx('Transit fees received','Příjem za tranzit') }}</dt><dd>{{ money(book.transitIncome) }}</dd></div>
              <div><dt>{{ tx('Netting','Zápočet') }}</dt><dd>{{ money(book.netted) }}</dd></div>
              <div><dt>{{ tx('Overdue / credit losses','Po splatnosti / úvěrové ztráty') }}</dt><dd>{{ money(book.arrears) }} / {{ money(book.creditLoss) }}</dd></div>
              <div><dt>{{ tx('Support for producers','Podpora výrobců') }}</dt><dd>{{ money(book.support) }}</dd></div>
            </dl>
          </template>
        </template>
      </main>
    </dialog>
  </Teleport>
</template>
<style scoped>
.commerce-open{display:flex;justify-content:space-between;align-items:center;width:100%;border:1px solid var(--line);background:transparent;color:var(--mint);padding:10px 12px;cursor:pointer;font:inherit}
dialog{background:var(--panel);color:var(--text);border:1px solid var(--line);width:min(940px,94vw);max-width:96vw;padding:0;border-radius:8px;max-height:92dvh;box-shadow:0 12px 48px #0007;font-size:14px;font-variant-numeric:tabular-nums;overscroll-behavior:contain}
dialog[open]{display:flex;flex-direction:column}
dialog::backdrop{background:#06141db8}
.top,nav,.switch,.strip,li,.partners button{display:flex;gap:12px;align-items:center}
.top{justify-content:space-between;padding:18px 22px 10px}
h2,h3,h4,p{margin:6px 0 10px}h2{font-size:22px;line-height:1.15}h3{font-size:16px;margin-top:18px}h4{font-weight:500;color:var(--muted)}
button,input,select{background:var(--raised);color:inherit;font:inherit;border:1px solid var(--line);border-radius:4px;padding:8px;min-height:38px;cursor:pointer;max-width:100%}
button:focus-visible,input:focus-visible,select:focus-visible{outline:2px solid var(--mint)}
button:hover,button[aria-pressed=true]{color:var(--mint);background:var(--hover)}
button:disabled{color:var(--muted);cursor:default}
.close{font-size:22px;line-height:1;width:40px}
nav{flex-wrap:wrap;gap:0;border-bottom:1px solid var(--line);padding:0 14px}
nav button,li button{background:none;border:0;text-align:left}
nav button[aria-pressed=true]{box-shadow:inset 0 -2px var(--mint);border-radius:0}
main{padding:10px 22px 22px;overflow:auto;min-height:160px}
.strip{display:grid;grid-template-columns:repeat(4,1fr);margin:8px 0 16px}
.strip div,small,dt,summary{color:var(--muted)}
.strip strong{display:block;color:var(--text);margin-top:5px;font-weight:600;overflow-wrap:anywhere}
.strip .warning{color:var(--bad)}
.switch{flex-wrap:wrap;gap:6px;margin:12px 0}
.split{display:grid;grid-template-columns:minmax(0,2.1fr) minmax(180px,1fr);gap:18px}
svg{display:block;width:100%;background:#0b1c29}circle{cursor:pointer}circle:hover{stroke:#fff;stroke-width:3}
.partners{overflow:auto;max-height:300px}
.partners button,li{justify-content:space-between;width:100%;box-sizing:border-box;border:0;border-bottom:1px solid var(--line)}
.partners button{background:transparent;text-align:left}ol{list-style:none;padding:0}
.partners b,li b{font-weight:500;white-space:nowrap}li b{margin-right:6px}
dl{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(345px,100%),1fr));column-gap:24px}
dl div{display:flex;justify-content:space-between;gap:12px;border-bottom:1px solid var(--line);padding:9px 0}
dl .dispatch,dl .invoice-value{display:grid;grid-template-columns:auto minmax(0,1fr);gap:5px 12px}
.charges{grid-column:1/-1;display:flex;flex-wrap:wrap;justify-content:space-between;gap:4px 10px;color:var(--muted)}
dd{margin:0;text-align:right;overflow-wrap:anywhere}summary{cursor:pointer;padding:9px 0}
.region-filters input{cursor:text;flex:1 1 11rem;min-width:0}
.market-region{border-top:1px solid var(--line)}
.market-region summary{padding:12px 0}
.market-region summary:focus-visible{outline:2px solid var(--mint);outline-offset:-2px}
.region-line{vertical-align:middle;display:inline-grid;width:calc(100% - 1.5em);gap:6px 12px;grid-template-columns:1fr 1.25fr 1fr 1fr;text-align:right;align-items:center;overflow-wrap:anywhere}
.region-line strong{color:var(--text);text-align:left}
.market-region[open] .region-line strong{color:var(--mint)}
.market-region dl{margin:0 0 12px 1.5em}
.bars{height:112px;background:linear-gradient(transparent 49%,var(--line) 50%,transparent 51%);display:flex;gap:3px}
.bars div{position:relative;flex:1}.bars i{position:absolute;background:var(--ok);min-height:1px;width:100%}.bars .deficit{background:var(--bad)}
@media(max-width:810px){
  .region-line{grid-template-columns:minmax(0,1fr) minmax(0,1.3fr)}
  .region-line span:nth-child(3){text-align:left}
}
@media(max-width:640px){
  .region-filters select{flex:1 1 11rem}
  .strip{grid-template-columns:1fr 1fr}.split{grid-template-columns:1fr}.partners{max-height:162px}
  .top{padding:10px 12px;flex-wrap:wrap;gap:4px}.top select{order:3;width:100%}
  main{padding:8px 12px 14px}nav{padding:0 4px;flex-wrap:nowrap;overflow-x:auto;flex-shrink:0}nav button{white-space:nowrap}
  h2{font-size:18px}.strip{font-size:13px}dialog{font-size:13px}
}
</style>
