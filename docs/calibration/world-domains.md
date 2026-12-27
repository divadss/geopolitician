# Společný audit World 2000

[Registr měření](../../scripts/world_domains.py) pokrývá 183 ukazatelů včetně všech 52 položek žebříčku. Pro 31 ukazatelů počítá optimalizátor chybu vůči historickým datům. U dalších šesti zobrazuje srovnání s příbuznou veličinou. Ostatní mají fyzikální nebo účetní kontroly, statistiku četnosti či přehled vývoje. Podíl zdravotní péče nebo školství, který pokryl místní poptávku, nelze přímo srovnávat se školní docházkou nebo délkou života.

[Mezinárodní krize](world-crises.md) popisují patnáct oblastí, četnosti událostí a změny světové kapacity výroby čipů.

## Spuštění

Z kořene repozitáře spusťte následující příkazy. Každý experiment se ukládá do nové složky.

```bash
dotnet build src/WorldSim.Cli -c Release
python scripts/world-audit.py --years 5 --seeds 2000 42 --out .local/world-01 --fail-on-regression
python scripts/world-audit.py --reports .local/world-01/{2000,42}/audit.json --out .local/review-01 --probes territories regimes conflicts
python scripts/world-optimizer.py --out .local/fit-01 --parameters BirthScale MortalityScale MigrationScale --start 2000 --split 2017 --end 2025
```

Volba `--before` přijímá původní audity se stejnou sadou alespoň dvou seedů, délkou a režimem. Volba `--split` vymezuje poslední rok ladění. Přepínač `--fail-on-regression` vrátí chybový kód při překročení limitů. Jednotlivý historický běh pro absolutní kontrolu potřebuje seed 2000 a alespoň pět let. Starší výstupy bez ročních panelů zpracuje původní `world-validation.py`. Pro společný audit je potřeba aktuální `audit-all`.

Společný příkaz používá stejnou validaci, účetní rozklad a porovnání jako [optimalizátor](world-optimizer.md). Specializované kontroly se spouštějí přes `--probes`. Tyto simulace mají vlastní rozsahy a účel.

| Volba | Výsledek |
| --- | --- |
| `territories` | 10 000 podmíněných pokusů a u běhů od 26 let také porovnání skutečných výsledků scénáře |
| `regimes` | Od dvou let přechody režimů, směry změn a délka přechodných správ na historickém panelu |
| `conflicts` | Ověření diplomatické matice, data vyhlášení, prvního kontaktu a míru |
| `horizon` | Samostatný průchod kampaní přes aplikační vrstvu po jednotlivých letech |
| `economy` | Starší souhrn světové ekonomiky a demografie pro přesně 25 let |
| `countries` | Původní porovnání zemí pro pětileté párové měření a alternativní seed |

## Čtení výstupů

V kořeni je `overview.csv`, účetní rozklad `drivers.csv` a při dostupném CLI i `parameters.json` s mezemi a výchozími hodnotami 41 parametrů. Každý seed má vlastní složku.

| Soubor | Význam |
| --- | --- |
| `registry.csv` | Oblast, fyzická jednotka, druh kontroly, reference, normalizační měřítko, odpovídající položka žebříčku a parametry dané oblasti |
| `countries.csv`, `domain-errors.csv` | Původní a přidané hodnoty, reference a znaménková chyba za stát a rok. Jednotka ve sloupci `unit` označuje chybu. |
| `coverage.csv` | Velikost panelu, počet hodnot modelu, referencí a použitelných dvojic, medián a 90. percentil hodnot i absolutních chyb |
| `country-domains.csv` | Rozklad chyb na jednotlivé oblasti s použitelnými referencemi pro každou zemi |
| `country-quality.csv` | Počet dostupných a porovnaných bodů, počet metrik, medián normalizovaných absolutních chyb a nejhorší odchylka včetně roku. Menší je lepší. Porovnávejte státy s podobným pokrytím. |
| `domain-warnings.csv` | Neobvykle malý nebo velký regionální rozptyl a vojenské náklady přes 20 % HDP |
| `rare-events.csv` | Roční a kumulativní události, státoroky, sazba na 100 státoroků, orientační 95% Poissonův interval a počet doložených převratů, pokud je dostupný |
| `domain-drift.csv` | Při kontrole základního běhu pokles úplnosti modelu a posun mediánu nebo 90. percentilu o více než 15 % s minimální základnou 0,01 |

