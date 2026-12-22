# Celková kalibrace World 2000

Základem je stav po [opravách auditu](../OPRAVY-AUDITU-HRY.md) a kontrole formátování. Porovnání zahrnuje všech 198 výchozích zemí a území a 3 470 regionů. Výsledky pocházejí z nových her od ledna 2000. Již vypočtené měsíce uložených her se nemění.

**Hlavní výsledek.** V letech 2000–2004 klesl počet zemí s chybou růstu reálného HDP přes 15 procentních bodů ze 44 na 37. V následujícím pětiletém období klesl z 59 na 44. V prvním období se odhad přiblížil historii například v Angole, USA, Číně a na Fidži. Česko a Rusko naopak rostly příliš rychle.

Ve volném režimu se zpřesnil populační přírůstek, ale mírně vzrostla chyba růstu HDP. V roce 2024 byl medián relativní chyby HDP jednotlivých zemí nižší, zatímco součet za svět historii převyšoval o 4,10 %. V součtu mají velké ekonomiky větší váhu. Jediný dlouhý běh také nezachycuje celou variabilitu náhodných událostí.

## Shoda s historií

V tabulce je průměrná a mediánová absolutní chyba kumulativního růstu v procentních bodech. Každá země má stejnou váhu. Při dvou semenech se nejdřív zprůměruje růst dané země. Jako velkou odchylku počítáme více než 2 body u populace a 15 bodů u HDP. Sloupce s počty zemí používají stejné meze v obou verzích.

| Ukazatel | Období | Režim | Zemí | Průměr před | Průměr po | Medián před | Medián po | Velké před | Velké po |
| --- | --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Populace | 2000–04 | Historie | 192 | 0,321 | 0,317 | 0,054 | 0,048 | 9 | 9 |
| Reálný HDP | 2000–04 | Historie | 187 | 11,102 | 10,471 | 7,573 | 6,799 | 44 | 37 |
| Populace | 2000–04 | Volný | 192 | 1,730 | 1,396 | 0,788 | 0,612 | 45 | 37 |
| Reálný HDP | 2000–04 | Volný | 187 | 11,273 | 11,437 | 7,679 | 8,247 | 42 | 42 |
| Reálný HDP | 2005–09 | Historie | 187 | 13,324 | 11,404 | 9,807 | 8,797 | 59 | 44 |

Historický režim pro období 2000–2004 používá semena 2000 a 2026. Volný vývoj se semenem 2000 po prvním roce vynechá roční řady porodnosti, úmrtnosti, migrace a inflace. Ostatní datované vstupy zůstávají. Období 2005–2009 je další úsek běhu se semenem 2000 s novým základem v roce 2005. [Srovnávací data WDI](global-observations.csv) se při kalibraci nezměnila.

### Rozdíly mezi zeměmi

V [tabulce všech výchozích zemí](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/srovnani-zemi.csv) a v následujícím výběru jsou odchylky se znaménkem. Kladné číslo znamená vyšší růst v simulaci. Počáteční a konečné roky mají u populace poloviční váhu. U HDP se porovnávají roční součty reálné produkce. Územní změny v libovolném z běhů vyřadí danou zemi v obou verzích. Prázdné srovnání označuje změnu hranic nebo chybějící údaje.

| Země | Populace před | Populace po | HDP před | HDP po |
| --- | ---: | ---: | ---: | ---: |
| Česko | +0,81 | +0,81 | −9,18 | +17,60 |
| Etiopie | −0,03 | −0,03 | +1,53 | −7,58 |
| Nigérie | 0,00 | 0,00 | −0,79 | +4,09 |
| Angola | −0,16 | −0,04 | −21,96 | −4,64 |
| Fidži | +0,09 | +0,08 | −2,69 | −1,57 |
| USA | +0,20 | +0,20 | −8,53 | +2,06 |
| Čína | −0,10 | −0,10 | −1,47 | −0,64 |
| Rusko | +0,62 | +0,62 | −5,95 | +25,34 |
| Indie | 0,00 | 0,00 | +3,51 | +10,12 |
| Brazílie | +0,01 | +0,01 | −10,70 | +0,61 |
| Filipíny | +0,05 | +0,05 | +5,07 | +9,22 |

