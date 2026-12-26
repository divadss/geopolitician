# Výpočty SIMD a výkon při rozsáhlém konfliktu

## Jak měření zopakovat

Příkazy se spouštějí z kořene repozitáře s .NET 11. Při porovnávání verzí zachovejte stejný počet logických procesorů i jejich dostupnost. Výchozí svět používá stejný denní krok na serveru i v CLI.

```bash
dotnet build WorldSim.slnx -c Release
dotnet test --project tests/WorldSim.Tests -c Release --no-build --filter 'FullyQualifiedName~SimdTests|FullyQualifiedName~FormationTravelTests|FullyQualifiedName~OperationPlanner'
dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll benchmark-simd data/scenarios/00-world.json 31
python3 scripts/check-simd.py .local/cpu-before --seed 42
python3 scripts/check-simd.py .local/cpu-after --seed 42 --baseline .local/cpu-before
```

Každý výstupní adresář musí být nový. Rychlá varianta používá `--cases control:31 world:15 global:3`. Volba `--full-scalar` přidá běh s vypnutými hardwarovými instrukcemi .NET. Přepínač AVX má význam na x86. Zkouška s jinou šířkou vektoru na jednom stroji sama nepotvrzuje shodu mezi odlišnými implementacemi matematických funkcí na různých platformách.

## Co se změnilo

| Body | Implementace a hranice sdílení |
|---|---|
| 18–25 | `NumericBatch` vybírá podle dostupného hardwaru smyčku, `Vector<double>` nebo `TensorPrimitives`. Režim se přenáší do paralelních úloh konkrétní simulace. `WORLDSIM_SCALAR=1` vypíná nové dávkové výpočty a SIMD potravin i voleb. Testy kontrolují bity, konce polí a práci na místě. CLI měří jednotlivé výpočty a celý svět. Skript porovnává otisk stavu, sled dnů a uzávěrek a při zadání výchozího měření také výkon s výchozí tolerancí 20 %. |
| 26–32, 43 | Dopravní graf CSR má číselné indexy v pořadí identifikátorů. Uchovává každé souběžné spojení i samostatné seřazené sousedy pro pochod. Dijkstra a časové A* recyklují fronty a pracovní paměť po jednotlivých vláknech. Min-cost flow uvolní odkazy na hrany. D* Lite opakovaně využívá pole vzdáleností pro stejný cíl a mobilitu v rámci jednoho plánu. Rezervace končí čtrnáctým dnem. Změny prvního dne opravují jen dotčená pole, časové hledání dál vidí celý horizont. |
| 33–37 | Časy plaveb a letů závisejí na mapě, původu, cíli a druhu přepravy. Výběr přístavů a letišť sdílí dávkově vypočtené volné kapacity do dalšího nakládání. Index záloh, oddílů a misí se upravuje při dělení jednotek. Při ověřování uložených koridorů se sdílejí výsledky kontrol přístupu i zdržení pro aktuální žádost, včetně původně zamítnutých cest. |
| 1–4, 38–42 | Dávková geometrie zachovává goniometrii a pořadí součinů. Šířkové pásy vyřazují nedosažitelná pevná letiště, přesná vzdálenost rozhoduje i na datové hranici. Plavidla v pohybu mají vlastní souřadnice. Výběr oddílů, kapacity tras, dostupnost letadel a zaměření využívají souvislá pole. Pozorovatelé sdílejí pouze fakta o cíli. Spolehlivost a náhodné pokusy zůstávají individuální. Postupný výpočet klíče zachovává původní znaky i oddělovače. Součty připravené techniky respektují zemi, bojiště a příchod zásilek. |
| 5–17 | Obchod zpracovává souvislé řádky objednávek. Převody energie omezují vypůjčené buffery na platné regiony. Samostatná pole pro kapitál, práci, počasí, palebnou sílu a poruchy dovolují dávkové operace. Věkové skupiny, dodávky jídla, volební podpora a sezónní spotřeba zachovávají pořadí sčítání a zaokrouhlování. |
| 44–45 | Nezávislé požadavky front se připravují souběžně od 12 úloh na víceprocesorovém stroji. Výsledky se skládají v původním pořadí před rozdělením transportu. Konfigurace runtime se posuzuje zvlášť od změn algoritmů. |

## Kontrola nastavení runtime

Během ladění proběhl stejný 60denní válečný scénář se semenem 2000 na .NET 11.0.0 pro Linux x64. V každé variantě se spustil nový proces se dvěma logickými procesory. ReadyToRun používá optimalizované sestavení knihoven Core a Simulation přes Microsoft Crossgen2 11.0.0. Čas kroků zahrnuje měsíční uzávěrky. P95 vynechává uzávěrky a první týden.