V oblasti konfliktů označuje `nuclearUse` potvrzené zásahy, `nuclearStopped` úplná zachycení a `nuclearPartial` podmnožinu potvrzených zásahů s částečným zachycením. `nuclearBreaches` počítá porušení veřejného závazku i při úplném zachycení. Jedna událost se připisuje pouze jednajícímu státu. `ammunitionLost` je roční součet ztrát munice vlastníka v tunách. Do počtu vzácných událostí se hmotnost nezahrnuje.

[Základní běh](world-domains-baseline.csv) zachycuje roky 2000–2004 pro seed 2000. Kontrola v CI vyžaduje zachování počtu referencí a porovnaných dvojic. U optimalizovaných ukazatelů hlídá medián i 90. percentil absolutních chyb v mezích 110 % původní hodnoty plus 5 % normalizačního měřítka. Původní limity jednotlivých států a ročních výsledků platí souběžně. Pohyb diagnostických ukazatelů je podnět k prověření. Bez historického cíle nelze určit, zda změna znamená zlepšení.

## Metodika

- Každá uzávěrka od února do následujícího ledna zachycuje předchozí měsíc. Toky se sčítají, stavy se čtou na konci roku. Žebříčky mohou ukazovat poslední měsíc, audit porovnává roční agregace. Ukazatel režimu se kvůli porovnání s V-Dem čte v prosinci. Volby, úspěšné i odvrácené pokusy o převrat, revoluce a kolapsy mají vlastní datum. Událost z 1. ledna patří do nového kalendářního roku. Stejné pravidlo platí po obnovení simulace z lednového kontrolního bodu.
- Panel obsahuje 198 výchozích zemí. Přechody hranic mohou změnit pokrytí zemí v čase. Nové vlády vstupují do celosvětových počtů událostí a expozice podle počtu skutečných měsíčních uzávěrek. Znak `WLD` u převratů představuje jedno globální pozorování. Prázdné pole označuje chybějící údaj. Skutečná nula se zachová.
- Porodnost, celková úmrtnost a čistá migrace jsou na 1 000 obyvatel. Ve jmenovateli je průměr měsíčních populací. Válečná úmrtí se přičítají k běžným úmrtím, u vojáků podle bydliště. U civilistů i vojáků se počítá rozdíl kumulativních ztrát regionu mezi měsíčními uzávěrkami. Při obnovení běhu se vychází z uloženého stavu. Součet za všechny země se každoročně ověřuje proti přírůstku celosvětové bilance válečných ztrát. Vraždy na 100 000 osob vyžadují všech 12 měsíčních pozorování.
- HDP a vojenské náklady jsou v milionech běžných USD. Měsíční rozpočet se přepočte příslušným kurzem. Podíl výdajů na obranu je vztažen k ročnímu HDP. Přeshraniční granty organizacím a další mimořádnou pomoc lze zaplatit pouze z volné hotovosti mimo stabilizační fond. Výdaje vstupují do primárního salda.
- Výroba a bilance paliv jsou v TWh. Čistý dovoz elektřiny znamená dovoz minus vývoz. Pro obousměrné a nulové toky je chyba `200 × (model − reference) / max(minimum, |model| + |reference|)`. Minimum je 1 TWh u energií a 0,000001 u ostatních symetrických měr. Podíly se porovnávají v procentních bodech.
- Regionální rozdíly měří populačně vážený variační koeficient pro reálný výstup na obyvatele, dostupnost péče, vzdělání a zaměstnanost. U jednoho obydleného regionu nebo nulového průměru zůstává pole prázdné.
- Začátek války používá stejnou událost jako hlavní audit, u některých konfliktů až první bojový kontakt. Obnovení se eviduje zvlášť. Doba trvání a ukončení dohodou zahrnují jen skončené války se známým začátkem. Aktivní konflikty zůstávají samostatně. U převratů rozhoduje datum skutečného převzetí moci včetně nahrazení jedné junty druhou. Neúspěšné pokusy se počítají zvlášť.
- Interval pro vzácné události používá Byarovu aproximaci a při nulovém počtu přesnou horní mez. Méně než 500 státoroků nebo pět výskytů znamená malý vzorek. Události se mohou shlukovat, interval proto nepředstavuje záruku předpovědi.
- Zdravotnictví, školství, logistika, zpravodajské služby, aliance, nepřátelské vztahy ve sporech, sankce a výzbroj mají také diagnostické výstupy. Výběr parametrů je společný pro oblast. Skutečný vztah parametru a ukazatele vyhodnotí až změna v experimentu.

