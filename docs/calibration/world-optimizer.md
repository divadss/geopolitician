# Kalibrace World 2000

[Současný registr a společný audit](world-domains.md) propojují 39 parametrů s měřením celého světa.

[Kalibrace růstu HDP, těžby a výroby elektřiny](world-growth-energy.md) porovnává 12 variant a přidává tři volitelné parametry pro další měření.

[Optimalizace původních 36 parametrů](world-optimizer-36.md) porovnává 76 variant podle 31 historických ukazatelů a uvádí výsledky kontrolních let 2018–2025 po zemích.

[Výsledky původní optimalizace 12 ekonomických parametrů](world-optimizer-full.md) zahrnují porovnání 28 variant a samostatnou kontrolu za roky 2018–2025.

Ve hře používá každá země údaje dostupné při poslední měsíční uzávěrce. Historické odchylky vyhodnocuje samostatný nástroj. Spuštěná hra nikdy nenačítá jeho výsledky. Starší uložené hry bez odvětvových pozic je sestaví při příští uzávěrce. Po skončení dostupných historických řad pokračuje stejný výpočet.

## Ekonomika v měsíčním kroku

[Odvětvové účty](../../src/WorldSim.Simulation/EnterpriseEconomy.cs) rozdělují regionální součty mezi 15 odvětví. [Výrobní vazby](../../src/WorldSim.Simulation/SectorNetwork.cs) se aktualizují při [uzávěrce národních plánů](../../src/WorldSim.Simulation/WorldEngine.Planning.cs). Jejich vliv na objednávky, zaměstnance a výkon začíná až v dalším měsíci.

| Bod | Co se počítá | Vazba na ostatní účty |
| --- | --- | --- |
| 1 | Zemědělství, průmysl, suroviny, služby, technologie a finance tvoří proměnlivý profil. Váha vychází ze 70 % z podílu na kladné přidané hodnotě a ze 30 % z podílu na pracovnících. | Složky se sčítají na jednu. Výchozí zařazení pro porovnávání zemí zůstává stejné i po industrializaci. |
| 2 | Matice přímých vstupů propojuje šest skupin uživatelů se šesti skupinami dodavatelů. Potřeby se mění s objednávkami odběratelů. | Domácí pokrytí závisí na výkonu dodavatelů vzhledem k poptávce. Dovážená část využívá pokrytí dodaných meziproduktů. Potraviny a paliva se dál vypořádávají zvlášť. |
| 3 | Starší zařízení odvětví se opotřebuje rychleji v elektronice a IT, pomaleji v těžbě a zemědělství. | Zbylý kapitál se při ztrátě poměrně zkrátí. Nově dostupná kapacita se rozděluje podle skladby investic nebo přidané hodnoty. Součet vždy respektuje regionální stav po odpisu, škodách a instalaci. |
| 4 | Krátkodobý obchodní úvěr má počáteční zůstatek, čerpání, splátku a konečný stav. | Je vyčleněn ze stávajícího financování schodku. Splátka se promítá do devizové poptávky. Čistý tok je součástí finančního účtu. Při rozkladu se odečte od zbývajícího portfolia, takže se nevykáže dvakrát. |
| 5 | Cobbova–Douglasova funkce s odvětvovou vahou kapitálu 0,24–0,67 vyjadřuje relativní potenciál ze skladby kapitálu a práce. | Do produktivity vstupuje omezená úrovňová změna. Celkový růst kapitálu a práce zůstává v dosavadní produkční funkci. |
| 6 | Dovozní náročnost reaguje na strukturu odvětví, objednávky a dostupnost domácích vstupů. | Upravuje poptávku v ostatním obchodu před kontrolou financování. Závazné projekty mají vlastní objem. |
| 7 | Exportní nabídku ovlivňuje relativní potenciál, dostupnost vstupů, vzdělání, technologické a finanční služby. | Nabídka nadále soutěží cenou, kurzem, obchodními vztahy a přístupem na trh. Tržba vzniká po uskutečnění obchodu. |
| 8 | Slabé vytížení, struktura zemědělství a finanční tíseň zvyšují tlak na neformální zaměstnání. Vzdělání ho tlumí. | Dosavadní výpočet neformální práce a výběru daní přebírá tento vliv společně. Nedochází k přičtení dalších pracovníků. |
| 9 | Potenciál a využití kapacity se sledují zvlášť. Vytížení reaguje na objednávky a výpadky dodávek. | Dočasná recese sama o sobě neodepíše zařízení. |
| 10 | Nábor reaguje na vytížení, poptávku, produktivitu a nedostatek meziproduktů. | Po přesunech se váhy přepočtou na skutečný počet pracovních míst a odpracovaných hodin. |
| 11 | Podniky ukládají část kladného zisku v místních stálých cenách do výše 35 % měsíční přidané hodnoty. | Při ztrátě použijí nejvýše starou zásobu. Ta sníží tlak na uzavírání firem. Jde o vnitřní rozdělení zisku bez nové tržby, měnové emise nebo druhého vkladu v bance. |
| 12 | Profil, obchodní reakce a tlak na neformální práci se blíží cíli po částech. | Výchozí doba přizpůsobení je 18 měsíců. Vytížení reaguje čtyřikrát rychleji. |

