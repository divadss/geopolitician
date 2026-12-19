# Automatická optimalizace všech 12 parametrů World 2000

**Ve hře zůstává nastavení A.** Nejlepší z 28 vyzkoušených změn, varianta 26, snížila souhrnnou chybu v letech 2000–2017 o 0,107 %. V kontrolních letech 2018–2025 chyba o 0,063 % vzrostla. Ke zhoršení došlo při obou posloupnostech událostí. Varianta splnila účetní i historické limity, ale nesplnila podmínku zlepšení v obou obdobích. Nástroj proto nevydal soubor `accepted.json`. Podle výsledků kontrolních let jsme žádnou další variantu nevybírali.

| Období | Počáteční hodnota generátoru | Skóre A | Skóre varianty 26 | Změna chyby |
| --- | ---: | ---: | ---: | ---: |
| 2000–2017 | 2000 | 1,100742 | 1,101719 | +0,089 % |
| 2000–2017 | 42 | 1,103278 | 1,099938 | −0,303 % |
| **2000–2017** | **Obě** | **1,102010** | **1,100828** | **−0,107 %** |
| 2018–2025 | 2000 | 1,872875 | 1,873567 | +0,037 % |
| 2018–2025 | 42 | 1,857174 | 1,858823 | +0,089 % |
| **2018–2025** | **Obě** | **1,865025** | **1,866195** | **+0,063 %** |

## Co se změnilo v kontrolních letech

Chyba klesla u sedmi ze třinácti ukazatelů. Nejvíce pomohl přesnější kurz měn (−0,84 % skóre), následovaly dluh (−0,35 %), dovoz (−0,30 %) a vývoz (−0,29 %). Největší příspěvek ke zhoršení měly devizové rezervy (+1,70 % skóre), kumulativní růst reálného HDP (+0,19 %) a produktivita práce (+0,48 %). Každý ukazatel má jinou výchozí hodnotu, proto se při výpočtu souhrnného skóre průměrují přímo skóre, nikoli jejich procentní změny.

Pro představu o velikosti odchylek následuje jednodušší srovnání. Tabulka uvádí průměr ročních mediánů absolutní procentní chyby zemí přes osm let a oba běhy. Zatímco u dovozu se tento průměr zlepšil jen díky běhu 42, u rezerv i produktivity se zhoršil v obou bězích.

| Ukazatel | A | Varianta 26 |
| --- | ---: | ---: |
| Dovoz | 35,146 % | 34,991 % |
| Devizové rezervy | 57,661 % | 57,825 % |
| Produktivita práce | 19,011 % | 19,207 % |
| Počet obyvatel | 4,628 % | 4,625 % |

V 62 bězích včetně dvou pokračování ze souboru proběhlo 13 344 měsíčních uzávěrek bez porušení účetních kontrol. Oba výchozí audity se po obnovení shodovaly se souvislými běhy až do ledna 2026. Opakování varianty 26 přesně reprodukovalo pozorování za období ladění. Pro srovnání varianty s výchozím nastavením bylo k dispozici 78 882 párových pozorování v období ladění a 33 902 v kontrolním období.

## Jak probíhal výběr

Simulace sledovala 198 výchozích zemí World 2000 při dvou posloupnostech událostí (2000 a 42). U každého z [12 registrovaných parametrů](../../src/WorldSim.Simulation/CalibrationParameters.cs) se vyzkoušela změna o desetinu povoleného rozsahu v obou směrech. Další čtyři varianty změnily všech 12 parametrů současně. Jejich hodnoty pocházejí z trojúhelníkového rozdělení s vrcholem v původním nastavení. Každá změna platila od ledna 2000.

Z 28 variant prošlo limity za roky 2000–2017 celkem 21. Osm z nich snížilo souhrnnou chybu. Z jednotlivých změn nejlépe vyšlo snížení podílu zisku ukládaného do podnikové rezervy ze 7 % na 4 % (varianta 11, skóre 1,101189). Šest variant překročilo limity pro dovoz v letech 2016 nebo 2017. Jedna z nich navíc překročila limit pro výrobu elektřiny v roce 2011. Sedmou vyřazenou variantu zastavila odchylka růstu Tádžikistánu v roce 2004.

Vybraná varianta 26 měla v období ladění nejnižší průměrnou chybu ze všech přípustných nastavení. Nástroj její parametry uložil před spuštěním kontrolních let 2018–2025. Pro tuto kontrolu se výchozí simulace obnovily ze stavu k 1. lednu 2018 a varianta 26 se spustila znovu od roku 2000. Kontrolní roky do výběru varianty nevstupovaly. V minulosti už byly použity při vývoji modelu, takže měření hodnotí shodu s historií a samo o sobě nedokládá přesnost budoucí predikce.

## Co se měřilo

[Metodika skóre](world-optimizer.md#jak-číst-skóre) dává stejnou váhu třinácti ukazatelům. V každém roce a běhu kombinuje medián absolutní chyby (65 %), její 90. percentil (25 %) a absolutní hodnotu mediánu podepsané chyby (10 %). Výsledek se přepočítá na pevnou stupnici ukazatele. Nižší skóre znamená menší chybu. Při porovnání se musí shodovat dostupná pozorování i chybějící údaje.

Přijetí vyžaduje zlepšení průměru v obou obdobích, splnění původních historických limitů a zachování účetních rovností. Pro jednotlivé ukazatele v každém období je přípustný růst chyby nejvýše o 3 % z větší z hodnot 0,1 a výchozího skóre ukazatele. Parametry i váhy skóre jsou modelové předpoklady. Všechny výsledky vycházejí ze stávajících [historických řad](world-reference.csv), jejich [doplnění](world-supplement.csv), [spotřeby domácností](world-consumption.csv) a [produktivity a příjmů](world-living.csv).

## Podklady a opakování

- [Všech 28 variant a výchozí nastavení](world-optimizer-full-trials.csv) obsahují přesné hodnoty parametrů, skóre za roky 2000–2017 a důvody vyřazení. Sloupec `frontier` označuje přípustné varianty, které jiná přípustná varianta nepřekonala bez zhoršení některého ukazatele.
- [Citlivost](world-optimizer-full-sensitivity.csv) obsahuje 312 změn skóre podle směru, parametru a ukazatele. Směrnice platí pro příslušný krok v okolí původního nastavení.
- [Porovnání výchozího nastavení a varianty 26](world-optimizer-full-objectives.csv) uvádí skóre po ukazatelích v obou obdobích. Sloupec `regression` se týká tříprocentní tolerance. Limity jednotlivých let se kontrolují ještě samostatně.

V čisté pracovní kopii verze `5892c2604735f1662fb54358f9febafed99fd89e` spusťte z kořene repozitáře následující příkazy. Nástroj očekává novou výstupní složku.

```bash
dotnet build src/WorldSim.Cli -c Release
DOTNET_PROCESSOR_COUNT=2 python scripts/world-optimizer.py \
  --parameters all --start 2000 --split 2017 --end 2025 \
  --trials 4 --seed 31 --seeds 2000 42 --tolerance 0.03 --jobs 4 --out .local/tuning-all
```

Hledání pokrývá celý registr ekonomické kalibrace. Počet společných pokusů a posloupností událostí omezuje závěry o optimu. Konstanty mimo tento registr zůstaly při pokusu stejné.
