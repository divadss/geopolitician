# Pokrytí výchozích ekonomických údajů ve World 2000

Na začátku hry má každá ze 198 správ vyplněno všech 12 ekonomických ukazatelů. Do těchto 2 376 položek se jako jedna počítá i celá pětice příjmových podílů. Černá Hora a Jižní Súdán v roce 2000 ještě netvoří samostatné ekonomiky.

Rozdělení společných hodnot mezi regiony popisuje [regionální kalibrace](regional-economy-2000.md).

Na [první doplnění](opening-economy.md) navazuje [755 záznamů pro 164 správ](../../data/catalogs/opening-economy-completion-2000.json). Sedm využívá přímo zveřejněný ukazatel, 129 vzniklo přepočtem jiných údajů dané země a 619 srovnáním s jinými zeměmi. Úplnost vyjadřuje pokrytí simulace. U velmi malých území, uzavřených ekonomik a zemí v konfliktu mají srovnávací odhady zvlášť velkou nejistotu.

| Ukazatel | Dříve pokryto | Přímý údaj | Odvozeno za zemi | Srovnání zemí |
|---|---:|---:|---:|---:|
| Spotřeba domácností / HDP | 195 | 0 | 0 | 3 |
| Fixní investice / HDP | 195 | 0 | 0 | 3 |
| Růst reálného HDP v roce 2000 | 195 | 0 | 0 | 3 |
| Medián růstu v letech 1996–1999 | 195 | 0 | 0 | 3 |
| Hrubé národní úspory / HDP | 165 | 0 | 0 | 33 |
| Úvěry soukromému sektoru / HDP | 174 | 0 | 0 | 24 |
| Kapitál bank / aktiva | 87 | 1 | 31 | 79 |
| Nevýkonné úvěry / úvěry | 91 | 0 | 0 | 107 |
| Celková produktivita faktorů | 119 | 0 | 0 | 79 |
| Měsíční pracovní doba | 70 | 6 | 1 | 121 |
| Výdaje na výzkum / HDP | 83 | 0 | 0 | 115 |
| Příjmové podíly pěti skupin | 52 | 0 | 97 | 49 |

Dřívější pokrytí zde zahrnuje i pět údajů vyplývajících ze samostatných [bankovních bilancí](../../data/catalogs/banking-2000.json) Česka a Slovenska. Tyto bilance mají přednost. Původní podíly JAR se přesunuly z kódu do hlavního katalogu. Mezi tři země bez odpovídajících národních účtů v prvních čtyřech řádcích patří Niue, Západní Sahara a Vatikán.

## Podklady a převody

