# Svět 2000 – regionální rizika, práce, voda a turistika

První měsíc začíná 1. ledna 2000. Všechny mechanismy probíhají automaticky. Vstupy slouží jako výchozí podmínky, historické výsledky voleb ani hospodářské krize se nevynucují. Uložené hry bez nových účtů začnou jejich stav vytvářet při měsíční uzávěrce. Změny výchozích tras a produkce vyžadují odpovídající scénář.

## Podklady a hranice srovnání

Soubor [exposure-2000.json](../../data/catalogs/exposure-2000.json) lze obnovit pomocí příkazu
`python3 scripts/prepare-exposure-2000.py`. Skript přebírá jen rok 2000. Vynechaná hodnota znamená neznámý údaj. Jako volitelný argument lze zadat adresář se staženými odpověďmi API ve formátu `KÓD.json`. Referenční data byla načtena 14. prosince 2026.

| Podklad Světové banky | Pokrytí při startu z 198 správ | Jednotka v katalogu |
| --- | ---: | --- |
| [Příjezdy](https://data.worldbank.org/indicator/ST.INT.ARVL) | 161 | návštěvy za rok |
| [Odjezdy](https://data.worldbank.org/indicator/ST.INT.DPRT) | 79 | cesty za rok |
| [Výdaje zahraničních návštěvníků bez mezinárodní dopravy](https://data.worldbank.org/indicator/ST.INT.TVLR.CD) | 159 | běžné USD za rok |
| [Zemědělství, lesnictví a rybolov](https://data.worldbank.org/indicator/NV.AGR.TOTL.ZS) | 175 | podíl HDP |
| [Zpracovatelský průmysl](https://data.worldbank.org/indicator/NV.IND.MANF.ZS) | 160 | podíl HDP |
| [ICT zboží](https://data.worldbank.org/indicator/TX.VAL.ICTG.ZS.UN) | 140 | podíl na vývozu zboží |
| [ICT služby](https://data.worldbank.org/indicator/BX.GSR.CCIS.CD) | 122 | vývoz dělený [HDP v USD](https://data.worldbank.org/indicator/NY.GDP.MKTP.CD) |
| [Licence](https://data.worldbank.org/indicator/BX.GSR.ROYL.CD) | 80 | příjmy dělené HDP v USD |
| [Vodní stres](https://data.worldbank.org/indicator/ER.H2O.FWST.ZS) | 155 | poměr odběrů k dostupným zdrojům, může přesáhnout 1 |

Vstupní katalog obsahuje také dvě správy pro pozdější změny světa. Převody kódů PSX, KOS a SDS jsou ve skriptu. Údaje z různých zemí mohou počítat jednodenní návštěvy odlišně. Model využívá součet jednodenních cest a cest s přenocováním. Odhad návštěvnosti je omezen rozpočty, službami, lůžky i přepravou.

## Jak spolu mechanismy souvisejí

| Body návrhu | Co se každý měsíc mění |
| --- | --- |
| 1–7 | Napětí vychází ze sporů, společenské situace a místní identity. Protesty mohou přerůst v déletrvající nepokoje. Po uklidnění se důvěra zotavuje postupně. Územní spory mají odstupňovaný dopad i bez mezistátní války. |
| 8–15 | Specializace mění skladbu výroby. Vývoj u obchodních partnerů a dostupnost financování mění technologický cyklus. Rizikový kapitál je podíl už uskutečněných investic. Digitální služby a licence se párují mezi zeměmi ve vnějších účtech. Objednávky se rozdělují podle obchodních vazeb a odmocniny velikosti ekonomiky odběratele. Při překročení limitu 9 % měsíčního výkonu se všechny objednávky odběratele krátí ve stejném poměru. Riziko zvyšuje sazbu nových úvěrů. Stávající účty už odečítají služební personál od civilních pracovníků a účtují veřejné výdaje. |
| 16–22 | Po odečtení doložených tras se zbývající návštěvnost rozděluje podle vzdálenosti, počtu výjezdů, ekonomické síly a dostupnosti. Bez počtu příjezdů se používají příjmy dělené odhadem 650 USD nebo velikost a bohatství země. Účel, použitý dopravní prostředek a zastoupení zdrojových trhů jsou odhady. Část ztracené poptávky přechází na jiné cíle stejného účelu, bez navýšení rozpočtu cestujících. |
| 23–25 | Zemědělská práce se vykazuje průběžně přesunem části přidané hodnoty mezi obory. Sklizeň přichází na sklad v původním termínu. Staré přebytečné zásoby dál podléhají fyzickým ztrátám, skladování nad šest měsíců váže prostředky využitelné k investicím. |
| 26–30 | Vodní stres zohledňuje dlouhodobý tlak na zásoby, počasí, úpravu vody, závlahy a odsolování. Zdrojem financování je část místního rozpočtu. Odsolování se staví po etapách v pobřežních regionech, zvýší odběr elektřiny a jeho účinek závisí na pokrytí energie. Dostupnost vody mění úrodu a tím potřebu dovozu. |
| 31–37 | Relativní porodnost podle příjmů a podmínek bydlení se promítá do regionálního rozdělení s normalizací na celostátní úroveň. Přistěhovalci jsou již v počtu obyvatel. Začleňování ovlivňuje práci, poptávku po bydlení, školách a zdravotnictví. Dojíždění a odměny mají společné omezení skutečnou nabídkou práce, mzdovým fondem a průchodností hranic. |
| 38–45 | Přímá volba předsedy vlády 6. února 2001 probíhá odděleně od volby Knesetu. Výsledek závisí na preferencích a důvěře, mandáty zůstávají. Pro [volby 2003](https://en.idi.org.il/israeli-elections-and-parties/elections/2003/) platí hranice 1,5 %, v dalších obdobích 2 % a 3,25 %. Změny hranice se aproximují celým rokem účinnosti. Koalice reagují na nesplněné sliby rozhodujících partnerů, spory a krize. |
| 46–53 | U vybraných dvojic, aktivních sporů a hlavních obchodních partnerů se evidují uznání, kontakty, obchod, zprostředkování, dohody a jejich porušení. Civilní hospodářská pomoc je zaúčtována oběma stranám. Zahraniční závislost a omezená autonomie ovlivňují financování a obchod. |

### Odhady a omezení

- Jediná abstraktní jednotka jídla zůstává zachována. Pracovní odhad domácího pokrytí spotřeby v roce 2000 je 43 % pro Izrael, 24 % pro Jordánsko, 50 % pro Kypr, 42 % pro Tchaj-wan, 72 % pro Egypt, 15 % pro Kuvajt, 18 % pro SAE, 12 % pro Bahrajn i Katar, 33 % pro Omán a 46 % pro Saúdskou Arábii. Jde o výchozí předpoklady s ohledem na podnebí a závislost na dovozu. Odhadovaní dodavatelé jsou označeni v [potravinovém katalogu](../../data/catalogs/food-supply-2000.json).
- Vliv sporů na regiony, doba zotavení důvěry, limit nákupu digitálních služeb a licencí, náklady skladování, podíl rizikového kapitálu i převody vodního stresu na investice a výkon jsou modelové odhady. Stav podzemní vody vyjadřuje relativní rezervu, nelze ho převést na konkrétní objem v m³.
- Průchodnost hranice je modelována na stupnici 0–1. Mezi malajsijským Johorem a Singapurem se počítá s oběma silničními spojeními, Johor–Singapore Causeway a Second Link. Zvýšené váhy dojíždění PSX–ISR, MYS–SGP, MEX–USA a okolí Švýcarska jsou odhady. Přednost návratů je pouze aproximací vazeb na diasporu. Nezjišťuje původ konkrétních osob.
- Výchozí intenzita sporu, rozsah autonomie a kontakt jsou modelové parametry scénáře. Stav uznání je směrový a oddělený od možnosti obchodovat. Hodnoty nemají vyjadřovat právní stanovisko. Vztahy mimo tento podrobnější výběr nadále používají obecný diplomatický model.
- U americké hospodářské pomoci používáme jako orientační strop 960 milionů USD v roce 2000 a roční pokles o 120 milionů. [CRS, oddíl Economic Support Fund](https://www.everycrsreport.com/reports/RL33222.html) popisuje ukončení grantů v rozpočtovém roce 2008. Převod na kalendářní měsíce, politické podmínky a podíly jsou odhady.
- U cla se čtyři sazby váží podle složení koše v měsíci objednávky. Bez doloženého koše nadále platí obecné váhy. Skutečné váhy zůstávají u faktury, aby audit mohl zkontrolovat sazbu a výši výběru odděleně.

## Kontrola za roky 2000–2004

Příkaz `dotnet run --no-build -c Release --project src/WorldSim.Cli -- audit-all data/scenarios/00-world.json 1827 2000` simuluje 60 měsíčních uzávěrek se semenem 2000. [Výsledky všech 198 zemí](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/izrael-2004.csv) porovnávají výchozí revizi `9f80042` a upravenou simulaci se [stejnými historickými referencemi](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/po-rozsireni-2004.csv). Sloupce s příponou `before` jsou původní běh, `after` upravený běh, `ref` historický údaj. Prázdné pole znamená chybějící referenci.

Růst reálného HDP srovnává průměrné měsíční výkony v letech 2000 a 2004. Růst populace porovnává odhady středního stavu z počtu obyvatel na začátku a konci obou let. Nezaměstnanost je průměr roku 2004. Tyto tři ukazatele jsou v procentech. Počty návštěv představují příjezdy za celý uvedený rok. Počet příchozích pracovníků a pracovníků v zemědělství je měsíční průměr roku 2004. Vodní stres a narušení běžného života jsou průměry modelových indexů na stupnici 0–1. Zásoby potravin ukazují, na kolik měsíců vystačí ke konci roku 2004.

| Izrael | Původní běh | Nový běh | Historický údaj |
| --- | ---: | ---: | ---: |
| Růst reálného HDP 2000–2004 | 19,82 % | 8,02 % | 6,28 % |
| Růst populace 2000–2004 | 8,14 % | 8,14 % | 8,27 % |
| Nezaměstnanost v roce 2004 | 10,51 % | 12,90 % | 13,03 % |

| Rok | Příjezdy do Izraele v modelu | Příjezdy podle WDI | Průměrný počet lidí dojíždějících ze zahraničí v modelu |
| --- | ---: | ---: | ---: |
| 2000 | 2 005 553 | 2 672 000 | 53 404 |
| 2001 | 1 589 648 | 1 219 000 | 6 442 |
| 2002 | 1 459 849 | 862 100 | 7 536 |
| 2003 | 1 656 253 | chybí | 28 014 |
| 2004 | 2 063 412 | 1 505 800 | 62 363 |

Příjezdy do Izraele mezi roky 2000 a 2002 v modelu klesly o 27 %, v historické řadě o 68 %. K rozdílu může přispívat započtení jednodenních cest. Pracovníci dojíždějící za hranice se vykazují odděleně. V Singapuru po zapojení obou silničních spojení vychází v roce 2004 průměrně 43 309 příchozích pracovníků měsíčně. Je to výsledek simulace bez ověření proti historickému počtu dojíždějících.

| Průměrná absolutní chyba v procentních bodech | Počet zemí s referencí | Původní běh | Nový běh |
| --- | ---: | ---: | ---: |
| Růst reálného HDP | 195 | 10,564 | 11,414 |
| Růst populace | 197 | 0,352 | 0,362 |
| Nezaměstnanost | 182 | 1,801 | 1,927 |

Účetní kontrola našla původně 251 nesrovnalostí u cel. Po opravě prošlo všech 60 uzávěrek bez zjištěných chyb. Přesnost historické reprodukce se v tomto běhu u Izraele zlepšila, ve světovém průměru se zhoršila. Největší zhoršení u růstu HDP nastalo na Seychelách, v Sieře Leone a v Demokratické republice Kongo. Další kalibrace musí rozlišit příspěvek turistiky k výkonu malých ekonomik a dobu zotavení v zemích s dlouhodobými nepokoji. Z jednoho semene nelze usuzovat na typickou velikost odchylek.
