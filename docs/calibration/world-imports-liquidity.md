# Dovoz zemědělských ekonomik, bolivijské rezervy a produktivita Kuvajtu

Srovnáváme dvě nastavení World 2000. Výchozím stavem pro tuto kontrolu je výsledek [předchozí kalibrace](world-fields-trade.md), včetně tehdejší úpravy migračních toků a rozvoje ložisek. V jejím [ročním srovnání](world-fields-trade-comparison.csv) mu odpovídají sloupce po změně. Měsíční simulace nepoužívá historické řady výsledků k dorovnávání rozdílů.

Na toto měření navazuje [odvětvová simulace a automatická kalibrace](world-optimizer.md).

## Výsledky

Oba běhy začínají v roce 2000 se 198 zeměmi. Pro hodnocení používáme až roky 2001–2025. U Bolívie je cílem zachytit také obrat mezi koncem roku 2024 a koncem roku 2025.

| Ukazatel | Dříve | Nyní |
| --- | ---: | ---: |
| Dovoz zemědělských ekonomik, průměr ročních mediánů absolutní chyby | 33,61 % | 33,27 % |
| Totéž v letech 2021–2025 | 46,51 % | 43,95 % |
| Dovoz skupiny, průměr ročních 90. percentilů absolutní chyby | 70,64 % | 69,73 % |
| Dovoz skupiny, průměr ročních mediánů podepsané chyby | −17,11 % | −16,96 % |
| Devizové rezervy skupiny, průměr ročních mediánů absolutní chyby | 54,58 % | 53,60 % |
| Vývoz skupiny, průměr ročních mediánů absolutní chyby | 38,71 % | 38,74 % |
| Dovoz všech zemí, průměr ročních mediánů absolutní chyby | 28,63 % | 28,65 % |
| Bolívie, průměrná absolutní chyba rezerv v roce 2025 v mil. USD | 473,27 | 75,61 |
| Bolívie, průměrná absolutní chyba rezerv za celé období v mil. USD | 1 239,97 | 1 272,10 |
| Kuvajt, průměrná absolutní chyba produktivity v bodech indexu | 6,95 | 3,76 |

| Hodnota | Historie | Běh 2000 dříve → nyní | Běh 42 dříve → nyní |
| --- | ---: | ---: | ---: |
| Bolívie, konec 2024 v mil. USD | 87,15 | 61,65 → 89,26 | 188,98 → 187,65 |
| Bolívie, konec 2025 v mil. USD | 579,91 | 26,38 → 435,32 | 186,88 → 573,29 |
| Kuvajt, produktivita 2024 | 60,44 | 75,71 → 63,33 | 75,26 → 63,02 |
| Kuvajt, produktivita 2025 | 62,50 | 76,20 → 63,17 | 76,15 → 55,14 |

- Z 56 výchozích zemědělských ekonomik vstupují do hodnocení dovozu jen země s dostupnou referencí v daném roce. Z 2 454 srovnatelných pozorování se 1 378 zlepšilo a 1 076 zhoršilo. V letech 2021–2025 to bylo 320 zlepšení a 168 zhoršení. Skupina dovoz nadále podhodnocuje. Například v Tanzanii se naopak prohloubilo nadhodnocení. Průměrná absolutní chyba v posledních pěti letech tam vzrostla ze 17,82 % na 27,22 %.
- Obě simulace zachytily obnovu bolivijských rezerv. Přírůstek dosáhl 346 a 386 milionů USD při historickém růstu o 493 milionů. Běh 42 začínal rok s příliš velkou zásobou. Blízkost konečného stavu proto nadhodnocuje přesnost samotné obnovy. V delším období zůstává významné podhodnocení v době rozmachu těžby plynu.
- U Kuvajtu klesla průměrná absolutní chyba produktivity o 45,9 %. V běhu 42 zůstal výrazný propad v posledním roce. V tomto běhu klesl reálný HDP v roce 2025 meziročně o 10,8 %, zatímco podle reference vzrostl o 2,7 %. Zaměstnanost v simulaci dále rostla. Dva běhy nestačí k určení četnosti podobných výkyvů.

