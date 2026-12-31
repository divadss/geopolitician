# Ověření náboženského složení ve World 2000

## Postup

Oba běhy používají běžný denní krok `WorldEngine.Advance` včetně událostí, migrace, ekonomiky, politiky, válek a změn hranic. Každý začíná 1. ledna 2000 se 198 státy a 3 470 regiony. Každý měsíc se u všech států i regionů kontroluje součet 27 podílů s tolerancí 10⁻⁸, nezápornost, konečnost a rozsah indexů. Nástroj při porušení podmínek skončí s chybou.

Zdrojem je Maoz a Henderson, [World Religion Project 1.1](https://correlatesofwar.org/data-sets/world-religion-data/). Pro výchozí podíly jsou rozhodující národní součty v již sestaveném katalogu World 2000. Skript je rozdělí do podrobnějších směrů a spočítá předchozí trend 1990 až 2000. Pozdější řady se zapisují výhradně do samostatného souboru pro vyhodnocení. Skript se spouští z kořene repozitáře.

```bash
mkdir -p .local/faith
curl -fL https://correlatesofwar.org/wp-content/uploads/WRP_national.csv -o .local/faith/WRP_national.csv
node scripts/prepare-faith.mjs .local/faith/WRP_national.csv .local/faith/observations.csv
dotnet build src/WorldSim.Cli -c Release
for seed in 193 827
do
  dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll faith-audit data/scenarios/00-world.json "$seed" 120 > ".local/faith/run-$seed.csv"
done
python3 scripts/faith-validation.py .local/faith/observations.csv .local/faith/run-{193,827}.csv
```

## Historické srovnání

V každém roce porovnáváme podíl obyvatel bez vyznání ve 191 státech s dostupným výchozím a následným pozorováním. Odpověď bez vyznání se počítá odděleně od nezjištěné odpovědi. Každá země má stejnou váhu. Chyby jsou v procentních bodech. Statické srovnání po celou dobu zachovává podíl z roku 2000.

Původní varianta po pěti letech vykázala průměrnou absolutní chybu 1,1788 a 1,1779 bodu. V obou případech se výsledek proti statickému srovnání zhoršil. Úprava posílila vliv vývoje před začátkem hry a ztlumila dlouhodobý vliv krátkodobých výkyvů. Směr pohybu je obousměrný a historie postupně ztrácí váhu. Rok 2005 sloužil k ladění. Rok 2010 kontroluje delší horizont.

| Rok | Semeno | Statická chyba | Průměrná absolutní chyba | Medián absolutní chyby | Průměrná odchylka se znaménkem |
|---|---:|---:|---:|---:|---:|
| 2005 | 193 | 1,1601 | 1,1547 | 0,3625 | −0,3626 |
| 2005 | 827 | 1,1601 | 1,1548 | 0,3682 | −0,3642 |
| 2010 | 193 | 2,2069 | 2,1710 | 0,7354 | −0,8866 |
| 2010 | 827 | 2,2069 | 2,1715 | 0,7330 | −0,8916 |

V roce 2010 je proti statickému stavu chyba menší přibližně o 1,6 %. Model v průměru podhodnocuje podíl lidí bez vyznání o 0,89 bodu. Volba semene má na tento závěr malý vliv. Dva běhy nestačí k určení pravděpodobnosti vzácných událostí.

| Největší rozdíly v roce 2010 | Semeno 193 | Semeno 827 |
|---|---:|---:|
| Lotyšsko | +24,83 | +24,80 |
| Mongolsko | −21,08 | −21,15 |
| Kazachstán | +16,49 | +16,65 |
| Česko | −15,49 | −15,49 |
| Estonsko | −14,21 | −14,18 |

Jde o simulovanou hodnotu po odečtení pozorování. Například v Česku vzrostl podíl v pozorováních z 59,03 % na 75,75 %, zatímco oba běhy dosáhly přibližně 60,26 %. Plynulý mezigenerační vývoj s omezením ročního přestupu takový skok sám nevytvoří. V Mongolsku se mezi obdobími obrátil směr změny. Pro další kalibraci je potřeba oddělit skutečnou změnu příslušnosti od rozdílů mezi šetřeními a kategoriemi odpovědí. Do simulace nebyly přidány budoucí cíle ani korekce podle jména státu.

## Kontroly plné simulace

Oba běhy prošly všemi 121 měsíčními kontrolami včetně výchozího stavu. Na konci zůstalo v každém světě 3 470 regionů. Podíly obyvatel nově vzniklých států prošly stejnou kontrolou jako u původních zemí.

| Stav či součet za deset let | Semeno 193 | Semeno 827 |
|---|---:|---:|
| Počet záznamů států v lednu 2010 | 205 | 203 |
| Přesuny osob v důsledku náboženského pronásledování | 39 395 | 43 032 |
| Protesty | 12 | 14 |
| Diplomatické incidenty kvůli právům menšin | 113 | 95 |
| Incidenty kvůli přístupu k posvátným místům | 0 | 0 |
| Výplaty pomoci komunitám | 9 | 2 |
| Zaznamenaná zprostředkování rozhovorů | 3 | 1 |

Přesuny měří realizované toky. Opakované stěhování jedné osoby může vstoupit do součtu vícekrát. Incidenty počítáme podle zveřejněných událostí v den vzniku. Samostatný test v Paňdžábu a Nadžafu ověřuje, že při sporné správě a vysokém napětí je incident možný. Při stejném náhodném výběru je po snížení napětí nebo obnovení uznané správy vyloučen. Žádný spor se v běžné simulaci nespouští podle historického data.

Srovnatelné národní řady měří příslušnost. U praxe, státních zásahů, azylu, grantů a společenského napětí se ověřují rozsahy, vazby na podmínky, rozpočtové účtování a chování při změně politiky. Nejde o historické ověření četnosti každé události. Regionální váhy, právní klasifikaci a výběr míst popisuje [dokumentace modelu](../FAITH.md).
