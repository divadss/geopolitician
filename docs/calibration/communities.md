# Ověření národností a jazyků ve World 2000

## Ověření rozšířeného regionálního katalogu

[Nový katalog a popis jeho podkladů](../../data/research/communities/README.md) zahrnují 3 470 dvojic profilů. Kontrola příkazem `python3 scripts/test-communities.py` prochází identifikátory, pořadí kategorií, součty, vazby na podklady a anglické překlady. Pro každý jazyk a každou národnost ve všech 200 výchozích územích se porovnává vážený součet regionů s národním podílem. Maximální povolená odchylka je 0,0000001 procentního bodu.

Při přepočtu se nejprve vyrovnají úplné regionální řady a až poté vnitřní složení zbývající části populace. V Severozápadních teritoriích Kanady tak vychází podíl anglické mateřštiny 79,56 % proti údaji 77,8 %. Při společném vyrovnání všech skupin v prvním pokusu dosahoval 88,16 %.

U 738 podílů, pro které existovala příslušná kategorie také v předchozí verzi, se průměrná absolutní odchylka od regionálních vstupů snížila z 3,292 na 0,277 procentního bodu. Každý podíl má stejnou váhu. Ze srovnání jsou vynechány odvozené mateřštiny českých a slovenských krajů. Kontrola měří zachování vstupních údajů při přepočtu. Neprokazuje přesnost odhadů v jiných regionech. Například u obyvatel mexického původu v Kalifornii činí rozdíl 7,35 bodu, protože podíl mexické identity v původním národním katalogu je nižší než podíl lidí s mexickými předky ve sčítání.

Oba kontrolní běhy s novým katalogem začaly 1. ledna 2000 a skončily 1. ledna 2001. Při každém ze 13 snímků prošlo kontrolou všech 198 států a 3 470 regionů. Celkem jde o 95 368 kontrol profilů. V obou bězích zůstaly podíly i indexy v povolených mezích.

| Ukazatel na konci roku | Semeno 193 | Semeno 827 |
|---|---:|---:|
| Průměrný podíl původně nejčastější mateřštiny | 72,234 % | 72,238 % |
| Průměrný podíl původně nejpočetnější národnosti | 71,940 % | 71,941 % |
| Průměrná jazyková bariéra | 12,01 | 11,97 |
| Události týkající se menšinových práv za rok | 21 | 11 |

```bash
mkdir -p .local/communities
dotnet build src/WorldSim.Cli -c Release
for seed in 193 827
do
  dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll community-audit data/scenarios/00-world.json "$seed" 12 > ".local/communities/year-$seed.csv"
done
```

## Předchozí šestiletá kalibrace

