# Příjmy domácností, jednotný trh a výpadky na ostrovech

Tento krok navazuje na [kalibraci produktivity a domácností](world-living.md). Sledujeme stejné historické řady, počáteční rok 2000 a 198 výchozích správ. Vývoj příjmů, spotřeby a produktivity posuzujeme podle změn vůči roku 2000 v každé zemi zvlášť. Historická data z kontrolních let nevstupují do rozhodování domácností, podniků ani provozovatelů sítí.

## Jak odlišit nízké příjmy od nízkých výdajů

V předchozím hlavním běhu se v Polsku podíl reálných nákupů na reálných příjmech domácností změnil mezi roky 2000 a 2024 z 89 % na 88 %. Index příjmů dosáhl jen 135,2 při historické hodnotě 208,7. Na Palau se stejný výdajový podíl změnil ze 78 % na 62 %. Současně klesalo pokrytí energie. Tato souvislost sama o sobě neurčuje, jak velkou část propadu zavinily výpadky.

Vyzkoušeli jsme sedm variant včetně vyššího čerpání úspor. První varianta zvýšila referenční výdajový podíl ze 78 na 84 % a zvyšovala objednávky až o polovinu nevyčerpaného rozdílu. V hlavním běhu tím stoupla průměrná chyba spotřeby ze 17,41 na 17,66 %. Tři varianty s tímto nastavením překročily původní toleranci růstu HDP v roce 2008. V další variantě s okamžitým přínosem jednotného trhu a původním výpočtem nákupů se sice průměrná chyba spotřeby snížila na 17,37 %, ale individuální chyby za období se zvětšily ve 111 ze 191 srovnatelných zemí. Pátá varianta se zvláštním čerpáním rezerv nad dva roky příjmů přinesla chybu 17,41 %. Proto zůstává původní rozpočet pěti příjmových skupin.

## Úpravy v hlavní hře

- **Přebírání výrobních postupů.** Od konce úvodní pětileté fáze sledujeme skutečnou účast na evropském jednotném trhu. Po přijetí se první dva roky dodavatelé připravují. Během následujících osmi let vliv přístupu postupně narůstá. Členům bez zaznamenaného data přijetí přiznáváme plný přístup. Po ztrátě přístupu nebo rozpadu unie další příspěvek ustane. Získaná produktivita se tím zpětně nemaže.
- **Podmínky růstu.** Přínos před započtením ostatních omezení dosahuje nejvýše 3,6 procentního bodu ročně. Vliv plynule klesá od 12 500 do 22 500 výchozích USD ročního produktu na pracovní místo a od 145 % do 200 % výchozího výkonu na pracovníka. Oba limity působí současně. Výsledek závisí na dokončených investicích, vzdělání, dodávkách vstupů a energie a obtížích při dovozu. Dotační prostředky se znovu nepřičítají.
- **Ostrovní sítě.** Pro 14 malých ostrovních ekonomik se vyhodnocuje posledních 12 uzavřených měsíců. Sečteme měsíční schodky místní výroby vůči poptávce a vydělíme je roční poptávkou. Přebytek v jednom měsíci nevymaže výpadek v jiném. Od 10 do 40 % nedostatku se při výběru investic zvyšuje váha rizika dovozu paliva. Pokud vychází nejlépe vítr nebo slunce, může plán počítat s náhradou až čtvrtiny obvyklé měsíční potřeby po odečtení rozestavěných větrných a solárních zdrojů. Platí dosavadní investiční, finanční a časová omezení. Samotný plán žádnou elektřinu nedodá.
- **Nákupy paliv.** Při stejném dlouhodobém schodku nakupuje ostrovní síť po vypořádání smluv část nezbytného paliva ještě před běžnými spotovými objednávkami. Přednostní objem roste od nuly do 85 % paliva pro plánovanou výrobu elektřiny z ropných produktů, po odečtení místní produkce, zásob a dosavadních dodávek. Dodavatel musí mít zásoby na prodej, volnou trasu i přístavní kapacitu. Na přednostní nákup se vztahují běžné ceny a obchodní omezení. Ostatním kupujícím zůstává jen skutečně neprodaná část objemu. Doplňování zásob probíhá dál v závěrečném kole.