| Varianta | Včetně startu a otisku | Kroky | Medián dne | P95 dne |
|---|---:|---:|---:|---:|
| Výchozí Dynamic PGO | 53,73 s | 38,18 s | 441 ms | 955 ms |
| `DOTNET_TC_QuickJitForLoops=0` | 55,12 s | 41,72 s | 467 ms | 1 392 ms |
| `DOTNET_TieredPGO=0` | 49,15 s | 34,70 s | 374 ms | 1 408 ms |
| ReadyToRun a Dynamic PGO | 56,55 s | 41,69 s | 514 ms | 1 174 ms |

Všechny čtyři varianty skončily se stejným otiskem `9CB1E090A830DB3945E8C779111B46BB343483B9C9936DF4F78F618AE26AB92A`. Měření zahrnuje jeden průchod každé varianty na sdíleném stroji během vývoje. Rychlejší součet po vypnutí PGO byl spojený s horším P95. Server ponechává výchozí režim. U úzké skupiny často volaných číselných smyček se následně zapnula přímá optimalizace JIT přes `AggressiveOptimization`.

## Co přináší samotné SIMD

V sestavení Release na Linuxu x64 měl `Vector<double>` čtyři prvky. Přímé vektorové smyčky obsluhují krátké řádky, kde volání obecných operátorů při zahřívání zdražovalo výpočet. Pro součin, násobení, dělení, sčítání a odčítání se od 512 prvků používají `TensorPrimitives`. Součin se sčítáním v přesném pořadí zůstává skalární. U obchodních objednávek jediná smyčka také přičte změnu do poptávky.

Mediány 12 dvojic z `benchmark-simd` udávají mikrosekundy na jeden průchod. Oba režimy používají stejné datové struktury. Střídá se pořadí měření. Časy ovlivňovala souběžná práce na stroji.

| Operace | Skalár | Automatická volba |
|---|---:|---:|
| Vzdálenosti | 53,42 | 24,50 |
| Obchodní objednávky | 0,403 | 0,151 |
| Součin po prvcích | 0,142 | 0,148 |
| Uspořádaný skalární součin | 0,173 | 0,180 |
| Sčítání | 0,149 | 0,103 |
| Odčítání | 0,148 | 0,102 |
| Násobení konstantou | 0,526 | 0,143 |
| Dělení konstantou | 0,281 | 0,145 |
| Sčítání přes regiony | 2,006 | 6,123 |
| Výběr pro přesun | 0,547 | 0,163 |
| Dodávky na 33 043 trasách | 74,21 | 23,24 |
| Normalizace 3 470 volebních seznamů | 42,48 | 40,27 |

Sčítání regionů vyšlo v krátkém testu pomalejší. Samostatná kontrola nad 3 470 prvky v osmi sériích po 10 000 průchodech potvrdila vysokou cenu prvních dvou sérií. Ve zbývajících šesti trval jeden průchod přes `TensorPrimitives` 0,63 až 0,95 µs a přes přímou vektorovou smyčku 0,98 až 1,94 µs. Krátká hra se do tohoto režimu nemusí dostat.

V šesti dvojicích celého 31denního světa byl medián 1,944 s skalárně a 1,999 s se SIMD. SIMD vyhrálo čtyřikrát ze šesti, rozdíly mezi jednotlivými běhy byly větší než rozdíl mediánů. Samotné SIMD proto nelze označit za prokázané zrychlení celé hry. Všech šest dvojic i zahřívací dvojice skončily se shodným otiskem `454EDBEF8C82F4F3C51277CB5124EE51905D539B3C6C38F971E296BBC47C6B19`.

## Kontrola výsledků simulace

Výchozí sestavení odpovídá commitu `7e6f93d`, tedy stavu po úpravách ekonomiky a první sadě optimalizací backendu. Obě verze používají World 2000, semeno 42, běžné denní kroky a zapnuté náhodné události. Kontrola nemění již probíhající války. Ve scénáři `world` se přidá koaliční válka a v `global` územní války všech ostatních států proti USA.

Každý den se porovnává datum, počet válek, účastníků, otevřených front, front se střetem, formací, přidělených formací, přesunů a mobilizovaných vojáků. Na konci běhu se porovnává SHA-256 serializovaného stavu se seřazenými klíči slovníků. Všech 281 dní i tři konečné otisky se shodovaly. Samostatný běh `profile` s výchozím semenem po 366 dnech dosáhl v obou verzích otisku `F58AC508357C991FB254025C281D62727047C6FA5C9F3351A6F0A2BDAFD5A978`.