Největší odchylky reálného HDP v letech 2000–2004 vykazují Rovníková Guinea (−126,92 p. b.), Čad (−62,99 p. b.), Myanmar (−54,64 p. b.), Bhútán (−43,32 p. b.), Moldavsko (−42,83 p. b.). Rychlé změny těžby, poválečná obnova a politické zvraty se nemusejí odehrát jako v historii.

## Dlouhý běh 2000–2024

Semeno 2031 nebylo použito pro pětileté ladění. Pro svět hodnotíme střední stav populace a reálný HDP se základnou 100 v roce 2000. U zemí uvádíme medián absolutní relativní chyby výsledného indexu. Překryv části historických vstupů s porovnávaným obdobím omezuje vypovídací hodnotu pro předpovědi.

| Ukazatel | Před | Po |
| --- | ---: | ---: |
| Odchylka světové populace v roce 2024 (%) | 1,273 | 1,141 |
| Odchylka světového HDP v roce 2024 (%) | −2,918 | 4,100 |
| Odchylka objemu vybraných průmyslových vstupů v roce 2024 (%) | −8,379 | −2,729 |
| Průměrná absolutní chyba světového HDP za 25 let (%) | 2,067 | 3,766 |
| Průměrná absolutní chyba průmyslových vstupů za 25 let (%) | 12,583 | 12,677 |
| Průměrná absolutní chyba populace světa za 25 let (%) | 0,726 | 0,577 |
| Průměrná absolutní chyba porodnosti (‰) | 0,687 | 0,649 |
| Průměrná absolutní chyba úmrtnosti (‰) | 0,489 | 0,445 |
| Průměrná absolutní chyba urbanizace (p. b.) | 0,516 | 0,486 |
| Populace podle zemí, medián absolutní relativní chyby v % (191 zemí) | 6,27 | 6,01 |
| HDP podle zemí, medián absolutní relativní chyby v % (181 zemí) | 30,66 | 24,14 |

Největší odchylka světového HDP v upraveném běhu nastala v roce 2020 (+11,09 %). Historickou referenci průmyslových vstupů aproximuje [ekonomický audit](../../scripts/economy-audit.py) z podílu vybraných skupin zboží a světového vývozu. To je jiná veličina než podíl objednávek skutečně dodaných ve hře.

## Kontrola odvětví

Semeno 2000, leden 2000 až prosinec 2009. Podíly chybějící energie jsou součty výpadků dělené součtem odpovídající poptávky. U rozpočtů má každý stát s problémem v jednom měsíci váhu jedna. Sledování zátěže, chybějících dodávek nebo soudních front popisuje model. Pro tyto ukazatele není v této tabulce zahrnuta srovnatelná historická řada.

| Ukazatel | Před | Po |
| --- | ---: | ---: |
| Nepokrytá poptávka po elektřině za deset let (%) | 4,088 | 2,013 |
| Nepokrytá poptávka po plynu za deset let (%) | 1,432 | 1,859 |
| Nedodaná elektřina v roce 2009 (TWh) | 1 018,9 | 238,0 |
| Fyzický nedostatek jídla na Filipínách v roce 2004 (%) | 4,89 | 4,56 |
| Počet měsíčních uzávěrek zemí s nedoplatky | 2 784 | 1 777 |
| Počet měsíčních uzávěrek zemí s úroky nad příjmy | 497 | 260 |
| Nevyřízené případy u soudů na konci roku 2009 | 8 038 165 | 4 600 695 |
| Technologické milníky zemí na konci roku 2009 | 414 | 472 |
| Dohody v platnosti na konci roku 2009 | 168 | 170 |