Doby zavádění, váhy a mezní hodnoty jsou modelové odhady. Vstupy využívají stávající evidenci členství, hospodářské účty, [energetické profily](../../data/catalogs/energy-2000.json) a [ostrovní profily](../../src/WorldSim.Core/IslandEconomy.cs). Poslední mechanismus sleduje dostatek místní výroby. Výpadky přenosové soustavy ani příčiny nedostatku paliv nelze určit pouze z tohoto ukazatele.
## Přesnost ve třech dvojicích běhů

Tabulka uvádí průměry ročních mediánů absolutních chyb od roku 2006 před a po úpravě. Poslední sloupec dává stejnou váhu každému běhu. Nižší hodnota je lepší.

| Ukazatel | Semeno 2000 | Semeno 42 | Semeno 777 | Průměr |
|---|---:|---:|---:|---:|
| HDP na pracovníka (%) | 16,11 → 16,04 | 15,55 → 15,60 | 16,07 → 16,07 | 15,91 → 15,90 |
| Reálný příjem na osobu (%) | 13,01 → 13,01 | 12,69 → 12,87 | 11,84 → 11,81 | 12,51 → 12,56 |
| Reálná spotřeba na osobu (%) | 17,41 → 17,37 | 17,56 → 17,53 | 17,23 → 17,24 | 17,40 → 17,38 |
| Kumulativní růst reálného HDP (p. b.) | 27,60 → 27,47 | 26,75 → 26,59 | 27,42 → 27,22 | 27,25 → 27,09 |
| Kurz (%) | 21,76 → 21,76 | 21,90 → 21,82 | 21,91 → 22,11 | 21,86 → 21,90 |
| Devizové rezervy (%) | 61,05 → 60,94 | 59,47 → 59,36 | 60,24 → 60,23 | 60,25 → 60,18 |
| Výroba elektřiny (%) | 19,15 → 19,21 | 19,79 → 19,40 | 19,22 → 19,22 | 19,39 → 19,28 |
| Populace (%) | 3,02 → 3,02 | 2,96 → 2,96 | 2,97 → 2,97 | 2,98 → 2,98 |
| Nezaměstnanost (p. b.) | 2,08 → 2,09 | 2,08 → 2,08 | 2,08 → 2,09 | 2,08 → 2,09 |
| Inflace (p. b.) | 2,28 → 2,28 | 2,28 → 2,29 | 2,29 → 2,29 | 2,28 → 2,29 |
| Dluh vůči HDP (p. b.) | 16,60 → 16,63 | 16,28 → 16,29 | 16,26 → 16,26 | 16,38 → 16,39 |
| Vývoz (%) | 38,07 → 37,99 | 37,01 → 36,91 | 36,69 → 36,72 | 37,26 → 37,21 |
| Dovoz (%) | 31,84 → 31,69 | 31,23 → 31,29 | 31,51 → 31,30 | 31,52 → 31,43 |

### Změna v jednotlivých zemích

Pro každou zemi s alespoň deseti srovnatelnými roky od roku 2006 porovnáváme průměr absolutních chyb. Smíšený výsledek zahrnuje také případné shody. Počet zemí nezohledňuje velikost změny.

| Ukazatel | Ve všech přesnější | Ve všech méně přesné | Smíšený výsledek | Srovnatelných zemí |
|---|---:|---:|---:|---:|
| HDP na pracovníka | 22 | 21 | 128 | 171 |
| Reálný příjem na osobu | 6 | 4 | 19 | 29 |
| Reálná spotřeba na osobu | 24 | 30 | 137 | 191 |

### Hlavní běh v roce 2024

Jde o indexy se základem 100 v roce 2000. Sloupce s šipkou ukazují model před a po úpravách. Pomlčka označuje chybějící historická data.