- **Pracovní doba.** [ILOSTAT](https://rplumber.ilo.org/data/indicator/?id=HOW_TEMP_SEX_NB_A) udává skutečně odpracované hodiny za týden pro obě pohlaví dohromady. Poslední hodnotu z let 1995–2000 násobíme 52/12. U Botswany, Panamy, Paraguaye a JAR označuje příznak B zlom v časové řadě. Používáme jen úroveň. Keňa a Šalomounovy ostrovy mají údaje za rok 1999. Pro Ázerbájdžán slouží [rozdělení zaměstnaných podle hodin](https://rplumber.ilo.org/data/indicator/?id=EMP_TEMP_SEX_HOW_NB_A) za rok 2000, šetření BA:125. Používáme středy intervalů, nulu u osob bez odpracovaných hodin a 55 hodin ve skupině od 49 hodin výše. Součet počtů musí odpovídat celku.
- **Příjmy.** [Frederick Solt, SWIID 9.92](https://doi.org/10.7910/DVN/LM4OWF) poskytuje standardizované odhady Giniho koeficientu disponibilních příjmů. Používáme rok 2000, u Kuvajtu 1999. Koeficient sám neurčuje rozdělení jednoznačně. Předpokládáme lognormální rozdělení se směrodatnou odchylkou logaritmu příjmů `σ = √2 Φ⁻¹((1 + G) / 2)`. Rozdíly hodnot Lorenzovy křivky `Φ(Φ⁻¹(p) − σ)` na hranicích pětin určují podíly. U 52 správ s dřívějším rozdělením byl medián absolutní odchylky podílu nejbohatší pětiny 2,27 procentního bodu. Vstupní šetření se mohou překrývat. U historických celků Srbska a Súdánu nepoužíváme šetření pouze za část území.
- **Bankovní kapitál.** [WDI](https://databank.worldbank.org/data/download/WDI_CSV.zip) poskytuje pro Bosnu a Hercegovinu `FB.BNK.CAPA.ZS` za rok 2000. U dalších 31 zemí přibližujeme kapitál vůči aktivům poměrem rentability aktiv a vlastního kapitálu po zdanění z [GFDD](https://databank.worldbank.org/data/download/GFDD_CSV.zip), řady `GFDD.EI.05` a `06`. Kontrolujeme i výsledek před zdaněním z řad `09` a `10`. Rozdíl musí být pod 3 procentními body, oba poměry v rozmezí 1,5–30 % a absolutní rentabilita vlastního kapitálu alespoň 1 %. Používáme rok 2000, případně 1999. Výkazy nemusejí pokrývat stejné banky. Při porovnání 67 zemí s dostupným poměrem kapitálu k aktivům GFDD za stejný rok vychází medián absolutní odchylky 1,10 procentního bodu.

## Srovnání zemí

Pro každý ukazatel vybíráme sedm nejbližších zemí se známým vstupem. Při výběru se zohledňuje kupní síla, počet obyvatel, průmysl, urbanizace, vzdělání, zaměstnanost, zemědělství a zeměpisná vzdálenost. Váhy a výjimky určuje funkce `neighbours` v [generátoru](../../scripts/complete-opening-economy.py). Srovnání produktivity navíc využívá výkon na zaměstnaného v paritě kupní síly z WDI (`SL.GDP.PCAP.EM.KD`). Pro pracovní dobu se porovnává kupní síla, poměr pracovní účasti žen a mužů (`SL.TLF.CACT.FM.ZS`), podíl samostatně výdělečných osob (`SL.EMP.SELF.ZS`) a poloha. Pro růst se porovnává kupní síla, velikost populace a poloha.

Nejnižší a nejvyšší hodnotu omezíme na druhou nejnižší a druhou nejvyšší, pak použijeme průměr s vyšší vahou bližších zemí. U kolísavého růstu má polovinu váhy medián celého vzorku. Příjmové podíly normalizujeme na součet jedna. Každý řádek uchovává sedm kódů srovnávaných zemí. Další srovnávací odhady, poměry odvozené z rentability bank a scénářové hodnoty KLDR se do vzorku nezařazují.

### Kontrola odhadů

U každé země se známým vstupem jej postupně vynecháme a zkusíme dopočítat. Tabulka uvádí mediány absolutních odchylek vůči známým vstupům. Prosté srovnání používá medián ostatních zemí. Výsledky sloužily k výběru proměnných a vah, takže mohou být příznivější než přesnost u zemí bez dat.

| Ukazatel | Zemí | Prostý medián | Srovnávací odhad |
|---|---:|---:|---:|
| Spotřeba / HDP | 194 | 10,80 p. b. | 7,56 p. b. |
| Investice / HDP | 194 | 4,19 p. b. | 3,75 p. b. |
| Úspory / HDP | 164 | 6,95 p. b. | 5,35 p. b. |
| Předchozí růst | 194 | 1,59 p. b. | 1,53 p. b. |
| Růst v roce 2000 | 194 | 1,78 p. b. | 1,66 p. b. |
| Měsíční pracovní doba | 77 | 14,85 h | 9,37 h |
| Celková produktivita faktorů | 118 | 0,246 | 0,099 |
| Podíl příjmů horní pětiny | 149 | 5,33 p. b. | 2,87 p. b. |
| Výzkum / HDP | 83 | 0,42 p. b. | 0,20 p. b. |
| Soukromé úvěry / HDP | 172 | 17,89 p. b. | 9,91 p. b. |
| Kapitál / aktiva | 86 | 2,50 p. b. | 1,74 p. b. |
| Nevýkonné úvěry | 89 | 5,60 p. b. | 3,97 p. b. |

## Obnovení

Po obnovení první dávky uložte výše uvedené soubory ILOSTAT jako `ilo-total.csv` a `bands.csv`, [archiv SWIID](https://dataverse.harvard.edu/api/access/datafile/13657070) jako `swiid.zip` a archivy WDI a GFDD jako `wdi.zip` a `gfdd.zip`. Generátor vystačí se standardní knihovnou Pythonu 3.10 nebo novějšího. Parametr `--prior` lze vynechat, pokud jsou všechny soubory ve stejné složce.

```sh
python scripts/complete-opening-economy.py vstupy --prior prvni-davka --check
python scripts/test-world-validation.py
```

Při stažení mohou poskytovatelé data aktualizovat. Kontrolní součty SHA-256 použitých souborů umožňují odlišit změnu podkladu od změny výpočtu.

```text
f7354ba43bff804fcaf52592c6847b843501e6042cfdf7ae23f30dffd33a5ccb  wdi.zip
6e54476b483076241f87b4f2d5c3fc35eea1fa7e86b32e0a399bf4cdbf3f0a51  gfdd.zip
d36c541307a4e3d16f79f878ae9c23f88effb6650ebc634be829870f383dbbf0  swiid.zip
ed4e4486cbf382b4dcc4c133aa7089065d5e15d1d7ed56877e67df5c25872d02  ilo-total.csv
a445ccbc2db5d6813567ab0026c77c00d16690553e473dac256cc93b638bacc5  bands.csv
```

## Využití v simulaci

Hlavní katalog, první a druhou dávku načítá `EconomicObservation.Apply`. Duplicita ukazatele pro stejnou zemi je chyba. U nových podílů investic, spotřeby a úspor platí stejná třetinová váha jako v první dávce. Odhad úvěrů, podílu kapitálu a podílu nevýkonných úvěrů ze srovnávaných zemí má při sestavení bankovní bilance váhu 30 %, kapitál odvozený z rentability 65 %. Zbytek připadá na původní model podle hospodářské úrovně země. Jde o kalibrační váhy.

Pracovní doba vstupuje do regionální zaměstnanosti. Výzkum čerpá z objemu investic a jeho výdaje omezuje skutečně dostupná částka. Rozdělení příjmů se při měsíční uzávěrce upravuje podle zaměstnanosti, mezd, transferů a politiky přerozdělování. Změna rozdělení zachovává celkový příjem domácností. Národní údaje a srovnávací skupiny jsou uloženy v interních katalozích.

Při odhadu celkové produktivity faktorů přebíráme 20 % rozdílu mezi neutrální a odvozenou technologickou úrovní. Stejnou váhu dostává vliv produktivity na zpomalení dlouhodobého růstu vyspělých ekonomik. Pokud by se uplatnila jen změna technologie, v modelu by nad původním růstovým trendem vznikl i dodatečný výnos z dohánění technologického rozdílu.

## Ověření v letech 2000–2004

V historickém režimu proběhlo 60 měsíčních uzávěrek se semeny 2000, 42 a 2026. Hlavní běh splnil všech 1 790 jednotlivých mezí i původní limity světových mediánů. U kumulativního růstu do roku 2003 klesl medián absolutní odchylky po sjednocení váhy produktivity z 5,25 na 4,70 procentního bodu. Dosavadní mez je 4,98.

Tabulka porovnává medián absolutních odchylek za rok 2004 na stejných zemích jako po první dávce. Sloupce před a po se vztahují k doplnění 755 údajů. Třetí běh slouží ke kontrole citlivosti na náhodné události.

| Ukazatel | Zemí | 2000 před | 2000 po | 42 před | 42 po | 2026 po |
|---|---:|---:|---:|---:|---:|---:|
| Růst reálného HDP od roku 2000 | 194 | 5,15 p. b. | 5,03 p. b. | 6,21 p. b. | 6,45 p. b. | 5,48 p. b. |
| Spotřeba na osobu | 191 | 6,50 % | 6,45 % | 6,79 % | 6,67 % | 7,11 % |
| Příjem na osobu | 38 | 4,02 % | 4,42 % | 5,06 % | 4,91 % | 5,09 % |
| Výkon na zaměstnaného | 171 | 5,83 % | 5,67 % | 5,98 % | 6,07 % | 5,43 % |
| Nezaměstnanost | 182 | 1,15 p. b. | 1,13 p. b. | 1,18 p. b. | 1,18 p. b. | 1,12 p. b. |
| Rezervy | 168 | 49,35 % | 51,22 % | 50,01 % | 49,51 % | 48,14 % |

U příjmů je srovnatelná historická řada jen pro 38 zemí. Přesnost příjmů, růstu a výkonu na zaměstnaného se mezi běhy mění oběma směry. [Citlivější kontrola meziročních změn](world-ensemble.md) označila při dvojici semen 2000 a 42 celkem 319 pohybů oproti předchozím 318. Ve všech třech bězích dohromady označila 475 pohybů, zejména u dluhu, inflace a měnového kurzu. Tyto změny slouží k samostatnému posouzení. U malých základen může velká relativní změna představovat velmi malý objem. Například výroba elektřiny ve Vatikánu se v hlavním běhu v roce 2002 zvýšila o 342 %, tedy asi o 0,8 GWh. Přetrvávají příliš nízké rezervy zemědělských ekonomik a nižší dluh ostrovních, smíšených a industrializujících se ekonomik.

```sh
dotnet build src/WorldSim.Cli -c Release
python scripts/world-validation.py --years 5 --seed 2000 --out .local/validation --baseline docs/calibration/world-baseline-2004.csv
python scripts/world-validation.py --years 5 --seed 42 --out .local/alternate-42
python scripts/world-validation.py --years 5 --seed 2026 --out .local/alternate-2026
python scripts/world-ensemble.py --reports .local/validation/audit.json .local/alternate-42/audit.json .local/alternate-2026/audit.json --out .local/ensemble
```
