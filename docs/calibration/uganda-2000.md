# Uganda a země s vysokým podílem práce v zemědělství

## Vstupy pro Svět 2000

Katalog [rural-2000.json](../../data/catalogs/rural-2000.json) obnoví `python3 scripts/prepare-rural-2000.py`. Volitelný argument je cesta k adresáři se soubory `KÓD.csv.zip`. Import používá archivy [World Development Indicators](https://api.worldbank.org/v2/en/indicator/SL.AGR.EMPL.ZS?downloadformat=csv). Revize řad mohou změnit výsledky. U chybějících dat se ponechává původní model. Ukazatele služeb bez měření zůstávají prázdné.

| Vstup | Řada | Zemí | Uganda v roce 2000 |
|---|---|---:|---:|
| Zaměstnanost, modelové řady ILO | SL.AGR.EMPL.ZS, SL.IND.EMPL.ZS, SL.SRV.EMPL.ZS | 177 | 60,25 % / 18,54 % / 21,20 % |
| Přidaná hodnota zemědělství na HDP | NV.AGR.TOTL.ZS | 175 | 27,51 % |
| Přístup k elektřině | EG.ELC.ACCS.ZS | 189 | 7,40 % |
| Alespoň základní zásobování pitnou vodou | SH.H2O.BASW.ZS | 184 | 26,24 % |
| Úmrtnost do pátých narozenin | SH.DYN.MORT | 191 | 143,9 na tisíc živě narozených |

## Jak se změny projeví v měsíčním kroku

- **1, 2, 4 a 17.** Počáteční počty pracovníků vycházejí ze tří normalizovaných podílů, přednost má detailní průzkum zaměstnanosti. Poptávka mění složení práce v dalších měsících. Poměr podílu na HDP a na zaměstnanosti aproximuje relativní produktivitu pracovníka. Ovlivňuje citlivost výnosu na sucho a samozásobení. Podle podílu venkova, zaměstnanosti a produktivity si domácnosti mohou ponechat až 48 % potřeby z domácích zásob. Pomoc, vlastní jídlo a nákup společně pokryjí maximálně celou potřebu. Vlastní jídlo se oceňuje velkoobchodní cenou na obou stranách účtů domácnosti. Nákup omezuje hotovost příjmových skupin 20/60/20 a fyzicky dostupné zásoby. Rozdělení vlastní spotřeby 31/61/8 je odhad.
- **11, 12 a 13.** U automaticky vytvořených bilancí pokrývá počáteční zásoba největší sezónní schodek při běžných dovozech s rezervou 0,75 až 1,5 měsíce. U dárců se zohledňuje i závazek pomoci. Výslovné scénářové hodnoty mají přednost. U dvou sklizní a při vysokém podílu samozásobení v oblastech se známou sezónou dešťů se navíc prověří celé období do první sklizně následujícího roku. Započteme riziko slabší úrody a přidáme nejvýše 2,5 měsíce spotřeby. Uganda začíná přibližně se 7,9 měsíce spotřeby. [FEWS NET](https://fews.net/east-africa/uganda) rozlišuje oblasti s jedním a dvěma obdobími dešťů. Zjednodušeně používáme na severu jednu sklizeň v září a jinde červen a prosinec. Čtyři herní regiony neodpovídají přesně klimatickým pásmům. Zpoždění dvou měsíců, váhy úrody 54/46 a kalendáře pro další země jsou odhady. Obě sklizně dělí jedinou roční úrodu. Trh, škody i pomoc pracují se stejnou jednotkou jídla.
- **21 a 61.** V zemích s alespoň 28 % pracovních míst v zemědělství se při jednotném HDP na osobu a absenci lokálního měření odhadují rozdíly podle urbanizace a hustoty. Pro Ugandu používáme relativní váhy 1,53 pro centrální oblast, 0,82 pro východ, 0,61 pro sever a 1,02 pro západ. Váhy se přepočítají tak, aby součet odpovídal HDP země. Obousměrné trasy propojují obydlené regiony přes blízká větší sídla. Skutečné stěhování závisí na podmínkách a kapacitě.
- **31, 37 a 41.** Přístup obyvatel k elektřině a vodě roste s investicemi a kvalitou služeb. Krátkodobé výpadky dodávek se sledují zvlášť. Základem dětské úmrtnosti je historická řada 2000–2024, po jejím konci poslední hodnota. Riziko reaguje na vodu, jídlo a výpadky. Měsíční odhad používá počet narozených jako aproximaci při stabilní velikosti ročníků. Jde o podmnožinu již započtených úmrtí, která se promítá do věkové struktury.
- **51.** Oddělujeme počátek vlády od posledního mandátu v Ugandě, Keni, Tanzanii, Malawi a Zambii. V Ugandě připadá první hlasování na 12. března 2001. [HRW](https://www.hrw.org/reports/2001/uganda/) popisuje soupeření Museveniho a Besigyeho. Ve hře jde o zjednodušenou dvojici hlavních kandidátů. Výsledek závisí na podpoře. Údaje o nástupu do funkce a opakování termínů v dalších cyklech jsou aproximace.
- **63.** Pro vnitrozemské země využívá potravinový a průmyslový obchod stav zahraničního přístavu a hranic z poslední uzávěrky. Příkladem je [severní koridor](https://ttcanc.org/) přes Mombasu s alternativou přes Tanzanii. Propustnost se odhaduje z dostupné potravinové kapacity terminálu. Náhradní trasa má relativní váhu 65 %, při úplném výpadku zůstává 22 % dálkové kapacity pro jiné trasy. Přímý obchod přes společnou pozemní hranici omezení nepodléhá. Jde o zjednodušený odhad bez rezervací jednotlivých kontejnerů.
- **81.** Výchozí reálný růst již zahrnuje přirozený přírůstek spotřebitelů. Při vysokém podílu zemědělství a nízké elektrifikaci se snižuje dodatečný impuls peněžní poptávky i dočasný vliv cenového dohánění. Kalibrace nepředepisuje konkrétním státům cílové HDP.

## Kontrola let 2000–2004

```sh
dotnet run -c Release --project src/WorldSim.Cli --no-build -- audit-all data/scenarios/00-world.json 1827 2000 > audit-uganda.json
python3 scripts/global-calibration.py audit-uganda.json --year 2004
```

[Tabulka 198 výchozích zemí](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/uganda-2004.csv) porovnává dva běhy se stejnou počáteční hodnotou generátoru 2000. Referenční sloupce a výchozí běh navazují na [předchozí srovnání po úpravách USA](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/usa-2004.csv). Růst v procentech srovnává rok 2004 s rokem 2000. U HDP jde o průměr reálné produkce za rok, u populace o odhad uprostřed roku na srovnatelném území. Podíl pracovníků v zemědělství je v CSV zlomek, nezaměstnanost a neuspokojená poptávka po potravinách jsou roční průměry v procentech a zásoby jsou vyjádřeny v měsících na konci roku. Prázdné políčko označuje chybějící údaj.

| Země | HDP před (%) | HDP po (%) | HDP historicky (%) | Populace po (%) | Populace historicky (%) |
|---|---:|---:|---:|---:|---:|
| Uganda | 31,76 | 32,08 | 30,06 | 13,20 | 13,14 |
| Keňa | 34,76 | 13,45 | 12,89 | 13,29 | 13,28 |
| Tanzanie | 45,15 | 39,48 | 30,27 | 11,32 | 11,24 |
| Rwanda | 55,32 | 57,37 | 34,85 | 7,54 | 7,34 |
| Etiopie | 13,86 | 11,11 | 22,16 | 12,80 | 12,85 |
| Burundi | −17,79 | −15,54 | 10,38 | 12,09 | 12,99 |
| Malawi | 32,69 | 17,24 | 7,69 | 10,52 | 10,47 |
| Zambie | 38,25 | 33,29 | 25,98 | 13,14 | 13,18 |

Průměrná absolutní odchylka v procentních bodech, bez vážení velikostí země. Šipka vede od původního běhu k novému. V závorce je počet dostupných referencí.

| Skupina | Růst HDP | Růst populace | Nezaměstnanost |
|---|---:|---:|---:|
| Osm zemí výše | 16,583 → 11,018 (8) | 0,174 → 0,175 (8) | 1,421 → 1,470 (8) |
| Alespoň 28 % práce v zemědělství | 15,408 → 14,573 (88) | 0,395 → 0,403 (88) | 1,684 → 1,716 (88) |
| Celý panel | 11,647 → 11,243 (195) | 0,361 → 0,366 (197) | 1,926 → 1,936 (182) |

Všech 60 uzávěrek prošlo účetními kontrolami. Z alternativy s rezervami pouze pro dvě sklizně vycházel v Etiopii v září 2001 výpadek 57,5 % potřeby. Rozšíření výpočtu i na sezónní samozásobitelské země s jednou sklizní jej odstranilo. U Ugandy se po opravě původní květnový propad v roce 2001 neopakoval. Ve všech osmi zemích zůstal nejvyšší měsíční podíl neuspokojené potřeby pod 0,1 %. Jde o výsledek agregovaného modelu jedné potraviny. Nelze z něj vyvozovat, že rodiny netrpěly podvýživou.

Samostatná kontrola přes `global-calibration.py` používá užší soubor historických referencí a vynechává výchozí země dotčené vznikem nového státu. Při oddělení Bougainvillu se vyřazuje Papua-Nová Guinea. Odchylka růstu HDP v tomto výběru klesla z 11,615 na 11,224 bodu (187 zemí). Počet odchylek přes 15 bodů klesl z 53 na 44. Odchylka populačního růstu vzrostla z 0,336 na 0,342 bodu (192 zemí). Počet zemí s více než 5 % nepokryté potřeby jídla stoupl ze 4 na 6, počet zemí s prodlením plateb z 6 na 7.

Zbývá ověřit hlavně nadhodnocení hospodářského růstu ve Rwandě a propad v Burundi. U Ugandy se odchylka růstu HDP proti předchozí verzi mírně zvětšila. Rozdělení nákupů podle příjmu zvýšilo simulovaný nedostatek potravin například v Sierra Leone. Další porovnání vyžaduje údaje o skutečné dostupnosti podle příjmu, místních zásobách, přepravě a dalších průbězích náhodných událostí.
