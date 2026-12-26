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

## Opakování

Ve výchozí revizi po sestavení CLI spusť následující příkaz. Pro nové měření použij jinou složku. Soubory `summary.csv`, `country-errors.csv` a `coverage.csv` odpovídají postupně `world-baseline-2004.csv`, `world-country-errors-2004.csv` a `world-domains-baseline.csv`. Při ověřování změny nesmí srovnávací hodnoty vzniknout z kandidáta, který se hodnotí.

```sh
python3 scripts/world-validation.py --years 5 --seed 2000 --mode historical --out .local/before
python3 scripts/world-validation.py --years 5 --seed 2000 --mode historical --out .local/after --baseline docs/calibration/world-baseline-2004.csv
```

Staré výsledky lze přesně porovnat exportem tří předchozích souborů z revize `b711d17` a použitím stejných mezí. Záznam změn po jednotlivých zemích uchovává také [první úplný výpis kontrol](https://github.com/divadss/geopolitician/actions/runs/51950224257).
