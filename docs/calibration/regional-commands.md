# Regionální velení a souběžné fronty ve World 2000

## Co se počítá

Válčiště spojuje území propojená v pozemní síti mapy. V rámci válčiště se sousední linie se stejnou dvojicí protivníků a správcem území mohou spojit. Široká linie se rozdělí do skupin celých bojových úseků. Orientační rozsah jedné skupiny je 160 km. Hranice mezi skupinami se mohou každý den posunout. Jednotlivé úseky si zachovávají příslušnost k bitvě a její historii. Rozdělení linie nepřidává jednotky ani nový výpočet ztrát.

Za aktivní frontu se počítá skupina s alespoň jednou zaznamenanou hodinou pozemního střetu. Zbytek otevřených front se vykazuje zvlášť. Hustota zahrnuje vojáky obou stran v bojových úsecích dělené celou šířkou dané fronty. Bez aktuálního hlášení zůstává poslední známá délka a nulová aktuální účast. Před prvním hlášením je neznámá délka v součtu nulová.

Ukazatel `peak_fronts` zůstal pro srovnání se [starší sérií](expedition-review.md). Udává maximum souběžných regionálních hlášení, včetně postupu bez odporu. Počet současně bojujících regionů `peak_opposed_regions` měří geografické rozšíření bojů. Počet bojujících front `peak_active` zahrnuje rozdělení širokých linií. Každý úsek má v denním výpisu vlastní dvojici identifikátoru bitvy a čísla úseku. Kontrola při čtení ověřuje jedinečnost, délku, hustotu, hodiny střetů a součty za den.

Námořní údaj `peak_sea` zahrnuje pobřeží se skutečně přítomným konvojem účastníka v den námořního kontaktu. Vzdušný údaj `peak_air` seskupuje sousedící regiony, na které směřovaly nálety v jednom dni. Jde o aproximaci rozsahu operací. Tato čísla se k pozemním frontám nepřičítají. Počet souběžných výsadků jedné země vyžaduje na každém předmostí přítomné vojáky a hlášení z téhož dne.

## Rozhodování a přeprava

- Body 1–8 propojují národní rozpočet, regionální velitelství a jednotlivé rozkazy. Velitelství má hlavní úkol, oblast, příděl lidí a zásob. Stát má stále jednu hlavní prioritu. Obránce může konkrétní region chránit, dobývat zpět nebo snížit hrozbu protiútokem. Spojenci rozhodují s ohledem na vlastní mandát, podporu, připravenost, důstojníky a vyčerpání. Vstup na území sám o sobě nezakládá nárok při mírovém jednání.
- Body 9–16 umožňují rozšiřovat boje přes více dosažitelných přechodů, spojovat a dělit fronty, obnovovat boje po přeskupení a připravovat samostatné operace na oddělených územích. Výsadky jedné země mají oddělené přepravní rozkazy. Podléhají stejnému limitu vojáků, lodí, obratu přístavů a rozpočtu. Blízké boje vstupují do rozhodnutí dalších států o přijetí nabídky na vstup do války.
- Body 17–24 rozdělují nedostatkové zásoby mezi velitelství. Na jejich podíly připadá až 70 % dostupného objemu, zbytek a nevyužitá část se dělí podle zbývající potřeby. Spojenci s povoleným průjezdem mohou zapůjčit nevyužitou denní kapacitu pro přesun. Dárci se odečte přesně tolik, kolik příjemce získá. Přepravní prostředky i terminály zůstávají omezené. Přebytečná odpočatá jednotka může přejít na jinou frontu téže války po dostupné trase. Hlídka na ostrov může vyrazit podle čerstvého vlastního nebo spojeneckého hlášení. Rozptýlení sil snižuje okamžitou bojovou účast až o čtvrtinu.
- Body 25–29 přidávají denní záznamy v `regional.frontDays`, přehled vzdušných operací v `regional.air`, revize v `regional.rejected` a podrobnosti o úzkých místech v `deployment[].Blocks`. Jedna pozemní revize může posoudit několik směrů. Počet zamítnutí proto není počtem dní.
- Bod 30 ověřuje sdílené parametry modelu v historických scénářích. Kalibrace nepředepisuje počty front ani ztráty v hypotetické válce.

### Malé ostrovy

Při prvním měření trval pozemní kontakt v souhrnném regionu UMI v jednom běhu 358 dní. Pro 43 obyvatel byla oblast přitažlivým cílem kvůli poloze a přístavu na ostrově Wake. Při výběru samostatného výsadku na izolovaném území s méně než tisícem obyvatel nyní rozhoduje také přítomnost posádky, základny, výslovného cíle nebo terminálu s měsíční kapacitou alespoň pro minimální výsadek 500 osob. Podmínka platí pro státy s více regiony. Jde o předpoklad plánovače. Samotná plavba, dostupnost lodí a skutečná vykládka mají samostatné limity.

## Historická kalibrace

Redukovaný denní model používá [vstupy devíti tažení](campaign-input.csv) a [historická srovnání](ground-reference.csv). Do ladění vstupuje šest z nich. Falklandy, Gruzie a válka Etiopie s Eritreou slouží ke kontrole přenosu. Automatické hledání používá nejprve šest semen. Přepínač `--confirm` následně porovná vítěze a současné koeficienty na 30 semenech trénovacích konfliktů. Nižší hodnota průměrné logaritmické chyby je lepší.

| Varianta | Přeprava | Šířka | Vytrvalost | Intenzita ztrát | Chyba |
|---|---:|---:|---:|---:|---:|
| Ponechané koeficienty | 1,30 | 1,30 | 0,70 | 1,30 | 0,12411 |
| Kandidát z krátkého ladění | 1,30 | 1,15 | 1,00 | 1,30 | 0,12573 |

