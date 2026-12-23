# Ověření ekonomiky v plném světě

Každý dlouhý běh začíná 1. ledna 2000 se 198 zeměmi a 3 470 regiony. Běží 9 497 dní až do uzávěrky prosince 2025, včetně demografie, politiky, dopravy a konfliktů. Používáme semena 42, 2000 a 2026 a volný režim. Počet států i hranice se mohou měnit. Pozdější skutečné hodnoty slouží pouze ke srovnání po doběhu.

## Historická shoda

Pro každé semeno měříme medián absolutní chyby mezi zeměmi se srovnatelným pozorováním. Potom bereme medián tří výsledků. Menší číslo znamená lepší shodu. Rozdíl kumulativního růstu reálného HDP od roku 2000 je v procentních bodech. U produktivity a reálného příjmu na obyvatele se porovnávají relativní změny indexu s bází v roce 2000. Příjmy mají pro rok 2025 srovnání jen u 28 zemí. Stejná semena sloužila k úpravám i vyhodnocení, takže výsledky nevypovídají o přesnosti na nezávislém vzorku.

| Ukazatel | Zemí | Původní | První verze | Druhá verze | Po úpravě | Cíl pod |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Devizové rezervy | 128 | 62,86 | 64,55 | 59,49 | 60,04 | 35 |
| Vývoz | 134 | 49,66 | 50,25 | 46,34 | 46,48 | 25 |
| Dovoz | 134 | 41,26 | 44,06 | 43,21 | 44,08 | 25 |
| Produktivita | 165 | 23,35 | 27,23 | 19,96 | 22,89 | 15 |
| Reálný příjem na osobu | 28 | 19,01 | 20,88 | 23,79 | 16,53 | 12 |
| Kurz měny | 160 | 20,87 | 20,47 | 21,19 | 21,60 | 15 |
| Růst reálného HDP v p. b. | 179 | 47,31 | 50,98 | 53,36 | 50,13 | 25 |
| Populace | 193 | 10,57 | 10,77 | 10,83 | 10,77 | – |
| Výroba elektřiny | 89 | 18,27 | 21,12 | 21,82 | 21,18 | – |
| Nezaměstnanost v p. b. | 173 | 2,56 | 2,79 | 2,77 | 2,74 | – |
| Inflace v p. b. | 166 | 1,60 | 1,64 | 1,61 | 1,60 | – |

Mimo uvedené procentní body jsou výsledky v procentech. [Odchylky po semenech](errors.csv) zahrnují také roky 2004 a 2014. Všechny tři závěrečné běhy prošly účetními a stavovými kontrolami bez porušení.

Výchozí větev `3b01b92` slouží pro srovnání hodnot. Původní audit hlásil 3 820, 3 397 a 3 282 porušení v pořadí uvedených semen. Počítal mezi ně opakovaně i domácí posádky vnitrozemského námořnictva. Kontrola nyní připouští jejich doložené domácí stanoviště, cesta na moře stále vyžaduje spojení. Oprava opakovaného doplnění zásob jídla odlišuje ID událostí. Kontrola splátek státních dluhopisů používá shodné dorovnání splatností s pokladnou. V prvním měsíci mají emitenti měn váhu podle výchozího výkonu.

První verze systému přeceňovala růst efektivity vyspělých ekonomik a podceňovala zapojení chudších zemí do obchodu. Úprava vyhodnocuje dvě poslední uzavřená období po dvanácti měsících. Zvyšuje váhu tohoto signálu během pěti let. Rozhodují reálný produkt na osobu ve výchozích cenách, stabilita, dovednosti, investice, energie a dostupnost vstupů. Stejný princip omezuje dvojí započítání vlastního výzkumu a upravuje motivaci vytvářet rezervy při nedostatečném krytí dovozu.

Ve druhé verzi klesla chyba produktivity, současně se zhoršil příjem domácností. Závěrečná úprava proto ponechává i zavedeným výrobcům část přínosu přejatých technologií a méně omezuje jejich zapojení do zahraničních dodávek. V porovnání s původním stavem se zlepšily čtyři ze sedmi hlavních ukazatelů. U dovozu, kurzu a růstu HDP se chyba zvětšila. Žádný ze sedmi ukazatelů zatím nesplnil cílovou přesnost. Největší systematickou odchylku mají rezervy, kde medián chyby se znaménkem činí −43,66 %.

V semeni 42 překročila změna obyvatel a produkce Tádžikistánu v roce 2024 meziroční práh kontroly. Nový stát `REG-TJ-SU` vykázal v témže roce jedenáct měsíčních uzávěrek s průměrně 3,02 milionu obyvatel. Světová bilance narození, úmrtí a celkové populace sedí. Srovnávací panel zachovává původní země, takže odtržení území ovlivní jejich odchylky. Kontrola rozptylu dále upozorňuje na shodné regionální hodnoty vzdělání v části zemí, místy i zdravotnictví. Tyto ukazatele vyžadují kontrolu místních vstupů.

