# Kontrola změn proti výchozí simulaci

## Pět let od ledna 2000

Výchozí měření vzniklo z enginu `f3b692c` s daty větve `b711d17`, ještě před doplněním ústavních profilů. Mezi oběma revizemi se změnilo pouze profilování koalic, měření a kreslení tras. Běžný krok simulace i data byly shodné. Údaj o růstu Afghánistánu odpovídá původnímu [běhu na GitHubu](https://github.com/divadss/geopolitician/actions/runs/51947196265) s odchylkou 53,14083 procentního bodu. Měření používá nezměněný historický režim, semeno 2000 a 1 827 dnů. Zahrnuje všech 198 samostatně simulovaných správ.

Starší srovnávací soubory pocházely z jiných generací modelu. Po 35 dalších commitech od revize `6b7a835` se mimo toleranci ocitlo 49 z 1 790 jednotlivých srovnání v 38 zemích. Z toho bylo 13 vývozů, 12 dovozů, 10 změn HDP od roku 2000, osm stavů rezerv, pět úrovní zadlužení a jeden kurz. Dalších šest kontrol se týkalo globálních mediánů. U domén překročilo toleranci 27 kontrol mediánu nebo 90. percentilu. Například výstup v Afghánistánu za roky 2000–2004 klesl o 24,59 %, oproti pozorovanému zvýšení o 28,55 %. V Ekvádoru je podstatný i rozdíl měnového uspořádání. Automatické přijetí nové měny podle budoucího historického data by rozpor skrylo.

Pro sledování *dalších změn* vycházejí tři pětileté srovnávací soubory z výchozího běhu. Obsahují všechny dřívější dvojice země a metriky a všechna dřívější roční srovnání. Přibylo jedno srovnání pro jednotlivou zemi, patnáct ročních mediánů spotřeby, příjmů a produktivity a 120 ročních řádků pro 24 dalších ukazatelů. Počet porovnávaných zemí u žádného dříve sledovaného ukazatele neklesl. Převody jednotek, historické řady a vzorce tolerancí zůstaly zachovány. Kontrola nyní hlásí všechny překročené meze v jednom běhu.

| Medián absolutní odchylky za rok 2004 | Původní běh | První změny ústav a rozdělení moci `3b4645e` |
| --- | ---: | ---: |
| Změna HDP od roku 2000 v procentních bodech | 6,43 | 5,91 |
| Dluh v procentních bodech HDP | 11,37 | 11,47 |
| Dovoz v % | 24,90 | 24,12 |
| Vývoz v % | 19,56 | 20,34 |
| Rezervy v % | 43,03 | 42,46 |
| Produktivita v % | 6,00 | 5,86 |
| Populace v % | 0,83 | 0,83 |

Uvedených 49 odchylek popisuje nedostatky historické shody původního světa. Změna srovnávací revize je neopravuje. K posouzení věrohodnosti slouží přímo řady `world-reference.csv`, další pozorování a výstup `countries.csv`. Jediné semeno nedokládá zlepšení modelu.

## Bahrajn, těžba a mezinárodní obchod

Pětiletá kontrola v režimu `historical` s počáteční hodnotou generátoru 2000 porovnává změnu ročního reálného HDP mezi lety 2000 a 2004. Výsledky před úpravou pocházejí ze souboru `countries.csv` z [kontroly revize `c34dacb5`](https://github.com/divadss/geopolitician/actions/runs/53038111161). U Bahrajnu tehdy rozdíl 8,98 procentního bodu překročil mez 8,78 bodu. Celkem nevyhovělo 24 kontrol jednotlivých zemí, 10 světových mediánů a 24 kontrol jednotlivých oblastí. Po úpravě prošly všechny tři skupiny.

| Země | Pozorovaný růst | Před úpravou | Po úpravě | Absolutní odchylka po úpravě |
| --- | ---: | ---: | ---: | ---: |
| Bahrajn | 20,45 % | 29,44 % | 24,38 % | 3,93 p. b. |
| Kuvajt | 33,52 % | 30,11 % | 32,08 % | 1,44 p. b. |
| Botswana | 14,26 % | 23,37 % | 20,71 % | 6,44 p. b. |
| Gabon | 4,89 % | 13,99 % | 16,88 % | 12,00 p. b. |

V roce 2004 se u 159 zemí s údaji o vývozu snížil medián absolutní odchylky z 21,67 % na 17,11 %. U růstu HDP se medián za 194 zemí zvýšil z 5,85 na 5,98 procentního bodu. Větší odchylku má například Gabon.

Při počátečních hodnotách generátoru 42 a 2026 dosáhl růst v Bahrajnu 22,92 % a 24,73 %. Ve všech třech bězích model růst nadhodnotil o 2,46 až 4,28 procentního bodu.

**Těžba.** Přírůstek pracovní síly dříve zvyšoval i výkon těžby při stejném objemu vytěžených surovin. V těžební části ekonomiky se teď uplatní v míře, kterou podporuje růst fyzické produkce. Když objem produkce dožene růst pracovní síly, omezení zaniká. Pokles produkce už se účtuje samostatně. U vývozců s podrobným profilem se použije podíl těžby a vážená změna objemu ropy a plynu. Jinde se výchozí měsíční objem paliv a rud s doloženým ložiskem porovná s aktuální těžbou při stejných cenách. Odhad místní přidané hodnoty činí 55 % hrubých tržeb. Váha v ostatních regionech je 55 % váhy ve specializovaném regionu.

**Příjmy domácností.** Firmy si před výplatou dividend ponechávají část zisku na investice. Podle zapojení do dodavatelských řetězců mohou odložit až o 35 procentních bodů větší podíl zisku. Vlastní hotovost snižuje potřebu financování. Při plně pokrytém investičním rozpočtu se vyplatí celý zbývající zisk. Výpočet mezd se nezměnil.

**Obchod a peníze.** [Výběr obchodních partnerů](../TRADE.md) zachovává objednávky odběratelů i při přebytku nabídky. Sjednaná hodnota zboží a peníze na přepravu a clo vstupují do společné žádosti o financování. Při obnově smluv záleží na počtu obchodovaných měsíců a propojení výrobců. Při výpočtu cla se zohlední obchodní preference i část zákonné sazby nad rámec průmyslového cla. Hodnota zboží přeprodaného ze zahraničních zásob se odečte od základu pro odhad marže domácího výrobce.

Vzájemně započtené faktury zůstávají v hrubém dovozu a vývozu. Snižují ale potřebu deviz na úhradu dovozu i nabídku deviz z vývozu. Vliv cenového šoku na odliv kapitálu závisí také na velikosti nezapočtených příjmů ve vztahu k ekonomice. Výpadek dovozu elektřiny zvyšuje potřebnou domácí rezervu jen jednou.

**Potraviny a účetnictví.** Osev reaguje na poptávku v mezích dostupné půdy. Podrobný zemědělský účet už zahrnuje nedostatek hnojiv, práci i výpadky farem. Kontrola ztrát rozlišuje stárnutí zásob a poškození čerstvých dodávek mimo sklad. Podporu průmyslu účtuje rozpočet v měsíci výplaty. Při téměř vyrovnaném rozpočtu se zohlední zaokrouhlení hrubých součtů příjmů a výdajů.

Pozorování zůstávají v `world-reference.csv`. Kontrolní řady, meze a rozsah srovnání se nezměnily.

## Opakování

Ve výchozí revizi po sestavení CLI spusť následující příkaz. Pro nové měření použij jinou složku. Soubory `summary.csv`, `country-errors.csv` a `coverage.csv` odpovídají postupně `world-baseline-2004.csv`, `world-country-errors-2004.csv` a `world-domains-baseline.csv`. Při ověřování změny nesmí srovnávací hodnoty vzniknout z kandidáta, který se hodnotí.

```sh
python3 scripts/world-validation.py --years 5 --seed 2000 --mode historical --out .local/before
python3 scripts/world-validation.py --years 5 --seed 2000 --mode historical --out .local/after --baseline docs/calibration/world-baseline-2004.csv
```

Stejný výchozí běh `f3b692c` po 9 497 dnech dává [335 ročních kontrol](world-baseline-2025.csv). Prvních 64 se shoduje s pětiletou referencí. U obou délek běhu se kontrolují také země v roce 2004 a první pětiletí podle oblastí. Pro srovnání s verzí před změnou ústavních profilů lze použít uložený výstup příkazu `audit-all`.

```sh
python3 scripts/world-validation.py --years 26 --seed 2000 --mode historical --out .local/long --baseline docs/calibration/world-baseline-2025.csv
python3 scripts/world-validation.py --report .local/long/audit.json --out .local/replay --baseline docs/calibration/world-baseline-2025.csv
```

Starší nezávislé srovnání s 258 řádky `world-results-2025.csv` zůstává samostatné. Obě řady měří změnu chyby vůči jiné verzi simulace. Přesnost vůči skutečnosti ukazuje přímo `countries.csv`, kde je k dispozici i znaménko odchylky.

Staré výsledky lze přesně porovnat exportem tří předchozích souborů z revize `b711d17` a použitím stejných mezí. Záznam změn po jednotlivých zemích uchovává také [první úplný výpis kontrol](https://github.com/divadss/geopolitician/actions/runs/51950224257).

## Tranzit zemního plynu

Při vysoké koncentraci odbytu je odchylka vývozu citlivá na pořadí dodavatelů a na dvouleté smlouvy. Z původních 3,03 miliardy USD vývozu Turkmenistánu v roce 2003 připadlo v simulaci 1,28 miliardy na Ukrajinu. V následujícím roce tato položka klesla na 395 milionů. Předchozí model ponechal těžaři téměř celou kupní cenu i tehdy, když kromě dálkového tranzitu neměl dostatečné odbytiště.

[MMF, Ukraine, 2003, str. 60](https://www.imf.org/external/pubs/ft/scr/2003/cr03173.pdf#page=60) popisuje odměnu prostředníka při přepravě turkmenského plynu na Ukrajinu ve výši 41 % přepraveného plynu. [Dobové nabídky](https://www.rferl.org/a/1347141.html) i [rozbor smluv](https://www.mdpi.com/1996-1073/14/16/4984) dokládají rozdíl mezi cenami producenta a odběratele a využití naturálních plateb. Jde o kontrolu řádu velikosti. Simulace nezná ceny budoucích kontraktů.

Pořadí odběratelů, nabídka a fyzické limity zůstávají samostatné. Z objemu těžby se odečte domácí využití a dostupná kapacita jiných výstupů včetně zkapalnění. Podíl vázané těžby vynásobený 0,55 a podílem počtu tranzitních zemí na třech, nejvýše jednou, je modelový odhad dodatečné části ceny zboží připadající prostředníkům. Se třemi mezičlánky a dvěma třetinami vázané výroby jde přibližně o 37 %. Přímá dodávka ani prodejce s dostatečnou alternativní kapacitou tuto dodatečnou marži neplatí. Celková úhrada se rozloží na tržbu producenta a příjmy zemí na trase. O tutéž částku se sníží celní hodnota samotného zboží. Při dalším měsíčním zúčtování se znovu vychází z hrubé smluvní ceny.

## Světové počty pokusů o převrat

Pro jeden rok a výsledek pokusu o převrat existuje jediné světové pozorování. Dříve se jeho absolutní chyba hodnotila dvakrát, jako medián a jako 90. percentil. Při shodě původní verze s referencí byla tolerance 0,1 události. To vynucovalo přesnou reprodukci i u jediného náhodného pokusu v libovolném roce.

Kontrola zachovává všechna jednotlivá srovnání, odděluje úspěšné a potlačené pokusy a každou zvýšenou chybu zapisuje do souboru `domain-drift.csv`. U těchto dvou výsledků jedné události hodnotí medián a 90. percentil souboru absolutních chyb za celý interval. Sečtením absolutních hodnot před agregací se zabrání vyrušení kladného a záporného rozdílu. Součet chyb ani nejhorší jednotlivá chyba nesmějí překročit původní hodnoty. U jednotlivého roku připouští změnu nulové odchylky o jednu událost, pouze když se jinde aspoň stejně zlepší shoda a projdou i kontroly rozdělení. Ztráta pokrytí i větší jednotlivý skok kontrolu zastaví. Ostatní časové řady a původní srovnávací hodnoty zůstávají stejné.

Příkladem je uzavření soutěže o vedení v KLDR, kde původní model počítal vedle státní posloupnosti i obecný souboj o nástupnictví. V kontrolním běhu po oddělení funkcí klesl světový počet úspěšných vojenských převratů v roce 2003 ze tří na dva při pozorovaných třech. V roce 2004 se počet zmařených převratů naopak přiblížil ze žádného na jeden při pozorovaných dvou. Součet absolutních odchylek obou výsledků za pět let je v obou verzích devět, nejhorší roční chyba je šest. Skutečná kalibrace četnosti vyžaduje více semen a delší období.

## Srovnatelné území po změně hranic

`audit-all` sleduje pro každou oblast původního světa také součet podle stálých identifikátorů regionů. Dojde-li k přechodu regionu pod jinou správu, dostane původní území záznam `referenceArea`. Hodnoty pro skutečné státy zůstávají v původních polích. V tabulce `reference-areas.csv` jsou vedle sebe obě varianty. Tento přepočet běží výhradně v kontrolním nástroji. Ve hře zůstávají oddělené státy.

* Počet přítomných obyvatel zachovává migraci i válečné vysídlení. Statistická populace zachovává i dřívější úpravu pokrytí v `PopulationScope`. Proti střednímu stavu v referenční řadě se používá průměr sousedních konců roku.
* Produkce, spotřeba, příjmy domácností a počty zaměstnaných se účtují každý měsíc v původním územním a měnovém členění. Zaměstnanost se váží velikostí pracovní síly. Výroba elektřiny se rozdělí v poměru výroby v regionálních sítích a zachová celkovou výrobu každého státu.
* Dluh, měnový kurz, inflace, zahraniční obchod a rezervy zůstávají na úrovni daného správce. Při změnách hranic se u nich mohou měnit i definice. Zaniklé země bez území zůstávají v seznamu upozornění. Při vrácení území se po dvanácti nezměněných měsících zvláštní součet přestane vykazovat.

V diagnostickém běhu ze základu `ff7d44e` s novým počítáním území se v roce 2003 oddělila Gaza. Srovnání správy bez Gazy s oběma územími v roce 2004 dávalo absolutní odchylku 35,21 % u populace, 43,49 procentního bodu u růstu a 37,13 % u výroby elektřiny. Na stejném území vyšly hodnoty 0,58 %, 6,17 procentního bodu a 6,73 %. Jde o demonstraci chyby měření v konkrétním běhu, nikoliv o předepsaný výsledek odtržení.

Dlouhý kontrolní běh `bcbffad` se semenem 2000 vyvolal dvě upozornění v roce 2017, obě v Sieře Leone. Na území spravovaném původním státem klesla populace z 2 280 966 na 713 546 a index reálné produkce z 0,339 na 0,155. Na stálém území roku 2000 počet obyvatel vzrostl z 6 663 643 na 6 779 572 a index produkce se změnil z 1,136 na 1,130. Oba výkyvy zachycuje `warnings.csv`. Rozdíl mezi územími lze ověřit v `reference-areas.csv`. Pro demografickou kontrolu je důležité srovnat shodné území, protože lidé v odtržených regionech dál žijí v simulaci.

## Historický běh do konce roku 2025

V režimu `historical` prošla verze `e819a72` od ledna 2000 do konce roku 2025 se semenem 2000 celkem 9 497 dny bez porušení účetních a stavových kontrol enginu. Na začátku měla 198 správ, na konci 209. Historický režim je určen pro srovnání s daty. [Pět běhů s běžnými politickými událostmi](world-regimes.md#pět-plných-běhů-od-roku-2000) se vyhodnocuje zvlášť.

Následující hodnoty jsou mediány absolutních odchylek zemí s dostupným údajem v roce 2025. Obě verze mají pro každý řádek stejnou množinu zemí. Přepočet na počáteční hranice je součástí závěrečné verze. Výsledky tak zahrnují i změnu způsobu porovnání u rozdělených zemí.

| Ukazatel v roce 2025 | Zemí | Výchozí běh | Závěrečný běh |
| --- | ---: | ---: | ---: |
| Změna reálného HDP od roku 2000 v procentních bodech | 179 | 51,58 | 47,76 |
| Produktivita v % | 165 | 23,54 | 23,15 |
| Příjem domácností v % | 28 | 16,58 | 15,21 |
| Dovoz v % | 134 | 44,21 | 42,91 |
| Vývoz v % | 134 | 47,85 | 46,47 |
| Kurz v % | 160 | 18,94 | 17,48 |
| Rezervy v % | 128 | 56,33 | 57,59 |
| Výroba elektřiny v % | 89 | 22,53 | 20,29 |
| Inflace v procentních bodech | 166 | 1,50 | 1,51 |
| Nezaměstnanost v procentních bodech | 173 | 2,73 | 2,76 |
| Populace v % | 193 | 7,04 | 7,91 |

Při použití stejných mezí jako v `world-validation.py` na všech 335 dvojic roku a ukazatele z výchozího běhu překročila toleranci jediná hodnota. U změny reálného HDP od roku 2000 stoupl v roce 2019 medián absolutní odchylky z 31,73 na 36,42 procentního bodu při mezi 35,15. Ze 192 zemí se 103 zlepšilo. Obě prostřední hodnoty nového pořadí patří Albánii a Palestině. Ani jedna z těchto zemí v daném roce nepotřebovala přepočet hranic. V letech 2018 i 2020 se ukazatel do mezí vešel.

Při samostatném porovnání s 258 řádky starší tabulky `world-results-2025.csv` zůstalo mimo meze 32 hodnot proti 33 už ve výchozím běhu. Tři překročení přibyla a čtyři zmizela. Kontrolní meze i starší řada zůstaly při tomto porovnání beze změny.

Čtyři upozornění na velkou meziroční změnu v závěrečném běhu souvisejí se změnami spravovaného území. U Sierry Leone v roce 2016 klesl aktuální počet obyvatel z 2,25 milionu na 0,71 milionu. Ve výchozích hranicích vzrostl z 6,58 na 6,69 milionu a index reálné produkce z 1,092 na 1,197. V Tádžikistánu v roce 2025 klesl aktuální počet obyvatel z 9,82 milionu na 3,48 milionu. Ve výchozích hranicích se zvýšil z 9,82 na 9,98 milionu, ale index produkce i po přepočtu klesl z 1,875 na 1,691.

## Přenos omezení zahraničního financování

Při společném zpřísnění úvěrů rozhoduje o přímém dopadu objem čerpaného mezibankovního financování, splatný soukromý zahraniční dluh státu a přístup na finanční trhy. Objemy se srovnávají ve stejné měně s dvanáctiměsíčním HDP. Přímý kanál dosahuje plné váhy při refinancování ve výši jednoho měsíce produkce. Zahraniční podíl na soukromých splátkách je poměrný, protože kniha dluhopisů nerozlišuje vlastníka každé splátky. Splátky oficiálních půjček a závazky vůči fondu se do soukromé poptávky nezapočítávají.

Při nulové expozici společný výkyv neodčerpá nahromaděnou zranitelnost. Domácí úvěrová krize a přenos přes obchodní partnery mají vlastní výpočet. Testy `WorldIntegrationTests.WholesaleFunding.cs` kontrolují i zánik expozice, hranici dvanáctého měsíce a návrat k domácímu výpočtu po odeznění šoku.