| Scénář | Dní | Ověřený otisk SHA-256 |
|---|---:|---|
| control | 125 | `EE745912AE6B743AB2C34259967D8596D12F410B927A9144255A968E275AB580` |
| world | 125 | `B28DACBCCEBBC5EFC9B320652D078F1EEA8A64B1897BC5FB7A8D433A4CD2A305` |
| global | 31 | `02B5E9047B519280E29FFDBDCE2B5E1DAC3F2F78435502F06132DDB40463B43B` |

Při vývoji prošla i kratší matice 3 scénářů ve 4 režimech na x64. Použila automatickou volbu, skalární výpočet na jednom logickém procesoru, vypnuté AVX a vypnuté hardwarové intrinsics. Běh na fyzickém ARM zatím neproběhl.

## Změna výkonu celé simulace

Každý scénář má vlastní proces se dvěma logickými procesory. Koaliční válka běží souběžně s kontrolou a poté s globálním scénářem, vždy na oddělených jádrech. Profilovací sonda odečítá alokace i mezi vojenskými fázemi. Celkový čas je součet kroků včetně prvního týdne a uzávěrek. Denní medián, P95 a medián přidělené paměti vynechávají první týden a uzávěrky. Uzávěrka je průměr, RSS je nejvyšší pozorovaná rezidentní paměť po kroku. Šipka vede od výchozí verze k upravené.

| Scénář | Celkem v s | Změna | Medián dne v ms | P95 dne v ms | Uzávěrka v s | Alokace v MB/den | RSS v MiB |
|---|---:|---:|---:|---:|---:|---:|---:|
| control | 18,11 → 18,68 | +3,2 % | 47,54 → 49,39 | 83,91 → 80,82 | 2,51 → 2,61 | 8,26 → 8,15 | 493,99 → 480,43 |
| world | 147,59 → 109,98 | -25,5 % | 980,03 → 759,51 | 2559,63 → 1516,08 | 4,03 → 3,21 | 210,96 → 176,70 | 761,96 → 731,08 |
| global | 29,33 → 24,90 | -15,1 % | 523,94 → 526,19 | 725,67 → 643,57 | 4,40 → 4,13 | 158,84 → 147,85 | 499,41 → 481,30 |

Ve scénáři `world` se čas přesunů snížil z 91,05 na 60,96 s a alokace této fáze z 14,73 na 10,37 GB za 125 dní. V `global` klesly alokace fáze rozdělování sil z 502 na 172 MB za 31 dní. Medián dne zde zůstal prakticky stejný. U kontroly se celkový čas mírně zhoršil, přestože P95 a alokace klesly.

Tabulka ukazuje jeden průchod každé verze při oddělení od serverových testů. Přínos v konkrétní hře záleží na počtu vojáků v pohybu, rozsahu front a zatížení hostitele. Při dalším ověřování se souběžnými úlohami včetně serveru trvaly stejné tři scénáře po úpravách 19,98 s, 156,91 s a 24,14 s. Toto měření slouží ke kontrole shody výsledků a ukazuje citlivost na sdílení CPU. U finálního sestavení se znovu ověřily i otisky všech tří krátkých scénářů proti čtyřem dříve zaznamenaným režimům CPU.

## Odezva při 20 hráčích

Dva lokální servery běžely souběžně na oddělených dvojicích logických procesorů. Každý sdílel svou dvojici s klienty a používal vlastní dočasnou databázi, semeno 2000 a 20 různých otevřených zemí. První měsíc sloužil k rozehrání. U pěti po sobě jdoucích denních kroků uvádíme medián z pěti hodnot P95. Samostatně měříme HTTP požadavek na změněný pohled a čas od příkazu do stažení aktualizace. Poslední příkaz posunul svět od 6. února do 1. března včetně měsíční uzávěrky. Tento jediný vzorek je zvlášť.

| Scénář | Denní HTTP P95 v ms | Od denního příkazu po P95 v ms | Od příkazu do uzávěrky po P95 v ms |
|---|---:|---:|---:|
| control | 386 → 283 | 471 → 373 | 5 389 → 5 438 |
| world | 169 → 281 | 1 199 → 1 374 | 19 216 → 18 389 |
| world po prohození CPU | 195 → 138 | 1 040 → 1 022 | 19 551 → 18 060 |

U války se směr rozdílu denních odezev při prohození CPU obrátil. Medián všech deseti denních P95 od příkazu přesto vzrostl z 1 093,5 na 1 182,5 ms (+8,1 %). U samotného HTTP vzrostl ze 182 na 228,5 ms. Toto zhoršení zůstává otevřené. Krátká měření na sdíleném stroji nestačí k určení příčiny. V obou válečných bězích se zkrátil posun do uzávěrky. Servery doručily všem 20 klientům po každém kroku právě jednu aktualizaci bez chyb. Při dalším ladění má smysl měřit samostatně dlouhodobou odezvu tvorby pohledů a pauzy GC na vyhrazeném stroji.