Vstupy vycházejí ze stávajících [průmyslových účtů](../../data/catalogs/industrial-accounts-2000.json), [venkovských profilů](../../data/catalogs/rural-2000.json), [údajů o samostatné výdělečné činnosti](../../data/catalogs/livelihoods-2000.json) a regionálních účtů. Matice vstupů je společný modelový odhad přímé spotřeby. Komplementární dodávky a výrobní receptury zůstávají v dosavadním fyzickém trhu. Parametry odezvy, rychlost odpisů podle odvětví, váhy výrobní funkce i délka splácení jsou předpoklady simulace. Soukromý úvěr se vede souhrnně za zemi bez dvoustranných splátkových kalendářů.

## Spuštění

Z kořene repozitáře sestavte CLI a vypište [registr parametrů](../../src/WorldSim.Simulation/CalibrationParameters.cs). Každý parametr má minimum, maximum a výchozí hodnotu. Neznámé nebo opakované názvy a hodnoty mimo interval CLI odmítne.

```bash
dotnet build src/WorldSim.Cli -c Release
dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll calibration-parameters
python scripts/world-optimizer.py --out .local/tuning-01 --parameters ImportResponse ExportResponse CreditShare --trials 4 --seeds 2000 42 --jobs 2
```

Každý experiment používá novou výstupní složku. Výchozí rozdělení zahrnuje roky 2000–2017 pro hledání a 2018–2025 pro ověření. Při dvou bězích každé varianty zahrnuje uvedený příklad 20 trénovacích simulací změněných parametrů, dva základní běhy a závěrečné porovnání. Velikost běhu lze ovlivnit pomocí `--start`, `--split` a `--end`. Malá kontrola průchodu celým nástrojem může vypadat takto.

```bash
python scripts/world-optimizer.py --out .local/smoke-01 --start 2001 --split 2001 --end 2002 --parameters ImportResponse --trials 1
```

Upravované koeficienty se uplatní od ledna roku `--start`. Do té doby používají všechny varianty společný výchozí průběh. Pokud zkoumáte změnu účinnou od začátku hry, ponechte rok 2000. Volbou `--parameters all` zahrnete všech 39 registrovaných parametrů. U parametrů s výchozí hodnotou na dolní mezi se zkouší pouze zvýšení. Starší konstanty jiných subsystémů zůstávají mimo tento registr.

Při opakovaném měření lze zpracovat uložené audity bez nového běhu. Pro srovnání potřebujete stejné období, původní země, skupiny, režim a sadu generátorů událostí včetně hodnoty 2000.

```bash
python scripts/world-optimizer.py --before "$before"/{2000,42}/audit.json --reports "$after"/{2000,42}/audit.json --out .local/review-01
python scripts/world_metrics.py --reports "$after"/{2000,42}/audit.json --out .local/drivers
```

## Hledání parametrů a rozhodování

