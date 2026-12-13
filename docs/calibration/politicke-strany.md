# Politické strany ve World 2000

Porovnání původního stavu `1bb488d` s rozšířeným modelem. Dva desetileté běhy používají semena 2000 a 2031. Každý zahrnuje 198 výchozích zemí a správních celků a 120 měsíčních uzávěrek od 1. února 2000 do 1. ledna 2010. Celkem jde o 47 520 pozorování za každou verzi. Státy vzniklé během simulace se kontrolují, ale nevstupují do párového porovnání.

Samostatný kontrolní běh se semenem 2026 prošel 1 827 dnů do 1. ledna 2005. Ve všech 60 měsíčních uzávěrkách pro 198 zemí a 3 470 regionů vykázal příkaz `audit-all` nula porušení kontrolovaných pravidel. Kontrola sleduje mimo jiné součty hlasů, počet mandátů horní komory, podíly frakcí, stranické účty a návaznost posledního měření na aktuální podporu. Historickou přesnost hodnotíme samostatně.

## Hlavní ukazatele

Četnosti jsou součty za oba běhy. Průměry váží každé dostupné pozorování stejně. Pomlčka označuje chybějící pozorování. Nula v původní verzi může také znamenat, že původní model daný druh události neevidoval.

| Ukazatel | Původní stav | Po změnách |
| --- | ---: | ---: |
| Volby s regionálními hlasy | 728 | 733 |
| Efektivní počet stran | 2,41 | 2,62 |
| Přesun hlasů v p. b. | 4,71 | 10,10 |
| Účast v % | 71,43 | 70,25 |
| Vypsané předčasné volby | 0 | 1 |
| Dny do jmenování vlády | 9,18 | 14,14 |
| Změny vládního období | 374 | 400 |
| Změny vedoucí strany | 27 | 95 |
| Hlasování o důvěře | 0 | 55 |
| Odchody z koalic | 0 | 13 |
| Měsíce v krizi vedení | 3 | 31 |
| Nové strany | 99 | 134 |
| Rozštěpení | 19 | 25 |
| Sloučení | 24 | 173 |
| Zániky | 8 | 8 |
| Návraty | 0 | 0 |
| Přestupy v parlamentu | 0 | 14 |
| Délka existence v měsících | 16,50 | 38,25 |
| Uzavřené životní cykly | 32 | 16 |
| Nové přežívající strany | 86 | 143 |
| Změny klasifikace režimu | 37 | 43 |

Změnu vládního období může způsobit i obnovení mandátu. Změnu vedoucí strany počítáme jen mezi dvěma známými sestavami vlády. Předčasné volby počítáme k datu vypsání. Vyhlídku na posílení mandátu hodnotíme jen u volně obsazovaných křesel. Například na Niue nepřipisujeme stranám 11 mandátů nezávislých. Odchod z koalice nemusí vést k pádu vlády. Přestupy počítáme podle událostí bez ohledu na počet poslanců. Měsíční snímky mohou minout krátkou změnu, která se do další uzávěrky vrátí do původního stavu.

U 381 pozorování lze spárovat volby se jmenováním vlády. Délka existence stran je průměrem pro 16 organizací, které během sledování vznikly i zanikly. Dalších 143 nových stran bylo na konci stále činných. Dlouhodobou životnost všech stran z tohoto průměru nelze odvodit.

## Srovnání s parlamentními volbami 2000–2009