| Země | Produktivita | Historie | Příjmy | Historie | Spotřeba | Historie |
|---|---:|---:|---:|---:|---:|---:|
| Polsko | 167,3 → 172,3 | 190,8 | 135,2 → 139,1 | 208,7 | 134,0 → 137,7 | 219,9 |
| Litva | 156,3 → 170,8 | 244,4 | 152,0 → 165,6 | 262,1 | 144,9 → 158,0 | 280,6 |
| Česko | 188,3 → 190,9 | 150,3 | 155,5 → 157,7 | 165,3 | 149,6 → 151,4 | 149,5 |
| Slovensko | 160,3 → 170,0 | 176,9 | 159,7 → 169,0 | 190,5 | 146,2 → 154,4 | 203,1 |
| USA | 141,4 → 140,8 | 140,0 | 139,3 → 138,9 | 148,0 | 118,4 → 118,1 | 145,6 |
| Čína | 528,6 → 529,1 | 610,5 | 624,7 → 625,0 | — | 456,6 → 456,9 | 532,5 |
| Uganda | 130,2 → 130,6 | 157,9 | 183,3 → 183,7 | — | 128,8 → 129,3 | 162,5 |
| Palau | 80,4 → 82,1 | — | 83,3 → 85,3 | — | 66,5 → 68,6 | 141,9 |
| Saúdská Arábie | 125,6 → 125,9 | 68,0 | 252,0 → 252,5 | — | 156,3 → 156,5 | 197,7 |
| Omán | 88,5 → 92,1 | 59,7 | 164,8 → 170,2 | — | 124,4 → 127,7 | 172,9 |

### Co se opakovalo

Ve všech třech bězích klesla průměrná chyba spotřeby v Polsku, Litvě, na Palau, v Ugandě a v Číně. Velikost změny se liší. V Polsku klesla o 1,23 až 1,45 procentního bodu, v Litvě o 2,55 až 2,71 bodu a v Číně nejvýše o 0,04 bodu. V Polsku a Litvě se přiblížily historii i příjmy. V obou zemích je ale rozdíl proti historii na konci období stále velký. V Česku se zhoršila průměrná chyba produktivity a příjmů. U příjmů v Česku byl rok 2024 v hlavním běhu přesnější, než naznačuje výsledek za celé období.

V celosvětovém průměru se změnila přesnost všech tří ukazatelů nejvýše o 0,05 procentního bodu. Vývoj příjmů se mírně zhoršil. Změny samy o sobě nedokládají plošné zpřesnění. Podstatný zůstává rozdíl mezi příjmy a spotřebou při silné závislosti na těžbě. Například v Ománu i Saúdské Arábii je na konci sledovaného období produktivita příliš vysoká a spotřeba příliš nízká. Srovnatelné řady příjmů tam chybějí.

### Kontrola energetického pokrytí v letech 2006–2025

Šestá varianta změnila pravidla investic na ostrovech a postupné přebírání technologií. Sedmá přidala přednostní nákup paliv. Tabulka ukazuje průměr měsíčního pokrytí v procentech. Ukazatel je omezen jak dostupností průmyslové energie, tak skutečným pokrytím poptávky po elektřině. U skupiny 14 ostrovních ekonomik má každý stát stejnou váhu.

| Oblast | Semeno | Původní verze | Šestá varianta | Vybraná sedmá varianta |
|---|---:|---:|---:|---:|
| Palau | 2000 | 67,48 | 65,71 | 74,39 |
| Palau | 42 | 70,48 | 68,63 | 74,60 |
| Palau | 777 | 72,81 | 71,50 | 76,49 |
| Ostrovní ekonomiky | 2000 | 89,50 | 88,69 | 90,32 |
| Ostrovní ekonomiky | 42 | 88,95 | 88,43 | 89,76 |
| Ostrovní ekonomiky | 777 | 90,38 | 89,94 | 91,09 |