Při výběru parametrů jsme ponechali původní tolerance. První varianta překročila světový limit chyby dovozu v roce 2016. Druhá zlepšila dovoz více, současně ale zvýšila chybu bolivijských rezerv v dřívějších letech. Konečná varianta chrání část rezerv a omezuje rozšíření dovozu podle velikosti zemědělského sektoru. Jde o zpětnou kalibraci na stejném období, na kterém měříme chyby.

## Co ovlivňuje průběh simulace

### Dovoz

[Obchodní model](../../src/WorldSim.Simulation/WorldEngine.Commerce.cs) pracuje s posledním úplným rokem. Příjmy z vývozu dělí ročním dovozem. Devizové rezervy na konci roku dělí průměrným měsíčním dovozem. Díky tomu jedna dobrá sklizeň nerozhodne o financování dodávek na další měsíc. Před uzavřením celého roku nebo při nulovém dovozu se dodatečná úprava nepoužije.

Úprava nabíhá postupně po prvních pěti letech a vyžaduje existující dodavatele. Podle otevřenosti trhu, investic a zapojení do zahraničního obchodu se mění síla obou reakcí.

- Při výpočtu prostoru pro další objednávky odečítáme část cílových rezerv nad šest měsíců dovozu. Objednávky rostou při volném krytí nad 1,5 měsíce. Nad 5,5 měsíce už další rezervy účinek nezvyšují. Schopnost využít dodávky závisí na [podílu přidané hodnoty zemědělství na HDP](https://data.worldbank.org/indicator/NV.AGR.TOTL.ZS). Pro neutrální účinek používáme 22 % a při chybějícím podílu ponecháme násobek jedna.
- Při celkovém krytí pod 2,5 měsíce lze omezit odložitelné nákupy. Tento dodatečný zásah se uplatní jen u zemí s výchozím podílem ostatního dovozu na výkonu přes 24 %. Lepší krytí dovozu vývozem zmenšuje rozsah škrtů.

Hranice i síla reakcí v [modelu financování](../../src/WorldSim.Simulation/EconomicFinance.cs) jsou kalibrační předpoklady.

Změna se týká objednávek v části zahraničního obchodu, u které se samostatně nepárují například potraviny či paliva. Nezvyšuje sjednané objemy vládních projektů. Objem obchodu určí až financování, nabídka partnerů, dostupné dodávky a obchodní omezení. Samotné krytí dovozu neznamená převod deviz z centrální banky. Koeficienty jsou společné pro všechny země v této skupině.

### Bolívie

[Zpráva BCB o veřejném zahraničním dluhu za rok 2025](https://www.bcb.gob.bo/webdocs/informes_deudaexterna/DEPEX%20dic25.pdf) uvádí u programu CAF s označením CFA012812 smluvní objem 550 milionů USD v tabulce 23 a čerpání 450 milionů v tabulce 14. [Zpráva BCB o správě rezerv za poslední čtyři měsíce roku 2025](https://www.bcb.gob.bo/webdocs/publicacionesbcb/2026/02/12/INFORME%20CUAT%20RIN%203-2025%20%282%29.pdf) zaznamenává 22. prosince příjem 387 milionů USD od CAF do likvidních rezerv. Tabulka 1 vykazuje za rok přírůstek měnových rezerv o 457,1 milionu USD a zvláštních práv čerpání o 33,1 milionu. Přecenění zlata je mimo sledovaný ukazatel.

V [úvěrovém programu](../../src/WorldSim.Simulation/ReserveFacility.cs) počítáme prosincový příjem jako část ročního čerpání. Jde o předpoklad pro propojení obou zpráv. Celý objem pro jednoduchost vypořádáme při prosincové uzávěrce. Při plném čerpání jde přímo do rezerv 387 milionů USD, zbylých 63 milionů prochází běžným devizovým trhem. Přímý vklad se proto před výpočtem kurzového tlaku z nabídky deviz odečítá. Na konci měsíce se započte jednou do zásoby a s opačným znaménkem do intervence.

- Pro čerpání musí chybět devizy do tříměsíčního krytí dovozu. Dále záleží na vztazích, platební schopnosti a dostupnosti financování. Schválených, ale nečerpaných 100 milionů se do zásoby ani dluhu nezapočte.
- Podobně jako u IBRD slouží národní účty členů jako účetní protistrany. Pro pilot CAF jsme zvolili Argentinu, Brazílii, Kolumbii a Peru. Rozdělení podle financovatelné kapacity je modelový předpoklad. Každý účet může poskytnout nejvýše 1 % měsíčního výkonu po zohlednění finančního napětí a předchozích závazků. Půjčka nezvyšuje granty ani objednávky staveb.
- Pro sazbu používáme vážený průměr smluv CAF z tabulky 21 ve výši 1,9 % ročně. Dva roky odkladu jistiny a osm let následných měsíčních splátek jsou předpoklady simulace. Úroky se platí od dalšího měsíce. Při pozastavení plateb se jistina zachová a splátkový kalendář se posune. Vykázanou pohledávku vyrovnává závazek v účtu rozvojových úvěrů.

### Kuvajt

[Pracovní síla podle Světové banky](https://data.worldbank.org/indicator/SL.TLF.TOTL.IN?locations=KW) vzrostla mezi roky 2000 a 2025 z 0,91 na 2,93 milionu osob. [Těžba ropy podle OWID](https://github.com/owid/energy-data) vzrostla z 1 278 TWh v roce 2000 na 1 776 TWh v roce 2016, v roce 2024 činila 1 521 TWh. Původní úprava omezovala jen vliv vyšší pracovní účasti. Přírůstek pracovníků dál zvyšoval i výkon přisuzovaný stávajícím vrtům.

[Regionální výpočet](../../src/WorldSim.Simulation/RegionalEconomy.cs) nyní porovnává pracovní základ regionu s objemem skutečně vytěžené ropy. Oba ukazatele vyjadřujeme vůči počátku hry. V návazných činnostech připouštíme růst pracovního základu až na 1,56násobek indexu těžby bez dodatečného omezení. Nad tento poměr klesá příspěvek podle váhy těžby. Úprava je shora omezena polovinou této váhy. Pokles samotné těžby pod počáteční úroveň již ovlivňuje produkci přímo. Dodatečný koeficient proto nikdy nesnižuje výkon při nezměněném pracovním základu. Tuto úpravu jsme kalibrovali pouze pro Kuvajt.

## Postup ověření

[Roční srovnání](world-imports-liquidity-comparison.csv) obsahuje dva běhy let 2000–2025 s počátečními hodnotami generátoru událostí 2000 a 42. Srovnáváme pouze páry se stejnou zemí, rokem, jednotkou a historickou referencí. Členství v zemědělské skupině určuje `EconomicPeers.Group`. Kladná chyba označuje nadhodnocení.

- Pro [dovoz zboží a služeb](https://data.worldbank.org/indicator/NE.IMP.GNFS.CD) počítáme medián absolutní procentní chyby v každém roce a běhu. Průměr dává všem rokům 2001–2025 a oběma běhům stejnou váhu. Sloupce s 90. percentilem používají lineární interpolaci včetně krajních hodnot. U počtů zlepšení a zhoršení je tolerancí změna absolutní chyby o 10⁻⁸ procentního bodu.
- [Rezervy bez zlata](https://data.worldbank.org/indicator/FI.RES.XGLD.CD) jsou stav na konci roku v milionech běžných USD. [Produktivita](https://data.worldbank.org/indicator/SL.GDP.PCAP.EM.KD) má podobu indexu reálného HDP na zaměstnanou osobu, kde rok 2000 odpovídá 100 bodům. U jednotlivých zemí jsou v tabulce i původní hodnoty, výsledek a reference.

Pro zopakování použijte [příkazy z předchozího měření](world-fields-trade.md#zopakování-kontroly). Ve výstupu porovnejte pro jednotlivé země `countries.csv` a pro skupiny `peer-errors.csv`. Ověření shodného pokrytí celého panelu zajišťuje `scripts/world-ensemble.py --reports … --before …`.

Oba dlouhé běhy a samostatné pětileté kontroly s hodnotami generátoru 2000 a 2026 proběhly bez porušení účetních kontrol a bez varování o velkých meziročních pohybech. Běh 2000 splnil všech 1 790 kontrol jednotlivých zemí pro rok 2004 a 258 souhrnných kontrol do roku 2025. Prvních pět let se přesně shodovalo se samostatným krátkým během.