[Výsledky všech kontrol](regional-history.csv) uvádějí mediány a 10. a 90. percentil. Tabulka shrnuje průměr absolutních procentních odchylek mediánu od reference. U intervalů se počítá odchylka od nejbližší přípustné hodnoty.

| Semena | Splněné kontroly | Délka | Úmrtí | Délka u tří vynechaných válek | Úmrtí u tří vynechaných válek |
|---|---:|---:|---:|---:|---:|
| 1–30 | 35 z 35 | 16,7 % | 15,0 % | 24,2 % | 17,4 % |
| 31–60 | 35 z 35 | 16,4 % | 15,9 % | 24,2 % | 19,3 % |
| 61–90 | 35 z 35 | 16,2 % | 13,6 % | 21,0 % | 18,0 % |

Ukazatel úmrtí podle dostupné reference zahrnuje buď vojáky, nebo vojáky i civilisty. U Ukrajiny končí pozorování posledním dnem roku 2024. Některé běhy narazí na konec sledování. Redukovaný model ověřuje zejména šířku, nasazení, zásobování, trvání a ztráty. Pro historické počty souběžných front den po dni nemáme jednotnou řadu. Rozsah 160 km i prahy pro sdílení přepravy jsou modelové předpoklady.

## Rusko a Čína proti USA

[Úplný souhrn](regional-commands.csv) vychází ze světa k 1. lednu 2000. Rusko a Čína vstupují do války ve stejný den. Ostatní státy se rozhodují v průběhu simulace. Každý běh končí po 1 827 dnech nebo sedm dní po uzavření míru. Ve všech třech případech bylo uzavřeno monitorované příměří. Délka se počítá do dohody, ztráty zahrnují i závěrečný týden sledování.

| Semeno | Dohoda | Dní do dohody | Dní pozemního střetu | Dní se střetem ve více regionech | Maximum bojujících regionů | Maximum aktivních front | Nejdelší součet linií |
|---|---|---:|---:|---:|---:|---:|---:|
| 17 | 28. 7. 2001 | 574 | 395 | 303 | 4 | 6 | 446 km |
| 42 | 28. 7. 2001 | 574 | 449 | 418 | 4 | 7 | 621 km |
| 73 | 25. 8. 2001 | 602 | 472 | 442 | 5 | 8 | 720 km |

Ve třetím běhu připadlo 1. září 2000 osm bojujících front na pět regionů. Aljaška, Maine a severovýchod Polska měly každý dvě fronty, Guam a Havaj po jedné. Na Aljašce tehdy připadalo na kilometr jen asi šest až sedm bojujících vojáků obou stran, v Polsku přes pět set. Počet front tedy sám nevystihuje intenzitu. Maximální délka, počet bojovníků a počet front mohou připadnout na různé dny.

| Semeno | Max. regionálních hlášení dříve → nyní | Dní s více hlášeními dříve → nyní | Max. předmostí jedné země | Dní souběhu předmostí | Dní sdílení dopravy | Max. bojujících vojáků za den |
|---|---:|---:|---:|---:|---:|---:|
| 17 | 3 → 4 | 129 → 303 | 2 | 179 | 29 | 201 110 |
| 42 | 3 → 4 | 114 → 423 | 2 | 108 | 31 | 243 106 |
| 73 | 2 → 5 | 48 → 442 | 3 | 341 | 20 | 284 001 |

Dny sdílení zahrnují dny s kladnou zapůjčenou kapacitou alespoň u jednoho státu ve výpisu. Starší hlášení zahrnují i postup bez odporu. V nové sérii bylo na Guamu ve všech bězích zaznamenáno oboustranné bojové nasazení, v UMI se žádný výsadek neotevřel. V běhu 42 nevedly operace v Kaliningradské oblasti ani na Severních Marianách k pozemním bojovým ztrátám.

| Semeno | Rusko | Čína | USA | Ostatní | Vojenská úmrtí celkem | Z toho na pozemních frontách | Ranění vojáci | Přímá civilní úmrtí |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| 17 | 54 489 | 12 536 | 6 519 | 5 920 | 79 464 | 49 255 | 232 033 | 13 089 |
| 42 | 91 325 | 13 761 | 11 104 | 10 017 | 126 207 | 90 901 | 326 765 | 10 255 |
| 73 | 72 864 | 22 571 | 11 364 | 8 125 | 114 924 | 79 023 | 315 401 | 11 697 |

Medián vojenských úmrtí všech stran vzrostl ze 71 764 na 114 924. Na polském úseku zemřelo v jednotlivých bězích 40 389, 42 833 a 42 302 vojáků všech stran. V běhu 42 přibylo na norské frontě 33 140 úmrtí. Výsledek výrazně závisí na zapojení evropských spojenců. Ve třetím běhu se bojovalo také v Maine a Oregonu. Proveditelnost tak vzdálených výsadků a jejich dlouhodobé zásobování zůstávají významnou nejistotou modelu. Tři běhy neumožňují odhadnout pravděpodobnost takového vývoje.

## Reprodukce

```sh
dotnet build -c Release
python3 scripts/historical-campaigns.py --out /tmp/history --fit --confirm --replicate
python3 scripts/air-campaign-calibration.py --series coalition --jobs 3 --save /tmp/coalition > /tmp/series.csv
python3 scripts/air-campaign-calibration.py --series coalition --reports /tmp/coalition > /tmp/check.csv
cmp /tmp/series.csv /tmp/check.csv
```

Soubor `regional-history.csv` obsahuje řádky s neprázdným polem `passes` ze souborů `historical-distribution.csv`, `historical-replication.csv` a `historical-verification.csv` s vyznačením rozsahu semen.
