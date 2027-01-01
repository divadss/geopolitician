import { tx } from './states/catalog'

const labels: Record<string,[string,string]> = {
  Chemicals:['Chemicals','Chemikálie'], Medicines:['Medicines','Léčiva'], Polymers:['Plastics and rubber','Plasty a pryž'],
  Paper:['Wood and paper products','Dřevo a papír'], Textiles:['Textiles and clothing','Textil a oděvy'],
  Steel:['Iron and steel','Železo a ocel'], Metals:['Metal products','Kovové výrobky'], Parts:['Components','Součástky'],
  Machinery:['Machinery','Stroje'], Electronics:['Electronics','Elektronika'], Chips:['Semiconductors','Polovodiče'],
  Vehicles:['Road vehicles','Silniční vozidla'], TransportEquipment:['Other transport equipment','Ostatní dopravní technika'],
  Instruments:['Precision instruments','Přesné přístroje'], Consumer:['Consumer goods','Spotřební zboží'],
  IT:['IT services','IT služby'], Finance:['Financial services','Finanční služby'], Freight:['Freight services','Přepravní služby'],
  Insurance:['Insurance','Pojištění'], Licences:['Royalties','Licence'], land:['Road','Silnice'], rail:['Rail','Železnice'],
  river:['River and road','Řeka a silnice'], mixed:['Sea and land','Po moři a souši'], sea:['Sea','Moře'],
  Suez:['Suez Canal','Suezský průplav'], Hormuz:['Strait of Hormuz','Hormuzský průliv'],
  balanced:['Balanced trade','Vyvážený obchod'], open:['Open markets','Otevřený trh'],
  protect:['Protect local firms','Ochrana domácích firem'], secure:['Diversify and replace imports','Rozložit riziko a nahrazovat dovoz'],
  normal:['No additional measure','Bez dalšího opatření'], quota:['Import quota','Dovozní kvóta'],
  export:['Export quota','Vývozní kvóta'], emergency:['Suspend exports during shortages','Pozastavit vývoz při nedostatku'],
  control:['Technology export ban','Zákaz vývozu technologií'], industry:['Invest in local production','Podpora výroby'],
  subsidy:['Subsidise exports','Dotace na vývoz']
}
export function commerceName(key: string) {
  const names = labels[key]
  return names ? tx(...names) : key
}

export type TradeRule = { mode:string; product:string; priority:number; days:number; supplierLimit:number
  partner?:string; instrument:string; percent:number }
export type CommerceBrief = { directive?:TradeRule; support:number; approval:number
  products:{id:string;supplier?:string;supplierShare:number;days:number;target:number;unmet:number}[] }

export type Product = { id:string; price:number; worldPrice:number; demand:number; days:number; target:number
  quality:number; received:number; transit:number; used:number; unmet:number; stock:number; imports:number
  exports:number; freight:number; duty:number; supplier?:string; supplierShare:number; concentration:number }
type Shipment = { mode:string; via?:string|null; days:number; amount:number; freight:number }
export type Invoice = { seller:string; origin:string; amount:number; mode:string; via?:string; days:number; currency:string
  fx:number; currencyRisk:number; freight:number; duty:number; forward:number; until:string; deferred:number
  insured:number; arrears:number; defaulted:number; netted:number; goods:number[]; additional?:Shipment|null }
export type TradeRow = {id:string; imports:number; exports:number; bought:number; sold:number; supplier?:string
  price:number; days:number; supplierShare:number; concentration:number; latitude?:number; longitude?:number
  sale?:Pick<Invoice,'amount'|'days'|'currency'|'fx'|'insured'|'netted'|'mode'|'via'|'additional'|'freight'|'duty'|'deferred'|'arrears'> & {cargo?:number|null}}
export type CommerceView = { month:string; branchId:string; rows:TradeRow[]
  orders?:{requestedUsd:number;fundedUsd:number;approvedUsd:number;matchedUsd:number}|null
  book: {
  products:Product[];invoices:Invoice[];duties:number;reexports:number;arrears:number;creditLoss:number;netted:number
  congestion:number;support:number;transitIncome:number;unfunded:number;blocked:number;transportLoss:number;supplyGap:number
  history:{month:string;imports:number[];exports:number[];prices:number[]}[]
  regions:{region:string;from?:string;delivered:number;distributed:number;warehouse:number;access:number
    margin:number;price:number;lost:number;informal:number}[]
}}