| Body | Postup | Výsledek |
| --- | --- | --- |
| 13–14 | Registr poskytuje hodnoty běžící sestavy. Analýza citlivosti mění vždy jeden parametr o desetinu povoleného rozsahu nahoru i dolů až po hranici. | `registry.json`, `sensitivity.csv` s rozdílem a směrnicí pro každý ukazatel |
| 15–16 | Následují společné kombinace parametrů z trojúhelníkového rozdělení s vrcholem ve výchozí hodnotě. Náhodnost volby parametrů řídí `--seed`, odděleně od událostí ve hře. | `trials.csv` uvádí všechny varianty, `frontier.csv` vyhovující možnosti, které žádná jiná vyhovující možnost nepřekonala bez zhoršení jiného ukazatele. |
| 17 | Měsíční účetní rozklad sleduje ztráty mezi objednáním, financováním, devizovým omezením, párováním a dodáním. Vedle toho kontroluje čisté finanční toky a rozklad změny výkonu na zaměstnanost a produktivitu. | `drivers.csv` s údaji o jednotlivých zemích včetně vývoje obyvatelstva, domácností, kurzů, energetiky, bezpečnosti a politiky |
| 18–19 | Stejná varianta se ověří alespoň ve dvou samostatných bězích. Pro každou zemi hledáme odchylku stejného směru s mediánem přes jednu jednotku skóre alespoň za tři pozorované roky v každém běhu. Skupiny využívají dosavadní pravidla [víceběhového auditu](world-ensemble.md). | `country-bias.csv`, `persistent-bias.csv`, `peer-errors.csv`, `extremes.csv` |
| 20 | Parametry se uloží před spuštěním kontrolních roků. Pozdější neúspěch nevede k výběru další varianty z téhož experimentu. | `proposed.json` obsahuje testovanou variantu, `accepted.json` vzniká pouze při splnění všech podmínek. |
| 21 | Povinné jsou původní limity World 2000 a shodné reference. U žádného ze sledovaných ukazatelů nesmí v žádném období vzrůst skóre přes toleranci. | `objectives.csv`, `countries-ranked.csv`, `paired-errors.csv`. Volba `--fail-on-regression` vrátí při překročení limitu chybu procesu. |
| 22–23 | Každá posloupnost událostí má svůj mezistav k 1. lednu. Samostatné procesy mohou běžet souběžně. `--jobs` omezuje počet procesů, `DOTNET_PROCESSOR_COUNT` počet procesorů dostupných jednomu běhu. | `close.gz`, audit a protokol v adresářích s číslem běhu |
| 24 | Přehled obou období obsahuje největší zhoršení, soustavné odchylky a hlavní omezení dodávek. | `report.md`, `decision.json`, `run.json` |

### Jak číst skóre

[Výpočet](../../scripts/world_metrics.py) pracuje s chybou každé dostupné dvojice země a roku. Pro každý ukazatel a běh sčítá 65 % mediánu absolutní chyby, 25 % jejího 90. percentilu a 10 % absolutní hodnoty mediánu podepsané chyby. Výsledek vydělí pevnou stupnicí daného ukazatele. Ta odlišuje procentní body od procent a zabraňuje tomu, aby chyba rezerv ovládla celkové hodnocení. Každý rok a běh s dostupnými daty mají stejnou váhu. Chybějící údaje nejsou nuly. Nižší hodnota je lepší.

Vítězí nejnižší průměr skóre z přípustných změn. Pokud žádná nevyhoví, vyhodnotí se nejlepší odmítnutá změna pouze pro diagnostiku. Pro přijetí musí průměr klesnout v obou obdobích a projít všemi limity. Výchozí tolerance jednotlivého ukazatele je 3 % z větší hodnoty mezi původním skóre a 0,1. Hodnoty stupnic, tolerance a váhy jsou návrhové volby. Nástroj nevkládá výsledky do zdrojového kódu.

Částky v rozkladu objednávek jsou v milionech běžných USD a pokrývají pouze ostatní obchod. Výpadek při párování může znamenat nedostatek nabídky i nesoulad obchodních vazeb. Položka `accessGap` zahrnuje také omezení plateb a přístup na trh. Změny zaměstnanosti a produktivity jsou součty měsíčních příspěvků, které se sčítají na součet měsíčních změn výkonu. Roční růst se počítá z ročních úrovní. Další souběžné jevy v přehledu poskytují vodítka. Příčinu odchylky od historického vývoje je třeba ověřit samostatným pokusem.

### Obnovení běhu

```bash
cli=src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll
world=data/scenarios/00-world.json
mkdir -p .local/checkpoints
dotnet "$cli" audit-all "$world" 366 2000 --checkpoint .local/checkpoints/2001.gz > .local/checkpoints/first.json
dotnet "$cli" audit-all "$world" 731 2000 --resume .local/checkpoints/2001.gz --from-year 2001 --parameters .local/smoke-01/proposed.json > .local/checkpoints/result.json
```