## Kontrola přenosu konfliktu do domácí ekonomiky

V původním výpočtu měla účast ve válce ve všech regionech země dopad odpovídající přímým bojům. Nyní mají plnou expozici oblasti s aktivní bitvou. Jinde se projeví diplomatické napětí a účast ve válce zvýší jeho spodní mez na 0,35. Horní mez `NationalConflictPressure` se vztahuje také na napětí po skončení bojů.

Při srovnání let 2000–2004 se seedem 2000 měly varianty 0,65, 0,70, 0,75 a 0,80 průměrná skóre 0,46028, 0,46011, 0,45984 a 0,45949. Původními limity za jednotlivé země i celý svět prošla pouze hodnota 0,70. Nižší hodnota překročila mez růstu Angoly a obě vyšší hodnoty překročily mez vývozu v roce 2003. Odchylka růstu Libanonu od historického vývoje za rok 2004 přesto činí přibližně −31,4 procentního bodu. V tomto běhu proběhl jiný konflikt než ve skutečnosti. Malý rozdíl skóre mezi variantami neprokazuje obecnou přesnost předpovědi.

## Historické řady

Soubor [world-domains.csv](world-domains.csv) obsahuje samostatný panel pro zpětné srovnání v letech 2000–2025. Aktualizaci vytvoří `python scripts/world_domain_reference.py .local/domain-sources --download`. Bez přepínače se použijí již stažené zdroje, volba `--out` umožňuje porovnat novou verzi před jejím přijetím. Veřejné databáze mohou revidovat starší hodnoty. Hra výsledky auditu ani historický panel nenačítá.

- [World Development Indicators](https://data.worldbank.org/) poskytují demografii, životní podmínky, HDP, investice, výzkum, bezpečnost a armádu. Identifikátory jsou v [přípravě dat](../../scripts/world_domain_reference.py). Zdrojové kódy XKX, PSE a ESH jsou převedeny na herní KOS, PSX a SAH. Pro přepočet čisté migrace se používá populace ze stávajícího `world-reference.csv`.
- [Our World in Data Energy](https://github.com/owid/energy-data) poskytuje fyzické energetické řady a nízkouhlíkovou výrobu.
- [V-Dem přes OWID](https://ourworldindata.org/grapher/political-regime) a [Powell a Thyne](https://github.com/datasets/coups) doplňují [kontrolu režimů](world-regimes.md).
- Šest nepřímých srovnání zahrnuje počet příslušníků ozbrojených sil včetně odlišně vymezených polovojenských složek, přímá úmrtí v bojích, klasifikaci režimu, Giniho koeficient, podíl investic a poptávku po elektřině. Metodické rozdíly, hranice, přiřazení ztrát a rozdílné časové období omezují jejich využití. Výsledky se do skóre nezapočítávají.
