# Inflace, měny a spotřeba domácností ve World 2000

Kontrola navazuje na [obchod a devizové rezervy](world-trade.md). Původní model po úvodním období zvyšoval základ cen a mezd ve všech zemích stejným tempem 2 % ročně. V letech 2006–2024 se tím typická inflace v různých skupinách ekonomik soustředila mezi 1,58 a 1,72 %. V historických řadách byl rozdíl mezi zemědělskými a vyspělými ekonomikami přes tři procentní body.

## Co měříme

- Inflaci porovnáváme jako průměr měsíčních meziročních změn cen. Chybu uvádíme v procentních bodech.
- Roční průměr kurzu udává počet účetních jednotek za dolar. Historické řady převádíme na výchozí jednotku simulace včetně přechodu na euro a měnových reforem. Neslučitelné kurzy zůstávají prázdné.
- Reálnou spotřebu na osobu vyjadřujeme indexem se základem 100 v roce 2000. Model i historie mají vlastní základ. U kurzu a spotřeby měříme procentní odchylku od historické hodnoty.
- Spotřeba zachycuje skutečné nákupy. Kromě příjmu a cen ji ovlivňují i úspory a dostupnost zboží. Slouží jako nepřímá kontrola kupní síly. Z výsledku nelze určit paritu kupní síly mezi zeměmi nebo výši reálných mezd.

Interní audit každý měsíc vydělí výdaje domácností v regionální účetní knize místním indexem spotřebitelských cen a použije stálý výchozí převod měny. Běžné oslabení měny tedy samo o sobě nesníží objem nákupů pouhým přepočtem na dolary. Nákupy připisujeme správci příslušného měsíce. Roční úhrn dělíme průměrem počátečního a konečného počtu obyvatel všech zahrnutých regionů.

