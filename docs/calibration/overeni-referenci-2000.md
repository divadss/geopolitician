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

## Zaměstnanost a ceny

- **WDI-NE** je [národní míra nezaměstnanosti](https://api.worldbank.org/v2/country/all/indicator/SL.UEM.TOTL.NE.ZS?date=2004&format=json&per_page=350) pro Kosovo, Lichtenštejnsko a San Marino. **WEO** přidává [nezaměstnanost](https://www.imf.org/external/datamapper/api/v1/LUR) Seychel a Tchaj-wanu. Národní definice mají omezenou srovnatelnost s původní modelovanou řadou ILO. U zbývajících 14 správ mimo SAH a VAT chybí rok 2004 také ve zkontrolované [řadě ILOSTAT](https://rplumber.ilo.org/data/indicator/?id=UNE_DEAP_SEX_AGE_RT_A&ref_area=COK&format=.csv). Hodnoty z jiných let jsme nepřenesli.
- **WEO** pro [změnu průměrných cen](https://www.imf.org/external/datamapper/api/v1/PCPIPCH) má přednost při doplnění mezer v původních řadách. U Kosova se používá kód UVK, u Tchaj-wanu TWN. **WB-GDI** označuje [Global Database of Inflation](https://thedocs.worldbank.org/en/doc/1ad246272dbbc437c74323719506aa0c-0350012021/original/Inflation-data.xlsx), list hcpi_a. Výkyvy v Afghánistánu v letech 2000–2002 jsou zatíženy vysokou nejistotou.
- **CEPAL** vychází z [CEPALSTAT 365](https://api-cepalstat.cepal.org/cepalstat/api/v1/indicator/365/records?format=csv), zdroj 1477 ONEI Cuba. Roční průměry 12 měsíčních hodnot za roky 2000 až 2004 jsou 67,1956, 75,2265, 71,2835, 72,7299 a 71,1552. Jejich poměry dokládají čtyři meziroční změny. Bez srovnatelného průměru za rok 1999 necháváme rok 2000 prázdný.
- **FAO** pochází z [FAOSTAT Consumer Price Indices](https://bulks-faostat.fao.org/production/ConsumerPriceIndices_E_All_Data_(Normalized).zip), celkový index 23012. Používáme poměr dvou úplných ročních průměrů. U Cookových ostrovů, Andorry a San Marina část měsíců FAO dopočítává. Plně dopočtené řady včetně Somálska v tabulce nedoplňujeme.

Do hry vstupuje 128 doplňkových pozorování cen ve 31 zemích včetně roku 2005, který už je za hranicí srovnávacího auditu. [Vstupní výběr](../../data/catalogs/supplemental-indicators-2000.json) zapisuje u každé ceny kód zdroje a hodnotu v procentech. Skript `scripts/refresh-historical-indicators.mjs` zachovává přednost WDI. Omezení simulované cenové kotvy na −50 až +100 % ročně se týká importu. Audit ponechává původní hodnoty včetně inflace Zimbabwe 350 % za rok 2004. Samotná simulace může zaznamenat vyšší růst cen i hyperinflaci.
