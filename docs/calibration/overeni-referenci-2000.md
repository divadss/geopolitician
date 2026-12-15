# Doplňkové reference k auditu World 2000

Ověřeno 14. prosince 2026. [Původní tabulka](audit-zemi-podklady.csv) vychází z World Development Indicators. [Doplňková tabulka](reference-doplneni-2000.csv) obsahuje samostatné rozhodnutí ke každému z 224 prázdných polí. Doplněno bylo 145 hodnot. Dalších 79 zůstává bez srovnatelné hodnoty. Prázdné pole není nula.

| Ukazatel | Původní pokrytí zemí | Po doplnění z 198 | Chybějící země |
| --- | ---: | ---: | --- |
| Počet obyvatel 2000 i 2004 | 193 | 197 | SAH |
| Růst reálného HDP v každém roce 2001–2004 | 190 | 195 | NIU, SAH, VAT |
| Nezaměstnanost v roce 2004 | 177 | 182 | AND, ATG, COK, DMA, FSM, GRD, KIR, KNA, MCO, MHL, NIU, NRU, PLW, SAH, TUV, VAT |
| Změna průměru spotřebitelských cen v roce 2004 | 170 | 191 | MCO, NIU, NRU, PRK, SAH, SOM, VAT |

Při srovnání růstu se pro daný ukazatel použijí jen země s úplnou řadou. Pro ceny chybí postupně 17, 9, 8, 8 a 7 ročních hodnot za roky 2000 až 2004. Průměrná roční inflace se může výrazně lišit od prosincové meziroční inflace v simulaci.

## Počty obyvatel