Následující výsledky platí pro [verzi 1358103](https://github.com/divadss/geopolitician/commit/13581038820aeffac1d8269f73315325aa51e4d0) s původními regionálními vahami. V novém katalogu jsou již některé regionální údaje z Kanady z roku 2001 součástí výchozích podkladů.

### Postup

Dva běhy od 1. ledna 2000 do 1. ledna 2006 používají plnou simulaci s běžným denním krokem `WorldEngine.Advance`. Pro každé semeno proběhne 2 192 dní včetně ekonomiky, migrace, politiky, náboženství, diplomacie a konfliktů. Scénář nevynucuje žádné války, změny hranic ani referenda. Výchozí předpoklady a vazby mezi mechanikami popisuje [dokumentace modelu](../COMMUNITIES.md).

```bash
mkdir -p .local/communities
dotnet build src/WorldSim.Cli -c Release
for seed in 193 827
do
  dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll community-audit data/scenarios/00-world.json "$seed" 72 > ".local/communities/$seed.csv"
done
python3 scripts/check-communities.py .local/communities/193.csv .local/communities/827.csv
```

Na začátku a při každé měsíční uzávěrce se kontrolují všechny státy a regiony. Součty mateřštin a národností musí každý samostatně vyjít na 100 % s tolerancí 10⁻⁸ v podílech. Mateřská a další znalost téhož jazyka dohromady nesmí překročit 100 %. Podíly i indexy musí být konečné a v povoleném rozsahu. Porovnání sleduje stejnou skupinu po celé období, i kdyby se pořadí změnilo.

### Srovnání s pozdějšími pozorováními

Hodnoty v tabulce jsou v procentech. Všech sedm pozorování má stejnou váhu. Slouží pouze ke kontrole mimo hru. Zahraniční sčítání používají odlišné definice příslušnosti a datum sčítání se může o několik měsíců lišit od lednového snímku. Québec a Jižní Tyrolsko byly použity k nastavení regionálních vah, proto nevstupují do hodnocení.

| Země a ukazatel | Rok | Výchozí podíl | Pozorování | Semeno 193 | Semeno 827 |
|---|---:|---:|---:|---:|---:|
| Kanada, angličtina | 2001 | 60,4 | 59,1 | 60,021 | 60,021 |
| Kanada, francouzština | 2001 | 23,4 | 22,9 | 23,227 | 23,227 |
| Kanada, angličtina | 2006 | 60,4 | 57,8 | 58,512 | 58,523 |
| Kanada, francouzština | 2006 | 23,4 | 22,1 | 22,541 | 22,543 |
| Finsko, finština | 2006 | 92,0 | 91,7 | 91,398 | 91,396 |
| Lotyšsko, Lotyši | 2006 | 58,0 | 59,0 | 57,718 | 57,713 |
| Singapur, Číňané | 2005 | 77,0 | 75,7 | 72,617 | 72,535 |

Při zachování výchozích podílů by průměrná absolutní odchylka byla 1,186 procentního bodu. V simulaci vyšla 1,010 a 1,024 bodu. Čtyři ze sedmi hodnot pocházejí z Kanady. Výsledek proto nelze považovat za měření přesnosti pro celý svět. V Lotyšsku klesá podíl Lotyšů, zatímco podle pozorování má růst. U běžné emigrace schází rozlišení výběru odcházejících skupin uvnitř regionu. Úprava koeficientu jen pro Lotyšsko by tento problém zakryla.

- [Statistics Canada, sčítání 2001 a 2006, str. 14–15](https://www12.statcan.gc.ca/census-recensement/2006/as-sa/97-555/pdf/97-555-XIE2006001-eng.pdf) uvádí mateřštinu. Nepoužíváme jazyk, kterým lidé nejčastěji mluví doma.
- [Statistics Finland, obyvatelstvo podle jazyka](https://stat.fi/til/vaerak/2020/vaerak_2020_2021-03-31_tau_002_en.html) zachycuje stav 31. prosince 2005.
- [Lotyšské ministerstvo spravedlnosti, výroční zpráva 2005](https://www.tm.gov.lv/sites/tm/files/lv_documents_parskati_2005_2_np_gada_parskats_20051.pdf#page=55) uvádí národnostní příslušnost k 1. lednu 2006.
- [Singapore Department of Statistics, 2005](https://www.singstat.gov.sg/files/f8b40621-ee90-423e-8390-c75263b840d3.pdf#page=9) sleduje etnické skupiny mezi občany a stálými rezidenty. Řada nezahrnuje dočasné zahraniční pracovníky. Simulace sleduje hlavní identitu celé přítomné populace, takže tento bod má nejnižší srovnatelnost.

### Změny po prvním měření

V prvním běhu klesl podíl Východotimořanů z 96 % na 83,07 % a 85,49 %. Migrační model doplňoval vysokou poptávku po přistěhování přes společnou nabídku z mnoha zemí. Přitom měl v sousední zemi dostatek krajanů, kteří se mohli vrátit. Význam skutečných návratů v tomto období dokládá [UNHCR](https://www.unhcr.org/news/briefing-notes/timor-50000-have-returned-year).

Po opravě může velká diaspora nabídnout přímý návrat dříve, než se rozdělí zbývající místa. Trasa používá údaje z poslední uzávěrky, při nové hře tedy od druhého měsíce. Platí stejná omezení hranic, bezpečnosti a bydlení jako u ostatních tras. V prvním roce eviduje model 29 636 a 29 619 návratů do Východního Timoru. Po šesti letech je podíl Východotimořanů 89,54 % a 90,75 %. Historické počty návratů nejsou vstupem do rozhodnutí o migraci.

Další opravy zachovávají místní složení při počátečním spojení území s nadřazenou vládou, omezují vliv velmi velké diaspory a ošetřují hledání menšinové strany v regionu bez pojmenované menšiny.

### Kontroly celého světa

Oba běhy prošly všemi kontrolami. Každý obsahuje 73 snímků ze 198 států a 3 470 regionů, celkem za obě semena 535 528 kontrol profilů.

| Ukazatel | Semeno 193 | Semeno 827 |
|---|---:|---:|
| Průměrná absolutní změna podílu původně nejčastější mateřštiny v procentních bodech | 0,762 | 0,767 |
| Průměrná absolutní změna podílu původně nejpočetnější národnosti v procentních bodech | 0,806 | 0,806 |
| Průměrná jazyková bariéra na začátku a konci | 10,32 → 12,11 | 10,32 → 12,24 |
| Průměrné vyloučení na začátku a konci | 7,59 → 8,69 | 7,59 → 8,63 |
| Průměrná nespokojenost s postavením menšin na začátku a konci | 9,79 → 11,27 | 9,79 → 11,47 |
| Regionální události týkající se menšinových práv | 76 | 59 |
| Země, kde byla v některém snímku přítomna nová menšinová strana | Ghana | Guinea-Bissau, Peru |

Každá země má v průměrech stejnou váhu. Největší změnu podílu národnosti vykázala Rovníková Guinea. Podíl Fangů klesl o 11,57 a 12,40 bodu při 124 358 a 134 988 příchodech během šesti let na počátečních 703 279 obyvatel. Výsledek silně závisí na složení příchozích, pro které chybí nezávislé srovnání.

V této verzi byly pro 322 regionů stanoveny konkrétní místní váhy. Jinde se složení odvozuje ze souhrnných podílů, obyvatelstva a urbanizace nebo hustoty osídlení. Podrobnost mapy proto převyšuje podrobnost pozorování. Znalost dalších jazyků, indexy přístupu ke službám a četnost vzniku stran vyžadují další samostatné ověření. Šestileté běhy také nestačí k měření četnosti vzácných politických krizí ani k posouzení změn identity po celé generaci.