V každém ze 120 měsíců proběhlo 16 kontrol. Patří sem bilance elektřiny a paliv, přenosové limity, věkové skupiny, preference stran, zdravotnictví, školství, turismus, železniční dostupnost a duplicity milníků. U 416 400 regionálních uzávěrek jídla byla navíc ověřena rovnost počáteční zásoby, sklizně, dovozu a pomoci s vývozem, odeslanou pomocí, spotřebou, ztrátou a konečnou zásobou. Tolerance byla 0,0000001 jednotky.

V upravené verzi připadá největší část desetiletého výpadku plynu na Japonsko, Čínu a Indii. Podíl chybějícího plynu proto uvádíme spolu s elektřinou. Snížení výpadků elektřiny doprovází větší odběr plynu. Účetní kontrola neověřuje přesnost odhadů kapacit potrubí a terminálů.

## Co se změnilo

- [Ekonomika](../ECONOMY.md) zohledňuje návrat sazeb po odeznění inflace, financování bank vklady, odchylku reálného kurzu a vliv dokončených investic. Sezónní sklizeň už neurčuje jmenovatel při měření úvěrového rizika.
- [Energetika](../ENERGY.md) vyhodnocuje dostupnost paliva, souběžné projekty, skutečně použitelný výkon a přetížené oblasti na straně dodavatelů.
- Zásobní nákupy jídla využívají zbývající kapacitu pozemních tras a přístavů po vyřízení běžné spotřeby. Obchodní scénář bez cel má vlastní evidenci kapacity.
- [Demografie](global.md) rozlišuje krátkou a delší řadu migračních sald. Při vysoké porodnosti a nižší úmrtnosti nastupuje přechod k menším rodinám dříve. Ozdravný efekt na počáteční nadúmrtnost nabíhá postupně během patnácti let.
- Při posuzování mimořádného přezkumu voleb se počítá také dlouhodobý propad důvěry v soudy alespoň o čtyři body proti výchozí hodnotě. Ostatní podmínky krize, pravděpodobnost a přednost datovaného přezkumu zůstaly zachované.

Parametry jsou herní odhady. Porovnání celých verzí měří společný dopad úprav. Samotné srovnání neoddělí příspěvky jednotlivých mechanismů.

## Ověření implementace

Sestavení v konfiguraci Release skončilo bez chyb a varování. Všech 479 testů .NET prošlo, stejně jako kontrola formátování. Běh do roku 2024 splnil kontrolní meze pro svět a demografii. Tyto meze zachycují větší odchylky souhrnných ukazatelů. Přesnost jednotlivých zemí vyhodnocují tabulky výše.

## Opakování

Příkazy se spouštějí v kořeni repozitáře s .NET 11 a Pythonem 3.10 nebo novějším. Pro každou verzi zvolte novou složku. Soubory pro variantu před úpravami zde mají adresář `pred` a pro variantu po úpravách `po`.

```bash
dotnet build src/WorldSim.Cli -c Release
cli=src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll
world=data/scenarios/00-world.json
dir=po
mkdir -p "$dir"
dotnet "$cli" audit-all "$world" 3653 2000 --food-report "$dir/food.csv" > "$dir/2000.json"
dotnet "$cli" audit-all "$world" 1827 2026 > "$dir/2026.json"
dotnet "$cli" audit-all "$world" 1827 2000 --calibration free > "$dir/free.json"
dotnet "$cli" audit-all "$world" 9132 2031 > "$dir/2031.json"
dotnet run --file scripts/sector-audit.cs -- 120 > "$dir/sector.jsonl"
python3 scripts/validate-growth.py "$dir/2000.json"
python3 scripts/validate-growth.py "$dir/sector.jsonl"
python3 scripts/world-calibration.py --reports "$dir" --first 2031 --count 1
```

Párové srovnání obou verzí používá volbu `--baseline`. Historické odchylky se počítají jen ze zemí s odpovídajícími pozorováními v obou verzích.

```bash
python3 scripts/global-calibration.py po/2000.json po/2026.json --baseline pred/2000.json pred/2026.json --csv srovnani-zemi.csv
python3 scripts/global-calibration.py po/free.json --baseline pred/free.json
python3 scripts/global-calibration.py po/2031.json --year 2024 --baseline pred/2031.json
```