**WPP** označuje [UN World Population Prospects 2024, soubor Medium](https://population.un.org/wpp/assets/Excel%20Files/1_Indicator%20(Standard)/CSV_FILES/WPP2024_Demographic_Indicators_Medium.csv.gz). Používáme přímo řádek příslušného kódu ISO3 za daný rok a hodnotu k 1. červenci v tisících osob. Tato novější extrakce se u malých států mírně liší od dříve použitého výběru přes Our World in Data. Stav při založení světa ponecháváme podle původního auditu. Referenční růst se vždy počítá z jediné řady.

| Správa | 2000 | 2004 | Použití |
| --- | ---: | ---: | --- |
| Cookovy ostrovy | 15 854 | 15 078 | Kontrola růstu, porodnost, úmrtnost a migrační saldo |
| Niue | 2 047 | 1 869 | Kontrola růstu, porodnost, úmrtnost a migrační saldo |
| Tchaj-wan | 22 332 870 | 22 745 431 | Kontrola růstu, porodnost, úmrtnost a migrační saldo |
| Vatikán | 691 | 660 | Orientační změna u malé populace s nestandardním bydlištěm |

Historický režim nově načítá 18 kombinací země a roku s porodností, úmrtností a migrací za roky 2000–2005. Míry CBR a CDR dělíme tisícem. Saldo NetMigrations násobíme tisícem a zaokrouhlujeme na celé lidi. V roce 2000 odpovídají tyto údaje čistému odchodu 900 osob na Cookových ostrovech, 81 na Niue a 45 743 na Tchaj-wanu. U Vatikánu by převzetí všech řad vnutilo nulovou migraci obyvatelům zaměstnaným v církevní správě. Pro SAH zahrnuje statistika celé území Západní Sahary, zatímco hra spravuje jen jeho část.

## Reálné HDP

**UNSD** označuje [národní účty OSN ve stálých cenách roku 2020](https://unstats.un.org/unsd/amaapi/api/file/6). Používáme list zemí, řádek Gross Domestic Product (GDP) a pět ročních úrovní v USD. Roční změna je podíl dvou sousedních hodnot snížený o jedničku a převedený na procenta. **WEO** označuje [reálné tempo růstu MMF](https://www.imf.org/external/datamapper/api/v1/NGDP_RPCH). Složením čtyř temp dostaneme následující změny.

| Správa a kód OSN | Růst 2000–2004 | Další ověření |
| --- | ---: | --- |
| Cookovy ostrovy 184 | 21,44 % | UNSD |
| Džibutsko 262 | 13,24 % | WEO uvádí 11,46 % |
| KLDR 408 | 9,13 % | Odhad OSN, značná nejistota |
| Kosovo 412 | 18,61 % | WEO pro UVK uvádí 7,53 % |
| Tchaj-wan | 15,98 % | WEO pro TWN |

Kosovo je metodicky citlivé. V roce 2001 je rozdíl mezi řadami zvlášť velký, proto se v celé tabulce používá přednostně jediná řada UNSD a výsledek WEO je uveden zvlášť. Čísla HDP slouží pouze ke kontrole. Simulace se podle nich nepřepisuje. [Niue Statistics](https://niuestatistics.nu/download/32/national-accounts/1347/gdp-2015_2016-new.pdf) uvádí v dostupné starší publikaci stálé ceny až od roku 2010 a hospodářské roky končící v červnu. Účetní odhad HDP pro start Niue nedokládá jeho historické tempo růstu.

## Výchozí zaměstnanost ve Federativních státech Mikronésie

[Sčítání z 1. dubna 2000](https://www.fsmgov.org/press/pr05300b.htm) zachytilo 107 008 rezidentů. Ve World 2000 zůstává národní odhad 112 044. Pro začátek ledna přebíráme dubnové poměry ze [statistické ročenky FSM, tabulek 2.6 a 4.6](https://www.comfsm.fm/national/administration/VPA/researchdocs/2007%20FSM%20Statistical%20Yearbook.pdf#page=49). Šlo o čtyři státy podle obvyklého bydliště. Výsledky [samostatně zveřejňuje statistický úřad FSM](https://stats.gov.fm/topics/economic-statistics/labor-market-and-participation/).

| Stát | Rezidenti při sčítání | Rozdělení ve hře | Pracovní síla při sčítání | Zaměstnaní | Nezaměstnaní |
| --- | ---: | ---: | ---: | ---: | ---: |
| Chuuk | 53 595 | 56 116 | 18 192 | 11 979 | 6 213 |
| Kosrae | 7 686 | 8 048 | 2 232 | 1 864 | 368 |
| Pohnpei | 34 486 | 36 109 | 11 816 | 10 368 | 1 448 |
| Yap | 11 241 | 11 771 | 5 174 | 4 964 | 210 |
| **FSM** | **107 008** | **112 044** | **37 414** | **29 175** | **8 239** |

Z 63 836 obyvatel ve věku od 15 let patřilo 58,6 % do pracovní síly. Mezi zaměstnané sčítání podle tehdejší definice OSN zahrnulo i 10 624 lidí v samozásobitelském zemědělství a rybolovu. Ve hře se podíl pracovní síly vztahuje ke všem obyvatelům včetně dětí, což dává 34,96 %. V každém státě proto násobíme pracovní sílu poměrem 112 044 / 107 008 a dělíme ji počtem obyvatel po zaokrouhlení. Podíl zaměstnaných na pracovní síle počítáme ze sčítání pro každý stát zvlášť. Celostátní nezaměstnanost vychází na 22,02 %.

[Výchozí dávka](../../data/research/inbox/m3-opening-statistics/fsm-census-2000-resident-population-and-labour/packet.json) nahrazuje odhady podle podobných zemí. Přepočet rozdělení obyvatel zachovává celostátní produkci, poptávku po energii, výrobu a zásoby energie. Lokální produkce je nadále modelový odhad. Sčítání z roku 2000 neposkytuje přímo srovnatelnou nezaměstnanost pro rok 2004, takže počty chybějících údajů v tabulce výše zůstávají stejné.

## Sčítání v Tichomoří v letech 1999 a 2000

[Další dávka](../../data/research/inbox/m3-opening-statistics/pacific-census-population-and-labour-1999-2000/packet.json) obsahuje 43 záznamů pro pět zemí. Pro začátek ledna 2000 odhadujeme regionální podíly podle nejbližšího sčítání. Zachováváme národní počet obyvatel, výši dluhu a celkovou produkci, výrobu a spotřebu energie i její počáteční zásoby. [Kalendář OSN](https://unstats.un.org/unsd/demographic-social/census/censusdates/) uvádí data jednotlivých sčítání.

| Země a zdroj | Datum | Sečteno | Ve hře | Územní pokrytí |
| --- | --- | ---: | ---: | --- |
| [Marshallovy ostrovy, tabulka 1.3](https://marshall.csu.edu.au/Marshalls/html/STATS/RMIYearbook2002.pdf#page=14) | 1. 6. 1999 | 50 840 | 50 706 | Ralik 19 915 a Ratak 30 925 osob |
| [Šalomounovy ostrovy, tabulka P1.1](https://prdrse4all.spc.int/system/files/2009_census_report_on_basic_tables_-_volumn_2_0.pdf#page=29) | 21. 11. 1999 | 409 042 | 440 469 | Devět provincií a Honiara zvlášť |
| [Vanuatu, tabulka 1.1](https://vbos.gov.vu/sites/default/files/2009%20Census%20Basic%20Tables%20Report%20-%20Vol1.pdf#page=11) | 16. 11. 1999 | 186 678 | 186 281 | Šest provincií včetně měst |

Pro Vanuatu používáme [referenční datum národního úřadu](https://vnso.gov.vu/index.php/en/census-and-surveys/census-report). Sběr pokračoval do 30. listopadu. U Palau nebylo možné přiřadit státy sčítání podle původních polygonů. Pozdější [kalibrace Palau](palau-2000.md) používá čtyři hospodářské oblasti se součty za seskupené státy.

| Zdroj a věková skupina | Pracovní síla | Zaměstnaní | Nezaměstnaní | Podíl pracovní síly na všech obyvatelích |
| --- | ---: | ---: | ---: | ---: |
| [Marshallovy ostrovy, 15 let a více](https://pacificweb.org/DOCS/rmi/pdf/1998-99%20Yearbook.pdf#page=44) | 14 677 | 10 141 | 4 536 | 28,87 % |
| [Palau, 16 let a více](https://www.palaugov.pw/executive-branch/ministries/finance/budgetandplanning/labor-market-statistics/) | 9 607 | 9 383 | 224 | 50,22 % |
| [Kiribati, 15 až 64 let](https://pacific-data.sprep.org/system/files/1a75a274-a70b-434c-a233-d58bd3c575db/Kiribati-MESV-Digital-LowRes.pdf#page=42) | 39 427 | 38 813 | 614 | 46,66 % |

- Marshallovy ostrovy zahrnují [2 920 osob v samozásobitelské ekonomice](https://pacific-data.sprep.org/system/files/de89f34d-521d-4278-93aa-6e81b12c1a7c/gillett_lightfood_contribution-fisheries.pdf#page=183). Na oba řetězce ostrovů aplikujeme shodné celostátní podíly.
- [Sčítání Palau](https://www.palaugov.pw/wp-content/uploads/2013/10/2002-2003-Statistical-Yearbook.pdf#page=36) k 15. dubnu 2000 evidovalo 19 129 obyvatel, hra jich má 19 178. Pro pracovní sílu přebíráme podíl 9 607 / 19 129. Okamžitá míra nezaměstnanosti 2,33 % slouží ke srovnání. Pro roční údaj ponecháváme 3,3 % podle řady [WDI SL.UEM.TOTL.NE.ZS](https://data.worldbank.org/indicator/SL.UEM.TOTL.NE.ZS?locations=PW).
- Kiribati má při sčítání 7. listopadu 2000 i ve hře 84 494 obyvatel. V tabulce 5, oddílu B, odpovídá 38 813 zaměstnaných součtu 9 046 placených pracovníků, 324 samostatně výdělečných osob a 29 443 lidí pracujících pro obec či vlastní obživu. Po přičtení 614 nezaměstnaných získáme 39 427 ekonomicky aktivních. Oddíl C téhož přehledu vykazuje o dvě osoby mimo pracovní sílu více. [Další publikace, tabulka 2.1](https://www.unescap.org/sites/default/files/Kiribati%20National%20Labour%20Migration%20Policy.pdf#page=7), uvádí 39 425 ekonomicky aktivních, avšak součet 38 811 zaměstnaných a 648 nezaměstnaných činí 39 459. Ve scénáři používáme součtově konzistentní oddíl B.

Sčítání měří hospodářskou aktivitu různými způsoby. Údaje zůstávají oddělené od kontrolních řad pro rok 2004.

## Regionální podíly ze sčítání a obecních registrů

[Prameny, názvy území a kódy pro 249 regionů](../../data/research/inbox/m3-opening-statistics/national-censuses-and-population-registers-2000/packet.json) obsahují pět sčítání a španělský registr. V každé zemi se rozpis území přesně sečte na zveřejněný úhrn dané tabulky. [Přehled OSN](https://unstats.un.org/unsd/demographic-social/census/censusdates/) dokládá rozhodná data v Brazílii, Mexiku a Švýcarsku.

| Země a zdroj | Datum | Jednotky | Úhrn tabulky | Herní populace rozdělená podle tabulky |
|---|---|---:|---:|---:|
| [Brazílie, IBGE 2.1.1](https://www.ibge.gov.br/biblioteca/visualizacao/periodicos/85/cd_2000_caracteristicas_populacao_domicilios_universo.pdf#page=82) | 1. 8. 2000 | 27 | 169 799 170 | 174 018 282 |
| [Čína, NBS 4-7](https://www.stats.gov.cn/yearbook2001/2002/d0407c.htm) | 1. 11. 2000 | 31 | 1 242 612 226 | 1 262 644 999 |
| [Mexiko, INEGI s. 177](https://www.inegi.org.mx/contenidos/productos/prod_serv/contenidos/espanol/bvinegi/productos/historicos/2104/702825496661/702825496661_23.pdf#page=5) | 14. 2. 2000 | 32 | 97 483 412 | 98 625 549 |
| [Španělsko, BOE 214](https://www.boe.es/boe/dias/2001/09/06/pdfs/A33531-33533.pdf#page=1) | 1. 1. 2000 | 52 | 40 499 791 | 40 567 864 |
| [Švýcarsko, BFS 2a](https://dam-api.bfs.admin.ch/hub/api/dam/assets/342066/master#page=40) | 5. 12. 2000 | 26 | 7 288 010 | 7 184 250 |
| [Turecko, DİE v příloze DPT 1](https://www.sbb.gov.tr/wp-content/uploads/2018/11/Turkiyede_Ic_Gocler_ve_Goc_Edenlerin_Nitelikleri_1965-2000.pdf#page=80) | 22. 10. 2000 | 81 | 67 803 927 | 65 425 961 |

V Číně používáme počty osob z počítačového zpracování pátého sčítání ve 31 pevninských celcích. Všechny položky se shodují s [anglickým vydáním tabulky 4-7](https://www.stats.gov.cn/english/Statisticaldata/yearlydata/YB2002e/htm/D0407e.htm). [Předběžná zpráva NBS](https://www.stats.gov.cn/english/NewsEvents/200204/t20020423_25983.html) dokládá rozhodné datum. Herní součet 1 269 740 600 zahrnuje i samostatné hodnoty Hongkongu (6 665 000), Macaa (430 600) a modelovou jednu osobu na Paracelských ostrovech.

V Mexiku ze součtu 98 625 552 před rozdělením vyčleňujeme tři osoby na útesu Alacranes. Distrito Federal odpovídá MX-DIF, stát México odpovídá MX-MEX.

Španělský Padrón je úřední stav obecních registrů k začátku scénáře. Zahrnuje 50 provincií a města Ceuta a Melilla. Kalibrace jej eviduje s ostatními zveřejněnými údaji mimo sčítání jako `population-estimate`. V Turecku měří [sčítání přítomných osob](https://unstats.un.org/unsd/demographic-social/products/dyb/documents/metadata/Asia/Census/Turkey-2000-2000round-PC-Metadata.pdf#page=1) stav v den sčítání. Jeho použití pro rozdělení místních obyvatel je odhad. Afyon a İçel odpovídají pozdějším názvům Afyonkarahisar a Mersin.

Předpokládáme, že podíly z pozdějších sčítání lze vztáhnout i na 1. leden 2000. Při rozdělení dostane každý region nejprve jednoho obyvatele. Zbytek připadne regionům podle zveřejněných podílů s celočíselným zaokrouhlením. Podíly ovlivňují rozdělení pracovní síly a odhadované výroby a poptávky po energii. Celkové obyvatelstvo zemí, objem výroby, energetická bilance a dluh zůstávají při přepočtu zachovány.

## Evropské regiony na přelomu let 1999 a 2000

[Dávka evropských regionů](../../data/research/inbox/m3-opening-statistics/european-opening-populations-1999-2000/packet.json) propojuje 279 oblastí jedenácti států s dobovými počty obyvatel. Národní odhady hry zůstávají stejné. Poslední sloupec uvádí počet osob, které se po oddělení samostatně modelovaných území rozdělují podle zveřejněných podílů.

| Země a zdroj | Datum | Oblasti | Součet pro výpočet podílů | Rozdělovaná populace ve hře |
|---|---|---:|---:|---:|
| [Belgie, Eurostat BE](https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/demo_r_gind3?lang=en&time=2000&indic_de=JAN) | 1. 1. 2000 | 11 | 10 239 085 | 10 251 250 |
| [Bulharsko, Eurostat BG](https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/demo_r_gind3?lang=en&time=2000&indic_de=JAN) | 1. 1. 2000 | 28 | 8 190 876 | 8 170 172 |
| [Česko, ČSÚ 4.1](https://csu.gov.cz/docs/107508/2a1d6109-fddd-88d6-6148-40a7d0186496/31370641.pdf?version=1.0#page=1) | 31. 12. 1999 | 14 | 10 278 098 | 10 255 063 |
| [Estonsko, Statistics Estonia 7](https://stat.ee/sites/default/files/2020-07/Eesti_piirkondlik_areng_2012.pdf#page=71) | 31. 3. 2000 | 15 | 1 370 052 | 1 396 985 |
| [Finsko, Eurostat FI](https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/demo_r_gind3?lang=en&time=2000&indic_de=JAN) | 1. 1. 2000 | 18 | 5 145 596 | 5 150 433 |
| [Francie, INSEE a OSN](https://www.insee.fr/fr/statistiques/8721456) | 1. 1. 2000 | 98 | 60 661 503 | 60 918 661 |
| [Nizozemsko, Eurostat a CBS](https://www.cbs.nl/-/media/imported/documents/2010/39/2009-statistical-yearbook-netherlands-antilles-pub.pdf?la=en-gb#page=26) | 1. 1. 2000 | 15 | 15 879 128 | 15 925 513 |
| [Rakousko, Eurostat AT](https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/demo_r_gind3?lang=en&time=2000&indic_de=JAN) | 1. 1. 2000 | 9 | 8 002 186 | 8 011 566 |
| [Rumunsko, Eurostat RO](https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/demo_r_gind3?lang=en&time=2000&indic_de=JAN) | 1. 1. 2000 | 42 | 22 455 485 | 22 442 971 |
| [Slovensko, ŠÚ SR T 1.1](https://slovak.statistics.sk/wps/wcm/connect/0af9ef47-685a-4ded-8853-5e5a9aed5c01/STATISTIKA_V_SUVISLOSTIACH_Hlavne_trendy_populacneho_vyvoja_v_SR_v_roku_2017.pdf?MOD=AJPERES#page=69) | 31. 12. 1999 | 8 | 5 398 657 | 5 388 720 |
| [Švédsko, Eurostat SE](https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/demo_r_gind3?lang=en&time=2000&indic_de=JAN) | 1. 1. 2000 | 21 | 8 861 426 | 8 872 109 |

[Demografickou bilanci Eurostatu](https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/demo_r_gind3?lang=en&time=2000&indic_de=JAN) ověřujeme proti [tabulce všech věkových skupin](https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/demo_r_pjanaggr3?lang=en&time=2000&age=TOTAL&sex=T&unit=NR). V Rakousku, Belgii a evropském Nizozemsku odpovídají herním územím celky NUTS 2. V Bulharsku, Rumunsku, Finsku a Švédsku jde o NUTS 3. Rozlišujeme belgický Brusel a deset provincií, město Sofii (BG-22) a okolní oblast (BG-23), také Bukurešť a Ilfov. Pro pozdější drobné změny hranic uvnitř těchto celků nemáme samostatné korekce.

České kraje odpovídají původnímu členění před přesuny obcí v letech 2005 a 2016. ČSÚ uvádí na konci roku 1999 například 521 472 obyvatel Vysočiny a 1 137 289 obyvatel jižní Moravy. Slovenskou tabulku kontrolujeme i proti [celostátnímu údaji ročenky](https://www.nczisk.sk/Documents/rocenky/rocenka_1999.pdf#page=12). Oba úhrny souhlasí s Eurostatem k následujícímu dni. V Estonsku používáme za leden rozložení stálých obyvatel ze sčítání o tři měsíce později.

Na francouzské mapě zahrnuje zjednodušený polygon FR-93 také centra Paříže, Nanterre a Créteil. [INSEE, list 2000, sloupec H](https://www.insee.fr/fr/statistiques/fichier/8721456/estim-pop-dep-sexe-gca-1975-2026.xlsx) uvádí pro departementy 75, 92, 93 a 94 celkem 6 205 203 obyvatel. Převzetí součtu pro tento polygon je odhad. Úhrn INSEE 60 508 150 zahrnuje 96 evropských departementů, Guadeloupe bez Saint-Martin a Saint-Barthélemy, Martinik, Francouzskou Guyanu a Réunion. Přičítáme 153 353 osob na Mayotte podle [World Population Prospects 2024](https://population.un.org/wpp/assets/Excel%20Files/1_Indicator%20(Standard)/CSV_FILES/WPP2024_Demographic_Indicators_Medium.csv.gz), položka `MYT`, `TPopulation1Jan` v tisících. Osm samostatných území si zachovává vlastní údaje.

V Nizozemsku doplňujeme 15 863 950 obyvatel evropských provincií o [odhady CBS pro leden 2000](https://www.cbs.nl/-/media/imported/documents/2010/39/2009-statistical-yearbook-netherlands-antilles-pub.pdf?la=en-gb#page=26). Bonaire má 11 561, Saba 1 367 a Sint Eustatius 2 250 obyvatel. Tehdy patřily všechny tři ostrovy k Nizozemským Antilám. Aruba, Curaçao a Sint Maarten mají ve hře samostatné hodnoty. Ve Finsku odčítáme z údajů Eurostatu za celou zemi (5 171 302) Ålandy (25 706). Samostatná herní hodnota Åland zůstává 25 776.

## Polsko a Bělorusko

[Vstupní záznamy](../../data/research/inbox/m3-opening-statistics/poland-and-belarus-regional-populations-1999-2000/packet.json) obsahují šestnáct polských vojvodství, šest běloruských oblastí a město Minsk. Pro výchozí rozdělení v lednu 2000 předpokládáme stejné podíly obyvatel jako v dostupných úplných regionálních řadách. V Polsku jde o stav o rok později, v Bělorusku o stav přibližně o deset a půl měsíce dříve.

**Polsko.** V [tabulce GUS, s. 135, sloupec 2000](https://stat.gov.pl/files/gfx/portalinformacyjny/pl/defaultaktualnosci/5468/6/17/1/ludnosc_stan_i_struk_lud_oraz_ruch_natur_w_przekroju_teryt_w_2014_stan_31_xii.pdf#page=136) dává původních šestnáct řádků za 31. prosinec 2000 součet 38 257 000. Celostátní úhrn je 38 254 000. Celý rozdíl 3 000 připadá na Slezské vojvodství (PL-SL).

| Kontrola Slezského vojvodství | Obyvatelé | Využití |
|---|---:|---|
| GUS, tabulka 1 v tisících s jedním desetinným místem | 4 768 700 | Rozporný údaj uchováváme pro kontrolu |
| [Statistický úřad v Katovicích, stav k 31. 12. 2000](https://stat.gov.pl/cps/rde/xbcr/katow/ASSETS_demografia2000-2006.pdf#page=10) | 4 765 657 | Přesný vstup |
| [Eurostat, PL22, počátek 1. 1. 2001](https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/demo_r_gind3?lang=en&time=2001&indic_de=JAN) | 4 765 657 | Kontrola proti jiné publikované řadě |
| Údaj pro výpočet podílu po zaokrouhlení na stovku | 4 765 700 | Stejná přesnost jako u dalších patnácti vojvodství |

Všech deset dostupných odpovídajících jednotek NUTS 2 se po zaokrouhlení shoduje s použitými počty. Součet 38 254 000 souhlasí s přesnějším úhrnem 38 253 955 v [demografické ročence GUS](https://stat.gov.pl/files/gfx/portalinformacyjny/en/defaultaktualnosci/3328/3/9/1/demographic_yearbook_of_poland_2015.pdf#page=80) po zaokrouhlení na stovku. Stejná ročenka uvádí na konci roku 1999 celkem 38 263 303 osob. Vlastní celostátní odhad scénáře 38 258 629 zůstává zachovaný.

**Bělorusko.** [Belstat, statistický bulletin 2020, s. 5–6](https://new.cisstat.org/documents/20143/415623/%D0%9E%D0%B1%D1%89%D0%B0%D1%8F%2B%D1%87%D0%B8%D1%81%D0%BB%D0%B5%D0%BD%D0%BD%D0%BE%D1%81%D1%82%D1%8C%2B%D0%BD%D0%B0%D1%81%D0%B5%D0%BB%D0%B5%D0%BD%D0%B8%D1%8F%2C%2B%D1%87%D0%B8%D1%81%D0%BB%D0%B5%D0%BD%D0%BD%D0%BE%D1%81%D1%82%D1%8C%2B%D0%BD%D0%B0%D1%81%D0%B5%D0%BB%D0%B5%D0%BD%D0%B8%D1%8F%2B%D0%BF%D0%BE%2B%D0%B2%D0%BE%D0%B7%D1%80%D0%B0%D1%81%D1%82%D1%83%2B%D0%B8%2B%D0%BF%D0%BE%D0%BB%D1%83%2C%2B%D1%81%D0%BE%D1%81%D1%82%D0%BE%D1%8F%D0%BD%D0%B8%D1%8E%2B%D0%B2%2B%D0%B1%D1%80%D0%B0%D0%BA%D0%B5%2C%2B%D1%83%D1%80%D0%BE%D0%B2%D0%BD%D1%8E%2B%D0%BE%D0%B1%D1%80%D0%B0%D0%B7%D0%BE%D0%B2%D0%B0%D0%BD%D0%B8%D1%8F%2C%2B%D0%BD%D0%B0%D1%86%D0%B8%D0%BE%D0%BD%D0%B0%D0%BB%D1%8C%D0%BD%D0%BE%D1%81%D1%82%D1%8F%D0%BC%2C%2B%D1%8F%D0%B7%D1%8B%D0%BA%D1%83%2C%2B%D0%B8%D1%81%D1%82%D0%BE%D1%87%D0%BD%D0%B8%D0%BA%D0%B0%D0%BC%2B%D1%81%D1%80%D0%B5%D0%B4%D1%81%D1%82%D0%B2%2B%D0%BA%2B%D1%81%D1%83%D1%89%D0%B5%D1%81%D1%82%D0%B2%D0%BE%D0%B2%D0%B0%D0%BD%D0%B8%D1%8E%2B%D0%BF%D0%BE%2B%D0%A0%D0%B5%D1%81%D0%BF%D1%83%D0%B1%D0%BB%D0%B8%D0%BA%D0%B5%2B%D0%91%D0%B5%D0%BB%D0%B0%D1%80%D1%83%D1%81%D1%8C.pdf/75d056cb-7389-c82f-ddd1-170f207ee919?t=1615536965480#page=5) uvádí pro [sčítání z 16. února 1999](https://unstats.un.org/unsd/demographic-social/census/censusdates/) celkem 10 045 237 obyvatel. Sedm řádků dává přesně tento úhrn. Samostatně započítáváme město Minsk (BY-HM, 1 680 567) a Minskou oblast (BY-MI, 1 558 632). Podíly rozdělují původních 9 979 610 obyvatel herního Běloruska.

## Itálie a Kanada

[Záznamy pro 123 regionů](../../data/research/inbox/m3-opening-statistics/italy-municipal-and-canada-regional-populations-2000/packet.json) obsahují také původní územní součty a kódy pro kontrolu převodu italských hranic. Podíly v obou zemích upravují rozdělení obyvatel při založení světa. Celkové počty obyvatel zemí zůstávají stejné.

**Itálie.** [Ročenka ISTAT za rok 2000](https://ebiblio.istat.it/digibib/Demografia/Movimentostatocivile/IST0005035Pop_mov_ana_com_2000.pdf) uvádí 103 provincií. Tabulky 1.2, 1.5 a 1.9 na stranách 16–17, 22–23 a 40–41 umožňují kontrolovat počty obyvatel k 31. prosinci. Součet 57 844 017 souhlasí i s [národním přehledem ISTAT](https://www.istat.it/wp-content/uploads/2011/06/italiaincifre2002.pdf#page=4). Valle d’Aosta se jako provincie i region započítává jednou. Pro leden 2000 používáme jako odhad podíly z konce roku a podle nich rozdělujeme 56 942 108 obyvatel scénáře.

Z původního členění odpovídá 93 provincií herním oblastem přímo. Pro deset dalších přebíráme všech 837 obcí z tabulky 1.11, sloupec obyvatel na konci roku za obě pohlaví (MF). U každé původní provincie souhlasí počet obcí i počet obyvatel. Nové členění sestavujeme podle [archivu ISTAT](https://www.istat.it/notizia/confini-delle-unita-amministrative-a-fini-statistici-al-1-gennaio-2018-2/). [Registr z roku 2001](https://www.istat.it/storage/cartografia/confini_amministrativi/generalizzati/Limiti2001_g.zip) ověřuje původní obecní kódy. [Registr z roku 2011](https://www.istat.it/storage/cartografia/confini_amministrativi/generalizzati/Limiti2011_g.zip) poskytuje příslušnost k 110 provinciím herní mapy. Ze souborů obcí a provincií používáme údaje `PRO_COM_T`, `COMUNE`, `COD_PROV` a `SIGLA`. Přesné shody na okrajích zjednodušených polygonů zůstávají nejisté.

V záznamech `it-municipality-xx-yy` značí `xx` původní provincii a `yy` přiřazení pro mapu. Při změně členění přechází do jiné provincie 235 obcí. [Monte Grimano Terme](https://www.gazzettaufficiale.it/eli/gu/2003/09/20/38/s3/pdf#page=36) odpovídá původnímu názvu Monte Grimano s kódem 041035. [Baranzate](https://lipari.istat.it/digibib/Demografia/Movimentostatocivile/IST0005035Pop_mov_ana_com_2004.pdf#page=115) se oddělilo od Bollate roku 2004. Obě území zůstala v provincii Milano, používáme proto jeden údaj za původní obec. Následující tabulka uvádí všechny změny přiřazení.

| Původní provincie | Cílová provincie | Obce | Obyvatelé 31. 12. 2000 |
|---|---|---:|---:|
| Milano | Monza e della Brianza | 55 | 767 122 |
| Pesaro e Urbino | Rimini | 7 | 17 319 |
| Ascoli Piceno | Fermo | 40 | 166 816 |
| Foggia | Barletta-Andria-Trani | 3 | 41 629 |
| Bari | Barletta-Andria-Trani | 7 | 341 587 |
| Sassari | Olbia-Tempio | 24 | 131 398 |
| Nuoro | Ogliastra | 23 | 58 951 |
| Nuoro | Oristano | 10 | 15 010 |
| Nuoro | Olbia-Tempio | 2 | 7 613 |
| Nuoro | Cagliari | 13 | 20 387 |
| Cagliari | Medio Campidano | 28 | 106 924 |
| Cagliari | Carbonia-Iglesias | 23 | 134 947 |

**Kanada.** [Statistics Canada, tabulka 17-10-0009-01](https://www150.statcan.gc.ca/t1/tbl1/en/tv.action?pid=1710000901) uvádí k 1. lednu 2000 odhad 30 525 872 obyvatel. [Úplný soubor CSV](https://www150.statcan.gc.ca/n1/tbl/csv/17100009-eng.zip) obsahuje deset provincií a tři teritoria se stejným součtem. Nunavut (27 145) a Severozápadní teritoria (40 623) mají vlastní řádky. Ve hře se podle těchto podílů rozdělí 30 685 730 osob.

## Zaměstnanost a ceny

- **WDI-NE** je [národní míra nezaměstnanosti](https://api.worldbank.org/v2/country/all/indicator/SL.UEM.TOTL.NE.ZS?date=2004&format=json&per_page=350) pro Kosovo, Lichtenštejnsko a San Marino. **WEO** přidává [nezaměstnanost](https://www.imf.org/external/datamapper/api/v1/LUR) Seychel a Tchaj-wanu. Národní definice mají omezenou srovnatelnost s původní modelovanou řadou ILO. U zbývajících 14 správ mimo SAH a VAT chybí rok 2004 také ve zkontrolované [řadě ILOSTAT](https://rplumber.ilo.org/data/indicator/?id=UNE_DEAP_SEX_AGE_RT_A&ref_area=COK&format=.csv). Hodnoty z jiných let jsme nepřenesli.
- **WEO** pro [změnu průměrných cen](https://www.imf.org/external/datamapper/api/v1/PCPIPCH) má přednost při doplnění mezer v původních řadách. U Kosova se používá kód UVK, u Tchaj-wanu TWN. **WB-GDI** označuje [Global Database of Inflation](https://thedocs.worldbank.org/en/doc/1ad246272dbbc437c74323719506aa0c-0350012021/original/Inflation-data.xlsx), list hcpi_a. Výkyvy v Afghánistánu v letech 2000–2002 jsou zatíženy vysokou nejistotou.
- **CEPAL** vychází z [CEPALSTAT 365](https://api-cepalstat.cepal.org/cepalstat/api/v1/indicator/365/records?format=csv), zdroj 1477 ONEI Cuba. Roční průměry 12 měsíčních hodnot za roky 2000 až 2004 jsou 67,1956, 75,2265, 71,2835, 72,7299 a 71,1552. Jejich poměry dokládají čtyři meziroční změny. Bez srovnatelného průměru za rok 1999 necháváme rok 2000 prázdný.
- **FAO** pochází z [FAOSTAT Consumer Price Indices](https://bulks-faostat.fao.org/production/ConsumerPriceIndices_E_All_Data_(Normalized).zip), celkový index 23012. Používáme poměr dvou úplných ročních průměrů. U Cookových ostrovů, Andorry a San Marina část měsíců FAO dopočítává. Plně dopočtené řady včetně Somálska v tabulce nedoplňujeme.

Do hry vstupuje 128 doplňkových pozorování cen ve 31 zemích včetně roku 2005, který už je za hranicí srovnávacího auditu. [Vstupní výběr](../../data/catalogs/supplemental-indicators-2000.json) zapisuje u každé ceny kód zdroje a hodnotu v procentech. Skript `scripts/refresh-historical-indicators.mjs` zachovává přednost WDI. Omezení simulované cenové kotvy na −50 až +100 % ročně se týká importu. Audit ponechává původní hodnoty včetně inflace Zimbabwe 350 % za rok 2004. Samotná simulace může zaznamenat vyšší růst cen i hyperinflaci.