Porovnání vychází z [historických řad](world-reference.csv), [doplňujících údajů](world-supplement.csv) a [4 792 pozorování spotřeby pro 192 zemí](world-consumption.csv) v letech 2000–2024. [Národní účty OSN](https://unstats.un.org/unsd/amaapi/api/file/6) uvádějí výdaje domácností včetně neziskových institucí sloužících domácnostem ve stálých cenách roku 2020 v USD. Používáme historický počet obyvatel v daném roce. Výdaje OSN nevstupují do herních rozhodnutí. Chybějící údaje včetně základu řady nedopočítáváme.

Rozsah domácností se v obou řadách může lišit. U sedmi států (Austrálie, Čína, Dánsko, Francie, Nizozemsko, Spojené království a USA) zahrnuje herní ekonomika i samostatně vykazovaná území. Ve výdajích i počtu obyvatel simulace zůstávají stejná území. Samostatná kontrola demografie je nadále vylučuje. Srovnání rovněž mohou ovlivnit změny hranic a odlišné složení cenového koše.

## Úpravy simulace

Měnová unie stanovuje jednu sazbu a jeden kurz. Platby za obchod mezi členy se projeví na jejich běžném a finančním účtu. Při výpočtu poptávky po devizách se přeskočí, protože už probíhají ve společné měně. U společné plovoucí měny do kurzu vstupuje čistý tlak nákupů a prodejů deviz všech členů. Stejně velké příchozí a odchozí platby se vyrovnají i mezi různě velkými ekonomikami. Mez 25 % se na kurz uplatní až u společného salda. Váhou podle nominálního produktu v USD se sčítají také cenové indexy, zveřejněná inflace a hospodářské ukazatele. Měsíční změna cen dál používá výdaje domácností. Při přechodu na společnou měnu se původní účetní jednotka přepočte v den vstupu, poprvé přispěje za celý následující společný měsíc. U pevných kurzů se zachová dohodnutý přepočet i při změně kurzu kotvy.

U rezervních měn pokrývají zahraniční správci rezerv jen část schodku, která zbývá po započtení soukromých investorů. Jejich běžná poptávka po bezpečných aktivech se posuzuje samostatně. Samotný růst dovozního schodku tak nemůže vytvořit poptávku po domácí měně vyšší než daný výpadek.

Kdo měnu jen používá, nemůže rozhodovat o sazbě emitenta. Účetní jednotka vázaná na jeho bankovky sdílí také zpoždění přenosu sazby do úvěrů. Například v Panamě zůstávají účty v balboách, sazbu určuje americký Fed. Samotné udržování pevného kurzu při existenci domácí měnové autority tuto pravomoc nepřevádí. Pro měny se společnou účetní jednotkou uvádí výchozí mandát uživatele bez vlastního hlasu. Ve Švýcarsku tak centrální banka může měnit sazby a používat rezervy, zatímco Lichtenštejnsko přejímá její rozhodnutí. U nových států rozhodují sjednané podmínky oddělení a přistoupení.

Výchozí rozlišení vychází z [evidence měnových institucí](../../data/catalogs/monetary-authorities-2000.json) a [profilu měn](../../data/catalogs/world-2000-profile.json). V případě Panamy jde o záznam `panamaDollarCirculation`, pro frank o `snb`. Zahraniční bankovky v oběhu při paritě 1:1 propojí sazby, pokud má země doloženého emitenta a nemá samostatnou peněžní autoritu.

Ve World 2000 mají domácnosti, podniky a měnová politika společný cenový základ. Od roku 2006 se při obnově smluv během devíti let plynule mění tempo indexace mezd a cen. Dřívější úroveň cen přitom zůstane zachovaná. Dosavadní omezení složeného růstu základu na prvních 360 měsíců zůstává v platnosti. Vývoj po roce 2029 proto vyžaduje samostatnou dlouhodobou kontrolu.

Model používá orientační roční sazby 2,2 % pro vyspělé ekonomiky, 4,6 % pro industrializující se, 5,3 % pro zemědělské, 4,3 % pro surovinové a 3,3 % pro ostatní včetně ostrovních. Výsledný trend kombinuje 65 % sazby skupiny, 10 % původní dvouprocentní sazby a 25 % mediánu dostupné inflace z let 2000–2004. Medián vyžaduje alespoň tři údaje a omezujeme ho na −1 až 12 %. Při kratší řadě používáme výchozí inflaci, případně sazbu skupiny. U výchozí měnové vazby či převzaté měny se tři čtvrtiny rozdílu proti 2,2 % ztlumí. Jde o výchozí nastavení indexace. Skutečné spotřebitelské ceny nadále ovlivňují zásoby, kurz, náklady a dostupnost zboží.

Od šestého roku se u pohyblivých měn počítá také s rozdílem inflace vůči dolaru. Během osmi let začne měnový trh odečítat až 60 % tohoto rozdílu od nominálního úrokového rozdílu. Pro tuto korekci se počítá nejvýše s osmi procentními body v každém směru. Růst reálného produktu nad 1 % může vysvětlit část zdražování domácích služeb bez odpovídajícího oslabení měny. Tato složka je nejvýše 1,5 procentního bodu ročně a slábne s finančním napětím.

Při měsíční změně kurzu se cenový růst domácího koše porovnává s růstem dolarového koše podílem obou cenových změn včetně základu. Pokud by oba koše zdražily o 20 %, měnový tlak z tohoto rozdílu je nulový. Při posuzování odchylky cenových hladin mimo pásmo s násobkem 1,16 má přednost poslední známá hodnota dolarového indexu. Odhad s dvouprocentním trendem se použije pouze při chybějícím indexu.

Při hodnocení produktivity porovnáváme reálný produkt se stejným měsícem loňského roku. Od růstu odečítáme vliv vyšší zaměstnanosti. Propouštění samo údaj o růstu nezvýší. Vliv růstu produktivity na reálné zhodnocení měny se zvyšuje během prvních dvanácti měsíců měřeného růstu. Bez údajů o růstu a inflaci se neuplatní. Společná měna zohledňuje údaje jednotlivých členů podle jejich váhy.

Od šestého roku probíhá tříletý přechod k zohlednění poslední místní ceny spotřebního koše s váhou 40 % při hodnocení příjmu. U dovážené části koše model zohledňuje i vývoj dolarových cen. Domácnosti mohou zvýšit poptávku o 0,25 % měsíčně z úspor nad rezervou ve výši tří až devíti měsíčních příjmů, nejvýše o 6 % měsíčního disponibilního příjmu. Horší zaměstnanost zvyšuje rezervu. Finanční napětí snižuje ochotu čerpat úspory. Jakmile reálný příjem na osobu přesáhne výchozí úroveň o 15 %, roste sklon spořit. Od 215 % výchozího příjmu už domácnosti nezvyšují poptávku z přebytku rezerv a plánované nákupy průmyslového zboží a služeb zmenší o 6,5 %. Výdaje dál omezuje rozpočet po zaplacení základních potřeb i fyzická nabídka.

Parametry jsou modelové odhady laděné podle historického období. Kontrola s jiným semenem ověřuje citlivost na náhodné události ve stejném světě. Sama o sobě nedokládá přesnost předpovědi pro další desetiletí.

## Porovnání s předchozí verzí

Každý rok má stejnou váhu. Nejprve spočítáme medián absolutní chyby zemí, potom průměr ročních mediánů od roku 2006. Zahrnujeme 198 výchozích správ, v jednotlivých ukazatelích pouze dvojice s dostupným srovnáním. [Výsledky po letech](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/world-prices-comparison.csv) uvádějí všech 283 dvojic ukazatele a roku pro semeno 2000. Počet srovnatelných zemí se u žádné z nich nezměnil. Výchozí verze už obsahuje úpravy obchodu a rezerv.

| Ukazatel | Období | Před | Po | Přesnější roky | Poslední rok před → po | Zemí v posledním roce |
|---|---|---:|---:|---:|---:|---:|
| Inflace (p. b.) | 2006–2025 | 2,62 | 2,29 | 16 z 20 | 1,74 → 1,53 | 166 |
| Kurz (%) | 2006–2025 | 25,28 | 21,43 | 17 z 20 | 23,12 → 15,12 | 160 |
| Spotřeba na osobu (%) | 2006–2024 | 17,56 | 17,54 | 8 z 19 | 25,22 → 25,23 | 190 |
| Kumulativní růst reálného HDP (p. b.) | 2006–2025 | 29,72 | 27,76 | 18 z 20 | 47,26 → 42,75 | 179 |
| Dluh vůči HDP (p. b.) | 2006–2024 | 16,65 | 16,77 | 11 z 19 | 19,53 → 21,58 | 186 |
| Dovoz (%) | 2006–2025 | 31,11 | 31,46 | 10 z 20 | 33,99 → 36,36 | 134 |
| Vývoz (%) | 2006–2025 | 38,23 | 38,07 | 13 z 20 | 39,36 → 41,95 | 134 |
| Devizové rezervy (%) | 2006–2025 | 60,66 | 60,37 | 13 z 20 | 62,91 → 61,57 | 128 |
| Populace (%) | 2006–2025 | 2,99 | 3,01 | 11 z 20 | 5,75 → 5,85 | 193 |
| Výroba elektřiny (%) | 2006–2025 | 19,80 | 19,67 | 11 z 20 | 20,48 → 20,24 | 89 |
| Nezaměstnanost (p. b.) | 2006–2025 | 2,06 | 2,10 | 6 z 20 | 2,45 → 2,57 | 173 |

Spotřeba na osobu zůstává celkově zhruba stejně přesná. Výraznější čerpání úspor sice zlepšovalo nákupy v části zemí, ale přehřívalo výrobu a zhoršovalo srovnání růstu i spotřeby po celém světě. Rychlé zavedení rozdílné indexace zase posunulo měny mimo dosavadní toleranci v několika letech. Vybraná varianta zachovává všechny původní limity. Spotřeba se zatím vyhodnocuje samostatně bez nového automatického limitu.

## Rozdíly mezi zeměmi

Inflace v tabulce je medián ročních hodnot 2006–2024 v procentech. U skupin nejdříve počítáme medián pro každou zemi a potom medián zemí. Kurz a spotřeba uvádějí procentní odchylku od historie v roce 2024 **se znaménkem**. Kladné číslo u kurzu znamená slabší simulovanou měnu. Pomlčka označuje chybějící srovnání.

| Země nebo skupina | Inflace před | Po | Historie | Kurz před | Po | Spotřeba před | Po |
|---|---:|---:|---:|---:|---:|---:|---:|
| Vyspělé | 1,64 | 1,89 | 1,70 | −1,91 | 2,82 | −2,90 | −4,67 |
| Zemědělské | 1,58 | 4,13 | 5,35 | −12,24 | 2,76 | −15,86 | −19,24 |
| Industrializující se | 1,62 | 3,55 | 4,85 | −43,67 | −39,14 | −23,93 | −26,43 |
| Ostrovní | 1,61 | 2,09 | 2,55 | 0,21 | 7,42 | −35,86 | −35,06 |
| Ostatní | 1,63 | 2,48 | 2,81 | −3,66 | 0,00 | −11,78 | −16,43 |
| Surovinové | 1,72 | 3,12 | 3,26 | 0,00 | 0,00 | −26,18 | −29,38 |
| Česko | 1,60 | 2,70 | 2,45 | 16,42 | 31,84 | 41,97 | 33,62 |
| USA | 1,72 | 2,00 | 2,13 | 0,00 | 0,00 | −13,46 | −13,82 |
| Čína | 1,50 | 2,03 | 2,00 | −18,04 | −13,94 | −16,47 | −20,36 |
| Uganda | 1,67 | 3,98 | 5,35 | −54,68 | −45,56 | −25,06 | −27,03 |
| Palau | 1,86 | 2,15 | 2,61 | — | — | −50,70 | −53,63 |
| Nigérie | 1,77 | 6,07 | 12,22 | −86,33 | −76,26 | −38,09 | −52,71 |
| Japonsko | 1,52 | 1,03 | 0,34 | −43,42 | −51,06 | 2,79 | 6,08 |
| Rusko | 1,73 | 5,10 | 7,04 | −49,57 | −22,56 | −32,95 | −35,86 |

Česká spotřeba je dál příliš vysoká a odchylka kurzu koruny se zvětšila. V Číně a Ugandě se podařilo zmenšit chybu inflace a kurzu, ale spotřeba je dál podhodnocená. Na Palau chybí srovnatelná historická řada kurzu a model zachycuje jen přibližně polovinu indexu spotřeby. Kolumbie, Kazachstán, Irák a Srbsko patří k největším zhoršením u kurzu při srovnání průměrné absolutní odchylky za jednotlivé země. Tyto případy vyžadují zvláštní rozbor měnových krizí a odlišností obchodních a oficiálních kurzů.

## Kontrola s jiným průběhem událostí

V kontrolním běhu se semenem 42 jsme opět porovnali původní a změněný model při shodném pokrytí všech ročních ukazatelů.

| Ukazatel | Průměr před | Průměr po | Přesnější roky |
|---|---:|---:|---:|
| Inflace (p. b.) | 2,60 | 2,27 | 16 z 20 |
| Kurz (%) | 24,65 | 21,56 | 20 z 20 |
| Spotřeba na osobu (%) | 17,55 | 17,41 | 11 z 19 |
| Kumulativní růst reálného HDP (p. b.) | 29,39 | 27,29 | 18 z 20 |
| Dovoz (%) | 30,71 | 31,54 | 9 z 20 |
| Dluh vůči HDP (p. b.) | 16,43 | 16,47 | 10 z 19 |

V obou bězích se zlepšily kurzy, inflace a růst. U dovozu se chyba zvýšila. Oba běhy také ukazují, proč je potřeba sledovat spotřebu podle skupin. U industrializujících se ekonomik byl medián spotřeby v obou bězích současně o více než 20 % pod historií v pěti letech (2019 a 2021–2024). Před úpravou to byly tři roky. U surovinových ekonomik přetrvává stejný problém v letech 2022–2024. Naopak u zemědělských ekonomik už kontrola nezachytila opakované podhodnocení inflace o více než pět procentních bodů v alespoň třech letech v obou bězích.

Oba 26leté běhy skončily bez porušení účetních a populačních kontrol. Hlavní běh prošel i původními limity pro všech 258 historických srovnání a 1 790 jednotlivých výsledků zemí z roku 2004. Při samostatném pětiletém běhu se všech 10 890 řádků s jednotlivými výsledky let 2000–2004 shodovalo s výchozí verzí.
## Opakování kontroly

Pro samotné porovnání stačí uložené CSV a standardní knihovna Pythonu. Jen při nové přípravě podkladu z tabulky OSN potřebuje skript `scripts/world-consumption.py` balíček `openpyxl` a soubor ISO 3166-1 z balíčku `iso-codes`. Při jiném umístění použijte parametr `--iso`. Import ověřuje cenovou bázi a duplicity. Zahrnuje zvláštní převod kódů Kosova a Palestiny a vynechává správy, které při zahájení hry nejsou samostatné.

```sh
dotnet build -c Release
python scripts/test-world-validation.py
python scripts/test-world-ensemble.py
python scripts/world-validation.py --years 5 --out /tmp/price-5 --baseline docs/calibration/world-baseline-2004.csv
python scripts/world-validation.py --years 26 --out /tmp/price-26 --baseline docs/calibration/world-results-2025.csv
python scripts/world-validation.py --years 26 --seed 42 --out /tmp/price-42
python scripts/world-ensemble.py --reports /tmp/price-26/audit.json /tmp/price-42/audit.json --out /tmp/price-ensemble
```

Uložené výstupy `audit-all` lze znovu vyhodnotit přes `--report`. Pro porovnání změn spotřeby musí obě verze zaznamenávat `annualRealConsumption`. Starší zprávy bez tohoto údaje se nadále vyhodnocují pro původní ukazatele.
