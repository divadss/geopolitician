# Ostrovní zásobování a dlouhé sucho ve Světě 2000

## Co se měří

Region používá dosavadní jedinou jednotku potravin. `IslandReserveMonths` vyjadřuje cílovou zásobu **po spotřebě** v násobcích aktuální měsíční poptávky. Skutečné krytí je `ClosingStock / Demand`. Nula v cíli znamená běžnou zásobovací politiku. `DroughtStress` je index nahromaděného vláhového deficitu v intervalu 0–1. `DryMonths` nadále sleduje souvislou řadu suchých měsíců, nejvýše 12. Jediný deštivý měsíc řadu ukončí, vláhový deficit může přetrvávat.

Obě nové hodnoty ve starších uložených hrách začínají na nule. Potraviny v již uložených skladech se nepřepočítávají.

## Zásobování

- Podle pozemních spojení se určí souvislá pevnina. Ostrovní profil dostane pevnina s potravinovým přístavem a plochou pod 3 miliony km². Výpočet tak zahrnuje i oddělené části větších států. Společný ostrov sdílí kalendář i přes hranici. Sezóna neomezuje přepravu po souši.
- [PAGASA](https://www.pagasa.dost.gov.ph/climate/tropical-cyclone-information) uvádí na Filipínách hlavní sezónu od července do října. [Fiji Meteorological Service](https://www.met.gov.fj/climate-services/2025-26-tc-outlook/) uvádí pro jihozápadní Pacifik listopad až duben a obvyklý vrchol v lednu až únoru. Z toho vychází odhad vrcholu v září na severu a v únoru na jihu mezi 5° a 30° zeměpisné šířky. Jinde používáme slabší zimní omezení v lednu či červenci. Jde o přibližný sezónní průměr. Místní proudění a jednotlivé bouře model nerozlišuje.
- Expozici odhadujeme jako `1 / (1 + √(plocha km² / 500 000))`, mimo uvedené pásmo s poloviční vahou. V měsíci vrcholu je riziko rovné expozici, o jeden měsíc vedle má dvě třetiny a o dva jednu třetinu. Námořní spoj může dočasně přijít až o 25 % kapacity podle horšího konce trasy. Oba konce se nesčítají.
- Cíl je menší ze dvou měsíců a počtu celých měsíců zbývajících do sklizně, navýšený o `expozice × (0,25 + 0,5 × vláhový deficit) + 1,25 × sezónní riziko za dva měsíce`. Tento předstih používá pouze stálý kalendář. Nákup do zásoby je omezen přebytkem prodávajícího i volnou kapacitou spojů, lodí a přístavů po uspokojení bezprostřední spotřeby. Nejprve se vyřídí pozemní dodávky. Zásoba se nevytváří pouhou změnou cíle.

## Dlouhé sucho

- [Fyzický atlas](../../data/catalogs/physical-atlas-2000.json) už obsahuje podíl aridního podnebí podle [Beck a kol., Köppen–Geiger, 1961–1990](https://www.gloh2o.org/koppen/). Při absenci atlasu se použije dosavadní zeměpisný odhad.
- [Výroční zpráva WFP za rok 2000, strana 18](https://digitallibrary.un.org/record/444109/files/E_2001_47-EN.pdf) dokládá sucho v Africkém rohu a potravinovou pomoc Etiopii. Regionální přiřazení Afaru a Somali a odečet 0,38 od srážkového indexu v roce 2000 jsou modelové odhady. Úvodní sklizeň už obsahuje dobovou kalibraci a další srážku za tento deficit nedostane. Žádné dodávky pomoci se tím nepřidávají.
- V ostatních případech má buňka 6° × 8° jeden společný roční los. Práh 4,5–8 % závisí na podílu aridního podnebí. Epizoda trvá 30 měsíců s náběhem během čtyř měsíců a útlumem během šesti. Od srážkového indexu se odečte nejvýše 0,26 až 0,46 podle intenzity. Při překryvu se vybere silnější epizoda. Všechny tyto parametry jsou odhady pro simulaci, skutečnou pravděpodobnost pro jednotlivá území neznáme.
- [NOAA/NIDIS](https://www.drought.gov/what-is-drought/drought-timescales-short-vs-long-term-drought) popisuje rozdílné časové škály povrchového a podzemního sucha. V modelu se přenáší 97 % deficitu, přičítá se 11 % nedostatku srážek pod 0,90 a odčítá 10 % přebytku nad 1,05. Nad indexem 0,45 získá prioritu vodní hospodářství. Zmírnění v příštím měsíci závisí na skutečném místním rozpočtu a schopnosti jej využít. Srážky se tím nemění.
- Následky od hodnoty 0,15 postupně zvyšují vodní stres, který snižuje přitažlivost regionu a produktivitu. Přímý dopad dlouhého sucha na další sklizeň dosahuje nejvýše 15 procentních bodů výnosového faktoru. Krátká odchylka počasí při sklizni se účtuje dosavadním mechanismem samostatně.

Testy v [ClimateSupplyTests](../../tests/WorldSim.Tests/ClimateSupplyTests.cs) pokrývají přechod mezi roky, sdílené počasí, uzavřený přístav, bilanci dovozu a vývozu, uložení a měsíční uzávěrku Světa 2000.