Samotné plánování nových zdrojů nestačilo. Po zahrnutí nákupů paliv se ve všech bězích zlepšilo pokrytí na Palau i průměr ostrovních ekonomik vůči původní verzi. Pokrytí je provozní výsledek modelu. Bez srovnatelné historie výpadků nedokládá přesnost dodávek v konkrétní zemi. Na Palau se průměrná chyba spotřeby snížila o 0,85 až 1,54 procentního bodu. V hlavním běhu za rok 2024 dosáhl index spotřeby na obyvatele stále jen 68,6 oproti historickým 141,9.

Všech šest porovnávaných simulací uzavřelo po 312 měsících účetní a populační kontroly bez porušení. V hlavním běhu zůstaly výsledky za roky 2000–2004 stejné ve všech 12 870 řádcích srovnání. Vybraná varianta prošla dosavadními limity pro 258 historických srovnání a 1 790 jednotlivých výsledků zemí z roku 2004. Původní limity nezahrnují tři nové ukazatele domácností a produktivity.

## Jak porovnání zopakovat

Za každý rok spočítáme medián absolutní procentní chyby zemí, poté průměr ročních mediánů od roku 2006. U růstu HDP, nezaměstnanosti, dluhu a inflace měříme odchylku v procentních bodech. Výchozí rok, pokrytí a rozdíly v definicích disponibilních příjmů popisuje [metodika](world-living.md). Srovnatelná řada příjmů je dostupná jen pro 29 zemí s rokem 2000, převážně v Evropě. Srovnání spotřeby končí v roce 2024. Větší počet běhů testuje citlivost na události při stejných počátečních podmínkách. Neověřuje spolehlivost předpovědi budoucích let.

Před změnou vytvořte výstup v adresáři `/tmp/pred` a po změně v `/tmp/po`. V obou verzích stačí následující příkazy se stejnou sadou semen a příslušným cílem.

```sh
dotnet build -c Release
python scripts/world-ensemble.py --seeds 2000 42 777 --years 26 --out /tmp/po
```

Po změně lze prověřit dříve uložené běhy a sestavit párové srovnání bez další simulace.

```sh
python scripts/test-world-validation.py
python scripts/test-world-ensemble.py
python scripts/world-validation.py --report /tmp/po/2000/audit.json --out /tmp/kontrola --baseline docs/calibration/world-results-2025.csv
python scripts/world-ensemble.py --reports /tmp/po/*/audit.json --before /tmp/pred/*/audit.json --out /tmp/srovnani
```

[Roční srovnání](world-households-comparison.csv) odpovídá souboru `paired-errors.csv`. Každá dvojice musí mít stejnou sadu zemí, let, ukazatelů, jednotek a historických hodnot. Kontrola rozlišuje nulu a chybějící údaj. Sloupce `before` a `after` uvádějí mediány absolutních chyb, `change` jejich rozdíl. Záporný rozdíl znamená zlepšení. Počty zemí s menší a větší chybou v daném roce jsou ve sloupcích `improved` a `worsened`. Shodné chyby nezahrnujeme do žádného z těchto dvou počtů.

## Kupní síla a spokojenost

V peněžní ekonomice si každý obývaný region průběžně ukládá obvyklou kupní sílu na obyvatele vůči začátku hry. Vychází z naposledy uzavřeného měsíce, takže zohlední i nevyplacené mzdy. Při stálé nové úrovni se rozdíl mezi ní a dosavadním očekáváním zmenšuje za čtyři roky přibližně na polovinu. Jedno pozorování smí do výpočtu vstoupit nejvýše jako dvojnásobek dosavadní úrovně. Dolní hranicí je původní kupní síla.

Pokud obvyklá kupní síla nepřesáhne 115 % výchozí hodnoty, příjmová složka spokojenosti se počítá stejně jako při startu. Po překročení hranice se 70 % této složky vztahuje k postupně rostoucím očekáváním a zbývajících 30 % stále odměňuje dlouhodobý růst. Pokles z dřívější vysoké úrovně tak může spokojenost snížit, aniž by se přepočítával vykázaný příjem nebo spotřeba domácností. Při načtení starší hry bez této historie se očekávání odvozují od původní úrovně.