Pro srovnání používáme [ParlGov 2024](https://doi.org/10.7910/DVN/2VZ5ZC) od Holgera Döringa a Philipa Manowa. Historickou referenci tvoří 88 voleb v 35 zemích a 53 dvojic po sobě jdoucích hlasování. Zařazujeme případy se součtem mandátů odpovídajícím velikosti komory a součtem podílů hlasů od 95 do 102 %. Roky 2000–2009 slouží pouze k porovnání. Výsledky pozdějších voleb hra nepoužívá k určení vítězů.

Efektivní počet stran je převrácená hodnota součtu čtverců podílů mandátů. Přesun hlasů měří Pedersenův index, tedy polovinu součtu absolutních změn normalizovaných podílů hlasů. Vzniky, zániky, změny identifikátorů stran nebo společné kandidátky mohou index zvyšovat. Jde o ukazatel čistých změn, ze kterého nelze určit individuální chování.

| Parlamentní volby | ParlGov | Původní model | Po změnách |
| --- | ---: | ---: | ---: |
| Efektivní počet stran | 3,93 | 3,25 (164) | 3,91 (165) |
| Přesun hlasů v p. b. | 20,98 | 5,38 (94) | 13,86 (95) |

V závorkách je počet pozorování. Výběr zemí je shodný, termíny a počet voleb se mohou lišit. Rozdělení mandátů se v průměru přiblížilo referenci. Přesuny voličů se zvýšily, ale zůstávají pod historickým průměrem. Další měření vyžadují zejména málo časté předčasné volby, obnova stran a délka vyjednávání. Odhady členstva, účtů a vnitřních frakcí nejsou historickými záznamy.

## Vybrané země

Součty a průměry za dvě opakování. V Číně a Saúdské Arábii se sledují také vnitřní mocenské vztahy. Fidži začíná s vládou z roku 1999. Kalendář používá doložené zahájení voleb v roce 2001. Předchozí scénář tam neplánoval další volby.

| Země | Volby s hlasy | Efektivní počet stran | Přesun v p. b. | Účast v % | Krize v měsících | Změna soutěže v bodech |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Česko (CZE) | 4 | 3,29 | 26,64 | 77,39 | 2 | 2,40 |
| Německo (DEU) | 4 | 2,90 | 10,81 | 83,79 | 0 | 2,40 |
| Spojené státy (USA) | 10 | 1,97 | 2,71 | 58,66 | 0 | 2,53 |
| Francie (FRA) | 4 | 5,22 | 12,57 | 71,79 | 0 | 2,56 |
| Indie (IND) | 4 | 2,36 | 16,51 | 62,45 | 0 | 5,32 |
| Brazílie (BRA) | 4 | 6,85 | 16,22 | 88,53 | 0 | 5,05 |
| Nigérie (NGA) | 4 | 1,43 | 4,66 | 62,33 | 0 | 0 |
| Jihoafrická republika (ZAF) | 4 | 2,18 | 15,89 | 82,08 | 0 | 6,53 |
| Fidži (FJI) | 4 | 3,26 | 10,78 | 70,79 | 0 | 1,29 |
| Čína (CHN) | 0 | — | — | — | 0 | -9,30 |
| Saúdská Arábie (SAU) | 0 | — | — | — | 0 | -0,80 |

## Politická soutěž podle výchozího režimu

Průměrný rozdíl mezi prvním a posledním měsícem na stupnici od 0 do 100. Kladné číslo znamená otevřenější soutěž. Přechody mezi kategoriemi se mohou opakovat i ve stejné zemi. U malých skupin výsledek silně závisí na konkrétním státě.

| Výchozí režim | Země | Změna soutěže v bodech | Změny režimu | Krize v měsících |
| --- | ---: | ---: | ---: | ---: |
| Absolutní monarchie | 6 | -0,49 | 0 | 0 |
| Klerikální republika | 1 | -4,20 | 0 | 0 |
| Sporná správa | 1 | -5,80 | 1 | 0 |
| Dynastická vláda | 1 | -8,30 | 0 | 0 |
| Volební autokracie | 53 | -2,09 | 2 | 2 |
| Volební demokracie | 48 | 3,72 | 20 | 8 |
| Hybridní režim | 22 | -2,99 | 19 | 0 |
| Mezinárodní správa | 1 | 6 | 1 | 0 |
| Liberální demokracie | 38 | 3,47 | 0 | 16 |
| Vojenská vláda | 3 | -4,36 | 0 | 0 |
| Osobní vláda | 17 | -4,91 | 0 | 5 |
| Stát jedné strany | 4 | -8,69 | 0 | 0 |
| Teokracie | 1 | 0 | 0 | 0 |
| Přechodná vláda | 2 | 1,85 | 0 | 0 |

## Opakování měření

Zdrojová data a omezení modelu popisuje [dokumentace politiky](../POLITICS.md). V [párové tabulce](politicke-strany.csv) značí předpona `before_` původní model. Přípona `_n` udává počet zahrnutých pozorování. Hodnoty `seed` jsou semena pseudonáhodného generátoru.

Příkazy se spouštějí z kořene projektu se sadou .NET 11. Pro původní řadu se stejný pozorovací skript zkopíruje do složky `scripts` v samostatné pracovní kopii původní revize. Při porovnání lze uvést původní soubory přes `--baseline` a export `view_election` ve formátu CSV přes `--parlgov`. Ani jedno není nutné pro běžnou simulaci.

```sh
dotnet build -c Release
dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll audit-all data/scenarios/00-world.json 1827 2026
dotnet run --file scripts/party-audit.cs -- 120 2000 > parties-2000.jsonl
dotnet run --file scripts/party-audit.cs -- 120 2031 > parties-2031.jsonl
python3 scripts/party-calibration.py parties-2000.jsonl parties-2031.jsonl --csv parties.csv
```