Délka se vždy počítá od začátku scénáře. [Mezistav](../../src/WorldSim.Cli/AuditCheckpoint.cs) obsahuje svět, dřívější vzorky, počitadla kontrol a dvouletou historii potřebnou pro výpočet růstu. Obnova kontroluje verzi sestavy, scénář, počáteční hodnotu generátoru, režim a parametry použité před uložením. Přepínače fungují pro celé roky příkazu `audit-all` ve World 2000 bez výstupu `--food-report`. Používejte mezistavy z vlastních ověřených běhů.

## Ověření implementace

Porovnání vychází z [předchozího měření](world-imports-liquidity.md). Pro obě nové varianty jsme uzavřeli roky 2000–2025 dvakrát s počátečními hodnotami 2000 a 42. Soubor [výsledků všech 13 ukazatelů](world-optimizer-comparison.csv) uvádí skóre i změny. Tato dvě nastavení představují vývojové porovnání. Historické období se už používalo při dřívějších kalibracích a při úvahách o druhém nastavení jsme znali výsledky první varianty. Pro obě období proto jde o zpětné měření.

| Varianta | Reakce dovozu | Reakce vývozu | Podíl krátkodobého úvěru | Skóre 2000–2017 | Skóre 2018–2025 |
| --- | ---: | ---: | ---: | ---: | ---: |
| Před rozšířením | — | — | — | 1,098188 | 1,867149 |
| A | 0,14 | 0,12 | 0,12 | 1,102010 | 1,865025 |
| B | 0,20 | 0,065 | 0,035 | 1,101384 | 1,866216 |

Obě varianty prošly stejnými historickými limity. V každém z běhů 2000 se kontrolovalo 1 790 chyb jednotlivých zemí pro rok 2004 a 258 souhrnných odchylek do roku 2025. Ve čtyřech dlouhých bězích se všemi 198 původními zeměmi proběhlo 1 248 měsíčních uzávěrek bez porušení účetních kontrol. Obě varianty zlepšily kontrolní období a mírně zhoršily období do roku 2017. Žádná proto nesplnila přísnější podmínku pro schválení změny parametrů v obou obdobích.

Výchozím nastavením nových mechanismů zůstává A. Změnu na B jsme nepřevzali, protože proti A ve druhém období celkové skóre stouplo. U dovozu se přitom B dařilo lépe. Průměr ročních mediánů absolutní chyby dovozu za roky 2001–2025 byl před rozšířením 28,65 %, s A vyšel 28,71 % a s B 28,44 %. U rezerv byly stejné výsledky 51,96 %, 52,65 % a 52,38 %. U produktivity vyšly hodnoty 12,97 %, 12,94 % a 13,06 %. Tyto tři ukazatele používají jednodušší metriku než celkové skóre.

V nastavení A jsme u zbývajícího obchodu po oddělení samostatně vypořádávaných trhů sledovali 10 296 ročních záznamů zemí. Z celkové hodnoty objednávek bylo dodáno 93,57 %. Při financování odpadlo 3,49 %, při devizovém omezení 0,38 %, při párování 2,54 % a při vypořádání 0,02 %. Podíly jsou vážené hodnotou objednávek v běžných USD. Nevyjadřují příčinu rozdílu proti historickému objemu obchodu.

### Ověření nástroje na krátkém experimentu

V samostatném pokusu s výchozím nastavením A jsme uložili svět k 1. lednu 2001. Pro rok 2001 jsme porovnali tři změny parametru `ImportResponse` na dvou posloupnostech událostí. Před vyhodnocením výsledků za rok 2002 si nástroj vybral hodnotu 0,20. Skóre v roce 2001 kleslo z 0,462440 na 0,462373 a v roce 2002 z 0,593303 na 0,593138. Takto malý posun za dva roky sám o sobě nestačí ke změně základního nastavení. Krátký experiment ověřil celý postup včetně vyhodnocení dříve odloženého roku. Následoval [samostatný běh se všemi parametry](world-optimizer-full.md).

Při opětovném načtení mezistavu se do konce roku 2001 shodovaly všechny vzorky obou výchozích běhů se souvislou simulací. Obnovení s jinou počáteční hodnotou generátoru správně selhalo. Znovuvyhodnocení uložených experimentů dalo totožné tabulky citlivosti, pořadí a rozhodnutí.
