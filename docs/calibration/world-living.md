# Produktivita, příjmy a životní úroveň domácností

Na tento rozbor navazuje [kalibrace devizových rezerv a produktivity práce](world-reserves-productivity.md).

Tato kalibrace navazuje na [ceny a spotřebu](world-prices.md). Základ tvoří stejných 198 výchozích správ v letech 2000–2025. Srovnáváme vývoj každé země proti její vlastní hodnotě v roce 2000. Index 120 znamená růst o 20 %. Výsledky nelze použít jako žebříček úrovně mezd v různých měnách.

## Co měří roční audit

- **Produktivita** je roční reálný HDP dělený průměrným počtem zaměstnaných za dvanáct měsíců. Součet pracovních míst v obou výrobních účtech zahrnuje i zaměstnání rozdělená v podrobnějším přehledu do dalších odvětví. Vojáci se přidávají právě jednou. Měřítkem je [HDP na zaměstnanou osobu ve stálých cenách a paritě roku 2021](https://data.worldbank.org/indicator/SL.GDP.PCAP.EM.KD). Při výpočtu indexu odpadá rozdílná výchozí měnová jednotka.
- **Reálný příjem na obyvatele** vychází z měsíčního disponibilního příjmu domácností po vypořádání daní, odvodů, transferů a přeshraničních plateb. Účet zahrnuje i spotřebovanou potravinovou pomoc a vlastní spotřebu produkce. Částka se dělí cenovým indexem regionu a výchozím kurzem. Roční součet dělíme průměrem populace na začátku a konci roku. V Evropě kontrolujeme [upravený hrubý disponibilní příjem domácností na osobu ve stálých cenách](https://ec.europa.eu/eurostat/databrowser/view/nasa_10_ki/default/table?lang=en) a v USA [reálný osobní disponibilní příjem na obyvatele podle BEA](https://fred.stlouisfed.org/series/A229RX0A048NBEA). Řady se liší pokrytím veřejných služeb poskytovaných v naturáliích, zejména zdravotnictví a školství. Srovnání je orientační.
- **Životní úroveň** ověřujeme přes [reálnou spotřebu na osobu](world-consumption.csv) do roku 2024. Příjem domácnosti mohou také uspořit. Samotné zvýšení příjmů tedy nezaručí vyšší nákupy. Kvalitu veřejných služeb, rozdělení životní úrovně uvnitř země ani subjektivní spokojenost tímto měřítkem přímo neověřujeme.

Původní verze [kontrolního souboru](world-living.csv) pro výsledky tohoto auditu obsahovala 4 443 pozorování produktivity pro 172 zemí a 800 pozorování příjmů pro 32 zemí. Hodnotu za rok 2000 mělo 171, respektive 29 zemí. Další mezery snižují počet srovnatelných zemí v jednotlivých letech. Audit chybějící údaje nedoplňuje. V modelu se příjmy a nákupy vztahují ke všem obyvatelům spravovaných regionů. Platí také [omezení územního srovnání](world-prices.md). Kontrolní řady zůstávají mimo běžící hru.

Při [doplnění ekonomických vstupů](opening-economy.md) přibylo v kontrolním souboru 220 dalších ročních hodnot za Austrálii, Brazílii, Čínu, Japonsko, JAR, Kanadu, Jižní Koreu, Nový Zéland a Spojené království. Celkem máme 1 020 pozorování příjmů ve 41 zemích, z toho 38 zemí se základem v roce 2000. Pro novou skupinu počítáme čistý disponibilní příjem domácností a neziskových institucí na osobu ve stálých cenách. Podíl čistého disponibilního příjmu B6N a konečné spotřeby P3 ze stejného ročního účtu OECD v domácí měně násobíme objemem spotřeby OSN ve stálých cenách a dělíme počtem obyvatel. Jde o odvozenou kontrolní řadu. Zahrnuje spotřební deflátor a liší se od upraveného hrubého příjmu Eurostatu. Porovnáváme vývoj uvnitř zemí. U žádné země nespojujeme příjmové řady různých poskytovatelů a nedoplňujeme chybějící roky interpolací.


## Rozpočty domácností

Pět příjmových pětin už mělo v závěrečném výkazu daně, příjmy, výdaje a zůstatky. Regionální trh nyní používá poslední uzavřené podíly příjmů a úspor už při zadávání objednávek. Při prvním měsíci bez výkazu vznikne rozdělení z dosavadního výpočtu příjmů. Uvnitř země předpokládáme stejné výchozí podíly skupin pro jednotlivé regiony. Každý region má vlastní objem peněz, ceny a zásoby.

Energie, jídlo a objednané cesty se nadále hradí ze souhrnného rozpočtu regionu. Při rozdělení těchto účtů se zohledňují prostředky skupin. U dalších nákupů se u každé skupiny zvlášť posoudí zůstatek, riziko nezaměstnanosti a možnost čerpat úspory. Na celkovou objednávku nadále platí regionální omezení výdajů. Nedostupnou novou objednávku jedné skupiny nepřebírá jiná. Při fyzickém nedostatku se výdaje krátí podle uskutečněných dodávek. Pomoc v naturáliích není dostupná v hotovosti. Regionální výsledky se převedou do národní účetní měny a při závěrce se dorovnají již zaplacené účty podle skutečných příjmů a mobility. Pohled na kupní sílu regionu zahrnuje i následné převody rodinám a dividendy zahraničním vlastníkům.

## Kapitál a výkon za hodinu

Platba za soukromou investici vchází do výdajů jednou při dodání. Náhrada opotřebení a hrazené opravy mají přednost. Dodatečná kapacita čeká na instalaci. Služby se dokončují po další měsíční závěrce, stroje po třech. Až poté se připočítají k provoznímu kapitálu. Rozpracovaná část přechází do dalšího měsíce i přes uložení a načtení hry. Při dokončení se již nic znovu neplatí. Doby instalace jsou modelové odhady. Samostatně účtované veřejné stavby zůstávají mimo tento pořadník.

U průmyslu a služeb závisí kapacita na počtu hodin, dostupném kapitálu na hodinu a změně vzdělání. Větší vybavení stroji má silnější vliv v průmyslu. Služby citlivěji reagují na kvalifikaci. Polovina změny hodinového výkonu se promítá do mzdového základu. V národním přehledu se skutečně odpracované hodiny rozdělují mezi 15 odvětví podle jejich podílu na práci a vytížení zakázkami. Reálná přidaná hodnota za hodinu používá společný národní cenový index. Jde o modelový rozpad společných účtů. Samostatná data o cenách a odpracovaných hodinách všech odvětví pro každou zemi zatím chybějí.

## Parametry kalibrace

- Podíl skupiny na nutných platbách vychází ze 45 % z počtu osob a z 55 % z příjmu. Při plánování volitelných nákupů jsou váhy 10 a 90 %. Vedle původního čerpání přebytečných úspor může skupina s rezervou nad šest měsíčních příjmů využít až 14 % rozdílu mezi 78 % svého příjmu a skutečnými výdaji, pokud je tento rozdíl kladný. Rozdíl měříme v podílech na příjmu a omezujeme na 35 procentních bodů. Vliv roste postupně do osmnácti měsíců rezerv, klesá při finančním napětí a využívá původní přechod po prvních pěti letech.
- Poměr instalovaného kapitálu k dostupným hodinám vztahujeme k výchozímu vybavení. U průmyslu je koeficient logaritmu tohoto poměru 0,075, u služeb 0,025. Vliv změny vzdělání má koeficienty 0,08 a 0,18. Logaritmus je omezen na ±0,8 a rozdíl vzdělání na ±0,3. Jde o dvě skupiny výrobních kapacit. Patnáct odvětví dělí jejich výsledek, každé s vlastním počtem pracovníků a poptávkou.
- Po úvodních pěti letech porovnáváme reálný produkt za posledních dvanáct uzavřených měsíců na aktuální pracovní místo s výchozím výkonem na pracovní místo ve stejných regionech. To tlumí vliv jednorázových sklizní. Údaje z posledního měsíce o zaměstnanosti mohou při prudkém propouštění tento výpočet zkreslit. Roční audit používá průměr zaměstnanosti za celý rok.
- Pod 108 % výchozího výkonu na pracovníka existuje dodatečný prostor pro obnovu. Přínos vyžaduje vybavení, kvalifikaci, elektřinu a vstupy. U ostrovních a industrializujících se ekonomik se přidává možnost převzít výrobní postupy. Nad 110 % výchozího výkonu postupně roste náročnost dalšího růstu podle dosažené produktivity. Na obnovu kapitálu připadá více u surovinových a smíšených ekonomik. Vysoký podíl dokončených investic toto zpomalení tlumí.

Parametry jsou odhady pro hru, společné pro příslušné skupiny ekonomik. Při výběru varianty jsme porovnávali chyby v celém období a ponechali původní limity ostatních ukazatelů. Druhé náhodné semeno ověřuje citlivost na jiné události při stejných výchozích podmínkách. Výsledky nelze vydávat za ověření budoucí předpovědi.

## Výsledky

U každé země počítáme procentní rozdíl indexu vůči historii. Nejprve spočítáme medián absolutních odchylek zemí za rok, potom průměr ročních mediánů od roku 2006. Při výpočtu má každá země stejnou váhu. [Soubor ročních výsledků](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/world-living-comparison.csv) uvádí 335 srovnání let a ukazatelů pro hlavní běh se semenem 2000.

| Ukazatel | Období | Před | Po | Přesnější roky | Poslední rok před → po | Zemí v posledním roce |
|---|---|---:|---:|---:|---:|---:|
| HDP na pracovníka (%) | 2006–2025 | 17,20 | 16,11 | 18 z 20 | 22,74 → 20,28 | 165 |
| Reálný příjem na osobu (%) | 2006–2025 | 14,71 | 13,01 | 17 z 20 | 22,06 → 18,55 | 28 |
| Reálná spotřeba na osobu (%) | 2006–2024 | 17,54 | 17,41 | 10 z 19 | 25,23 → 24,66 | 190 |
| Kumulativní růst reálného HDP (p. b.) | 2006–2025 | 27,76 | 27,60 | 11 z 20 | 42,75 → 44,96 | 179 |
| Inflace (p. b.) | 2006–2025 | 2,29 | 2,28 | 15 z 20 | 1,53 → 1,50 | 166 |
| Nezaměstnanost (p. b.) | 2006–2025 | 2,10 | 2,08 | 14 z 20 | 2,57 → 2,49 | 173 |
| Dluh vůči HDP (p. b.) | 2006–2024 | 16,77 | 16,60 | 11 z 19 | 21,58 → 20,62 | 186 |
| Kurz (%) | 2006–2025 | 21,43 | 21,76 | 5 z 20 | 15,12 → 15,93 | 160 |
| Dovoz (%) | 2006–2025 | 31,46 | 31,84 | 8 z 20 | 36,36 → 38,72 | 134 |
| Vývoz (%) | 2006–2025 | 38,07 | 38,07 | 11 z 20 | 41,95 → 42,10 | 134 |
| Devizové rezervy (%) | 2006–2025 | 60,37 | 61,05 | 3 z 20 | 61,57 → 62,36 | 128 |
| Populace (%) | 2006–2025 | 3,01 | 3,02 | 7 z 20 | 5,85 → 6,02 | 193 |
| Výroba elektřiny (%) | 2006–2025 | 19,67 | 19,15 | 14 z 20 | 20,24 → 15,91 | 89 |

### Vybrané země v roce 2024

Tabulka ukazuje indexy se základem 100 v roce 2000, nikoli odchylky. Pomlčka znamená chybějící srovnání. Samotné modelové hodnoty jsou dostupné v souboru `countries.csv`.

| Země | Produktivita před | Po | Historie | Příjem před | Po | Historie | Spotřeba před | Po | Historie |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Česko | 252,9 | 188,3 | 150,3 | 225,7 | 155,5 | 165,3 | 199,8 | 149,6 | 149,5 |
| USA | 152,1 | 141,4 | 140,0 | 150,2 | 139,3 | 148,0 | 125,4 | 118,4 | 145,6 |
| Čína | 502,8 | 528,6 | 610,5 | — | — | — | 424,1 | 456,6 | 532,5 |
| Uganda | 125,5 | 130,2 | 157,9 | — | — | — | 118,6 | 128,8 | 162,5 |
| Palau | — | — | — | — | — | — | 65,8 | 66,5 | 141,9 |
| Nigérie | 168,5 | 171,4 | 156,0 | — | — | — | 128,3 | 131,9 | 271,3 |
| Japonsko | 137,4 | 121,7 | 111,3 | — | — | — | 120,7 | 112,3 | 113,8 |
| Rusko | 231,5 | 226,2 | 190,8 | — | — | — | 206,0 | 204,3 | 321,2 |
| Německo | 142,4 | 136,2 | 112,9 | 126,9 | 120,3 | 131,7 | 126,9 | 120,8 | 117,7 |
| Polsko | 217,8 | 167,3 | 190,8 | 203,4 | 135,2 | 208,7 | 191,1 | 134,0 | 219,9 |
| Indie | 239,4 | 257,9 | 279,7 | — | — | — | 202,8 | 226,5 | 291,2 |
| Dánsko | 90,0 | 102,1 | 122,8 | 81,3 | 94,5 | 136,5 | 80,2 | 93,2 | 120,3 |

Při porovnání průměrné absolutní odchylky v jednotlivých zemích s alespoň deseti roky pozorování se zlepšila produktivita v 95 ze 171 zemí, příjmy v 16 z 29 a spotřeba ve 109 ze 191. V Česku pokleslo nadhodnocení produktivity i spotřeby. V Polsku ale příjmy a spotřeba rostou příliš pomalu. V USA se v roce 2024 zpřesnila produktivita a zhoršil příjem i spotřeba. Za celé sledované období se však příjmy v USA přiblížily historii. U Číny a Ugandy přetrvává podhodnocení spotřeby. Na Palau stále vychází méně než polovina historického indexu. U exportérů surovin je potřeba prověřit zejména Alžírsko, Omán, Brunej a Saúdskou Arábii, kde se chyba produktivity výrazně zvětšila.

### Kontrola s jiným průběhem událostí

V obou verzích jsme změnili semeno na 42. Počty dostupných srovnání zůstaly stejné.

| Ukazatel | Průměr před | Průměr po | Přesnější roky |
|---|---:|---:|---:|
| HDP na pracovníka (%) | 17,00 | 15,55 | 16 z 20 |
| Reálný příjem na osobu (%) | 16,40 | 12,69 | 19 z 20 |
| Reálná spotřeba na osobu (%) | 17,41 | 17,56 | 7 z 19 |
| Kumulativní růst reálného HDP (p. b.) | 27,29 | 26,75 | 12 z 20 |
| Kurz (%) | 21,56 | 21,90 | 6 z 20 |
| Dovoz (%) | 31,54 | 31,23 | 10 z 20 |
| Devizové rezervy (%) | 59,36 | 59,47 | 11 z 20 |

V obou bězích se zlepšily příjmy a produktivita. U spotřeby je změna malá a její směr se liší. Zvětšila se chyba měnových kurzů a rezerv. V letech 2022–2025 byl navíc u smíšených ekonomik s dostupnými řadami medián reálných příjmů v obou bězích o více než 20 % pod historií. U dalších úprav je proto důležité sledovat vývoj po skupinách i jednotlivé země.

### Shoda výsledků v jednotlivých zemích

Pro každou zemi jsme zvlášť spočítali průměr absolutních procentních chyb od roku 2006. Zahrnujeme alespoň deset let se srovnatelnými údaji ve všech čtyřech simulacích. Počet zemí ukazuje, jak rozšířená změna je. Její velikost v tomto počtu nehraje roli.

| Ukazatel | Zlepšení v obou bězích | Zhoršení v obou bězích | Rozdílný výsledek | Celkem zemí |
|---|---:|---:|---:|---:|
| HDP na pracovníka | 84 | 67 | 20 | 171 |
| Reálný příjem na osobu | 16 | 12 | 1 | 29 |
| Reálná spotřeba na osobu | 103 | 76 | 12 | 191 |

Například v Česku se v obou bězích zlepšily všechny tři ukazatele. V Polsku se v obou bězích zpřesnila pouze produktivita. Na Palau se spotřeba v hlavním běhu za rok 2024 přiblížila historii, ale její průměrná chyba za celé období se v obou bězích zvětšila.

Oba 26leté běhy uzavřely všech 312 měsíců bez porušení účetních a populačních kontrol. Hlavní běh skončil s 199 správami a kontrolní s 200. Historické srovnání stále sleduje 198 výchozích správ. Hlavní běh prošel původními limity pro 258 historických srovnání a 1 790 jednotlivých výsledků zemí z roku 2004. Samostatný pětiletý běh také prošel a jeho prvních 12 870 řádků hodnot se shodovalo se začátkem dlouhého běhu. Nové metriky doplňují kontrolní výstup a nemají vlastní závazné limity.

## Opakování kontroly

Roční kontrolu lze spustit přímo z uložených podkladů. Skripty používají standardní knihovnu Pythonu.

```sh
dotnet build -c Release
python scripts/test-world-validation.py
python scripts/test-world-ensemble.py
python scripts/world-validation.py --years 5 --out /tmp/living-5 --baseline docs/calibration/world-baseline-2004.csv
python scripts/world-validation.py --years 26 --out /tmp/living-26 --baseline docs/calibration/world-results-2025.csv
python scripts/world-validation.py --years 26 --seed 42 --out /tmp/living-42
python scripts/world-ensemble.py --reports /tmp/living-26/audit.json /tmp/living-42/audit.json --out /tmp/living-ensemble
```

K obnovení historického souboru slouží `python scripts/world-living.py <adresář>`. Skript používá mapování ISO 3166-1 z balíčku `iso-codes`, jehož umístění lze změnit volbou `--iso`. Do adresáře patří následující soubory. Pro obě tabulky OECD lze zadat samostatný adresář volbou `--oecd`.

| Soubor | Zdroj a řada |
|---|---|
| `SL.GDP.PCAP.EM.KD.json` | [World Development Indicators](https://api.worldbank.org/v2/country/all/indicator/SL.GDP.PCAP.EM.KD?format=json&per_page=20000), jedna úplná stránka |
| `eu.json` | [Eurostat, roční sektorové účty](https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/nasa_10_ki?lang=en&freq=A), S14_S15, B7G_R_HAB_2010 |
| `usa.csv` | [BEA přes FRED](https://fred.stlouisfed.org/graph/fredgraph.csv?id=A229RX0A048NBEA), A229RX0A048NBEA |
| `balance.csv` | [OECD, roční sektorové účty](https://sdmx.oecd.org/public/rest/data/OECD.SDD.NAD,DSD_NASEC10@DF_TABLE13_BAL,1.1/?format=csvfilewithlabels), S1M, B6N |
| `expense.csv` | [OECD, roční výdaje](https://sdmx.oecd.org/public/rest/data/OECD.SDD.NAD,DSD_NASEC10@DF_TABLE13_EXP,1.1/?format=csvfilewithlabels), S1M, P3 |

Zveřejňovatelé mohou historické řady revidovat. Pro přesné opakování výsledků použijte soubor v repozitáři. Výchozí simulaci jsme spustili se stejným rozšířeným měřením před změnou mechanismů. Starší výstup bez měsíčních součtů příjmů a počtů pracovníků lze číst i nadále, chybějící ukazatele v něm nelze zpětně odvodit z HDP.