## Zátěžové běhy

U každého semene porovnáváme šest scénářů se stejným měsícem kontrolního běhu. Kontrola a válka běží 24 měsíců, ostatní 12. Běžné konflikty a události jsou možné i v kontrole. Datum v souboru je první den po uzávěrce. Dovoz i vývoz jsou v běžných USD a reagují zároveň na změnu množství, ceny i kurzu. Zátěžové běhy proběhly před úpravami dlouhodobých parametrů. Ty začínají působit od 25. měsíce. Roční souhrny prvních dvou let zůstaly při poslední úpravě ve všech třech semenech shodné.

- Ropa a paliva dostanou na začátku března cenový násobek 2,5 a 2. Trh následně opět vytváří vlastní ceny.
- Bankovní šok používá březnový odliv vkladů 12 % a selhání úvěrů 5,5 %.
- Celní spor USA a Číny zasahuje elektroniku a stroje sazbou 40 % v obou směrech.
- Březnová blokáda vyřadí všechny přístavy země s největší dosavadní překládkou. Test ověřuje nulovou překládku v dotčených přístavech. Ostatní způsoby dopravy jsou dostupné.
- Cenový impuls 65 % v Argentině se porovnává se skutečnou meziměsíční změnou jejího cenového indexu.
- Válečný scénář začíná v lednu. Rusko, Čína, KLDR, Indie, Brazílie, Írán, Mexiko, Egypt a JAR stojí proti USA, Polsku, Jižní Koreji, Japonsku, Austrálii a Argentině. Další vstupy, odchody a mír řídí hra.

[Všech 252 měsíčních srovnání](effects.csv) vychází z 21 běhů. Všech 324 měsíčních uzávěrek prošlo kontrolou světového součtu dovozu a vývozu. Následující rozpětí uvádí nejmenší a největší změnu ze tří semen vůči příslušné kontrole.

| Zásah | Období | Výsledek |
| --- | --- | --- |
| Ropa a paliva | březen 2000 | Cena ropy vzrostla o 119,33 až 119,59 %. |
| Banky | březen 2000 | Světový reálný HDP klesl o 0,34 až 0,35 %. |
| Banky | prosinec 2000 | Počet zemí s omezenou bankovní likviditou byl o 4 až 5 vyšší. |
| Cla | březen 2000 | Světový výběr průmyslových cel vzrostl o 5,81 až 5,84 %. |
| Přístavy | březen 2000 | V USA byla nulová překládka. Světový dovoz klesl o 1,85 až 2,22 %. |
| Ceny | březen 2000 | Meziměsíční inflace v Argentině vzrostla o 59,70 až 59,72 p. b. |
| Světová válka | prosinec 2000 | Světový reálný HDP klesl o 9,65 až 9,89 %, dovoz o 25,48 až 26,56 %. |
| Světová válka | prosinec 2001 | HDP zaostal o 4,89 až 5,80 %, dovoz o 12,25 až 13,56 %, rezervy o 12,11 až 12,36 %. |

Počet zemí zapojených do kterékoliv války ve scénáři světové války klesl z 11 až 14 v patnáctém měsíci na 0 až 2 v šestnáctém. Dvouletý výsledek tedy zahrnuje i obnovu po bojích. Záznam měří země a souhrnnou mobilizaci. Příčinu každého jednotlivého odchodu z něj nelze určit.

V souboru `effects.csv` značí přípona `Pct` procentní rozdíl vůči kontrole, `Delta` prostý rozdíl. Inflace, příděly, konverze a bankovní napětí jsou podíly. Pro procentní body vynásobte jejich rozdíly stem. Konverze a příděly používají maximum mezi zeměmi, bankovní napětí průměr. `warsDelta` měří rozdíl v počtu zemí zapojených do války, `lossesDelta` rozdíl v počtu hlášení nedostupné dopravy. Inflaci srovnáváme pouze ve scénáři cenového šoku.

## Zopakování

Z kořene repozitáře s nainstalovaným .NET 11 a Pythonem 3 spusťte následující příkazy. Výstupy patří mimo zdrojové soubory.

```bash
set -euo pipefail
out=$(mktemp -d)
dotnet build src/WorldSim.Cli -c Release
cli=src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll
for seed in 42 2000 2026; do
  dotnet "$cli" audit-all data/scenarios/00-world.json 9497 "$seed" --calibration free \
    | gzip -1 > "$out/$seed.json.gz"
  for case in control oil bank tariffs port prices world; do
    dotnet "$cli" economic-stress data/scenarios/00-world.json "$case" "$seed" \
      > "$out/$seed-$case.jsonl"
  done
done
python3 scripts/world-autonomy-report.py --reports "$out"/*.json.gz --out "$out/report"
python3 scripts/economic-stress.py "$out"
python3 scripts/test-economic-stress.py
```

[Mechaniky a omezení modelu](../../ECONOMIC-LINKS.md)
