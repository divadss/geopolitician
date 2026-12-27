# Rozmístění jednotek na frontách

[Pravidla přímého boje](calibration/front-deployment.md) popisují změnu simulace a její kalibraci. Výkon porovnáváme až mezi dvěma verzemi **se stejnými pravidly**. Výchozí sestavení `db8b18d` už přiděluje jednotky úsekům a umožňuje přehrát minulost. Výkon testujeme od výpočtu denního kroku po zobrazení konkrétního dne.

## Co se počítá a kdy

- **Denní krok.** Obsazené úseky bez střetu dál drží území a budují opevnění. Útočné výpočty a přidělení přímých ztrát se provedou tam, kde se bojuje. Krátké řady úseků používají lokální paměť. Pro velké členěné fronty existuje stejný výpočet nad polem.
- **Přesuny.** Při kontrole domácího spojení obou regionů se prohlížejí pouze sousední spoje v grafu daného scénáře. Otevření trasy dál závisí na kontrole a izolaci obou konců v příslušném dni. Při hledání dosažitelných front drží jedna tabulka stav přístupu i číslo souvislé oblasti pro dané oprávnění.
- **Technika na cestě.** Všechny kolony státu seřazené podle identifikátoru dostanou interval v národním součtu vojáků. Pro počet kusů se odečtou podíly zaokrouhlené dolů na jeho konci a začátku. Pořadí i zbytky po dělení se tak zachovají i mezi různými frontami. Jednotlivé položky vzniknou až při zpracování hlášení. Nezměněná položka může odkazovat na stejný neměnný záznam jako včera.
- **Server.** Pozorovatelé sdílejí nejvýše 64 přehledů v rámci jednoho světa. Klíčem je větev, revize, datum výchozího stavu, vybraný den a identifikátor skutečné bitvy. Souběžné požadavky počkají na jeden výpočet téže položky. Po chybě se záznam uvolní. Pokud pro minulý den chybí uložený svět, server si zapamatuje poslední takový dotaz v dané revizi. Denní hlášení se čte z historie bitvy a musí přesně odpovídat datu.
- **Mapa.** Podrobnosti se stahují od přiblížení 7 pro viditelné fronty. Poslední živé hlášení sdílí mapa s přehrávačem. Otevřený přehrávač si pamatuje až 14 vyžádaných dnů. Při krátkém posunu ploché mapy stačí posunout vrstvu jako celek. Při změně měřítka, náklonu, rozměrů či obsahu a po skončení pohybu se přepočítá projekce.

## Jak měření zopakovat

Z kořene repozitáře sestavte obě verze v režimu Release. Adresář `/tmp/geo-reference` v příkladu obsahuje samostatné předchozí sestavení. Při opakování zvolte nové výstupní adresáře a dvě dostupná logická CPU. V průběhu měření nespouštějte současně další testy.

```bash
dotnet build WorldSim.slnx -c Release
export DOTNET_PROCESSOR_COUNT=2
base=/tmp/geo-reference/src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll
taskset -c 0,1 python3 scripts/check-performance.py /tmp/fronts \
  --reference-cli "$base" --cases world:125 global:31 control:125 coalition:125 \
  --workers 2 --checkpoint-every 14 --min-contact-pairs 30
taskset -c 0,1 python3 scripts/check-performance.py /tmp/fronts-long \
  --reference-cli "$base" --cases global:125 --workers 2 --checkpoint-every 14
taskset -c 0,1 python3 scripts/check-performance.py /tmp/fronts-reload \
  --reference-cli "$base" --cases coalition:38 --workers 2 1 \
  --checkpoint-every 7 --verify-reload 19 --min-contact-pairs 20
cd web
npm ci
npm run build
npm run bench:fronts -- --layout-only
taskset -c 0,1 npm run bench:fronts
```

Pro srovnání HTTP spusťte stejný skript i s proměnnou `WORLDSIM_TEST_SERVER` nastavenou na absolutní cestu k referenčnímu souboru `WorldSim.Server.dll`. Skript používá vlastní dočasný svět na místním portu 5097. Samostatná volba `--layout-only` nepotřebuje server.

## Výsledky

Měření v Linuxu používá .NET SDK 11.0.101 a Node.js 26.15.1. Každá dvojice simulací má stejné semeno 42, data a stejná dvě logická CPU. Starší a novější sestavení se střídají po dnech, první se mění v pořadí A, B, B, A. Šipka vede od staršího k novějšímu sestavení. Při opakování uvádíme pro každé sestavení medián dané veličiny, včetně mediánu jednotlivých P95. Celkový čas a alokace obsahují i první týden a měsíční uzávěrky. Medián a P95 dne tyto kroky vynechávají. Alokace jsou součtem objemu přidělené paměti, špička RSS zachycuje rezidentní paměť procesu.

| Scénář | Dnů | Dvojic | Celkem (s) | Medián dne (ms) | P95 dne (ms) | Alokace (MB) | Špička RSS (MiB) |
|---|---:|---:|---:|---:|---:|---:|---:|
| `control` | 125 | 1 | 14,12 → 12,72 | 20,9 → 20,3 | 110,4 → 87,0 | 1 217,5 → 1 216,6 | 635 → 633 |
| `world` | 125 | 3 | 28,19 → 28,18 | 125,5 → 118,8 | 329,7 → 340,6 | 3 229,5 → 3 084,1 | 757 → 743 |
| `global` | 31 | 3 | 13,02 → 12,55 | 186,1 → 187,3 | 381,3 → 375,0 | 1 499,0 → 1 473,1 | 504 → 501 |
| `global` | 125 | 3 | 35,84 → 35,38 | 171,6 → 165,3 | 417,5 → 475,6 | 6 729,7 → 6 623,2 | 739 → 773 |
| `coalition` | 125 | 1 | 76,88 → 79,71 | 565,7 → 521,9 | 872,1 → 981,1 | 10 453,4 → 10 074,9 | 913 → 915 |
| `coalition` | 38 | 1 | 19,34 → 17,90 | 239,2 → 222,0 | 900,1 → 653,3 | 1 718,9 → 1 663,7 | 659 → 644 |

Ve všech 12 dvojicích souhlasí konečný otisk světa, 75 průběžných otisků i kalendář 1 131 denních kroků. Obě zkoušky `coalition` vykázaly za celkem 163 dnů shodné počty sil, front a operací. Ve 125denním běhu bylo v jednom dni až 126 bojujících front. Maximum dvojic států v přímém kontaktu bylo 90. Nejméně 30 dvojic bojovalo 106 dnů v řadě. V kratší kontrole se stejný výsledek zopakoval i po obnově 19. dne a při přepnutí ze dvou logických procesorů na jeden.

Alokace denních kroků klesly ve všech těchto případech. V `world` se medián alokací běžného dne snížil z 20,30 na 19,00 MB. U velké koalice ubylo za 125 dnů 378,5 MB alokací a běžný den trval o 7,7 % méně. Celý běh koalice trval o 3,7 % déle. U delšího `global` se zvýšila i špička RSS o 4,6 %.

Časy pomalých dnů kolísaly. Jedna dvojice z dvanácti překročila výchozí toleranci 20 %. Při třetím `global:31` vzrostl P95 z 357,3 na 464,1 ms (+29,9 %). Z 23 běžných dnů rozhoduje druhý nejpomalejší. Ve všech třech prodloužených bězích `global:125` prošly všechny limity beze změny. U každé dvojice rozhoduje šestý nejpomalejší den ze 114. Rozdíly P95 byly +19,9 %, +5,8 % a −15,4 %. Výsledky popisují konkrétní zátěž a stroj.

### Samotný výpočet na frontě

Doplňkové lokální měření používá 601 hlášení z prvních 180 kroků World 2000 s `EventSeed` 2000. Měří čisté výpočty nad již sestavenými hlášeními na jednom logickém CPU s `DOTNET_TieredCompilation=0`. Po 80 zahřívacích průchodech následuje sedm sérií. Uveden je medián času a alokací vlákna na hlášení obou stran dohromady. Všechna opakování měla shodné kontrolní součty.

| Výpočet | Průchodů v sérii | Čas (µs) | Alokace (B) |
|---|---:|---:|---:|
| Rozmístění útvarů (`Deploy`) | 110 | 7,37 → 4,97 | 6 628 → 4 504 |
| Ohrožení a zajetí účastníků (`Exposure`, `Surrendered`) | 270 | 6,88 → 2,77 | 2 128 → 569 |
| Rozdělení sil mezi úseky (`Distribute`) | 500 | 0,34 → 0,13 | 722 → 140 |

Měření používá skutečné počty vojáků, délky front a předchozí hlášení. Při izolovaném volání `Deploy` je hlavní směr na úseku 0. U `Distribute` jsou pevné směry 0 a 1 a koeficienty soustředění 0,6 a 1,3. Pro výpočet ohrožení má každý účastník vlastní počet přítomných vojáků podle hlášení. Na výsledku celého dne se dále podílejí přesuny, zásobování, letectvo, ekonomika a ostatní oblasti hry.

## Mapa

Při vysoké hustotě značek stačí pro vyřazení části nevhodných míst jediný přístup do mřížky po osmi pixelech. Mřížka se používá od 48 útvarů a zabírá nejvýše 256 KiB. Označuje se jen vnitřek nepřípustné plochy. Na okrajích zůstává přesná kontrola odstupů a stejné pořadí při seskupení. Kotva útvaru zůstává na místě.

Kontrola 2 083 denních hlášení ze tří ročních běhů uvedených v [kalibraci](calibration/front-deployment.md) použila rozměry 1 440 × 900, 390 × 844, 320 × 640 a 844 × 390. Porovnává samotný výpočet značek v Node.js s pevným prostorem pro ovládání, bez vykreslení prohlížečem. Všech 8 332 rozložení se shodovalo včetně členů skupin. Každý bod uvnitř výřezu dostal vlastní nebo skupinovou značku, žádné dvě značky se nepřekrývaly. Medián průměrného času na rozložení ze sedmi průchodů byl 37,2 → 30,6 µs. Při soustředění 600 útvarů do stejné oblasti klesl čas na 320 × 640 z 5,62 na 2,35 ms a na 1 440 × 900 ze 7,53 na 2,00 ms.

### Pohyb a přehrávání v prohlížeči

Při otevření světa bez přiblížení nepřišel žádný požadavek na rozmístění ani na modul značek. Po výběru fronty v Tigrayi následovaly tři posuny myší o 130 × 30 pixelů a zpět, vždy po 32 krocích v každém směru. Mapa zůstala v oblasti, pro kterou již měla úplnou geometrii. Pak pozorovatel otevřel historii, přešel sedmkrát na předchozí den a sedmkrát zpět a vrátil se do živého pohledu.

Mediány tří lokálních měření v Chromiu při rozlišení 1 440 × 900 se softwarovým vykreslením a omezením animací sledovaly následující hodnoty. Doby měřené uvnitř výpočtu rozmístění nezahrnují překreslení mapy ani čekání na data.

| Měření | Před úpravou → po úpravě |
|---|---:|
| Přepočty rozmístění při třech posunech | 198 → 27 |
| Celkový čas těchto přepočtů (ms) | 65,7 → 15 |
| Předání geometrie front kartografické vrstvě při posunech | 3 → 0 |
| Přepočty rozmístění během 14 změn dne | 32 → 22 |
| Celkový čas přepočtů během 14 změn dne (ms) | 8 → 3,6 |
| Stažená hlášení od výběru fronty po návrat | 10 → 8 |
| Komprimovaná těla těchto odpovědí (B) | 17 144 → 13 696 |

Přehrávání tak stáhne každé z osmi různých hlášení jednou. Při změně dne se podklad fronty aktualizuje vždy, když se změní denní hlášení.

## Současní pozorovatelé

Skript `web/tests/bench-fronts.mjs` vytvoří svět, posune ho na 1. února 2000 a zahřeje server i spojení. Pro každou zátěž provede 12 skupin po 20 souběžných HTTP požadavcích na místním počítači. Odpovědi se kontrolují po dokončení celé skupiny, včetně data, totožného obsahu pro stejný dotaz a počtů vojáků v úsecích. Pro každou skupinu se bere 19. nejrychlejší odpověď z 20. Tabulka uvádí medián z těchto P95 a poté medián ze tří spuštění každého sestavení v pořadí A, B, B, A, A, B. Těla odpovědí byla komprimována pomocí gzip.

| Dotazy | P95 před úpravou (ms) | P95 po úpravě (ms) | Těla 240 odpovědí v každé verzi (B) |
|---|---:|---:|---:|
| Živý den, všichni na stejné frontě | 16,90 | 16,82 | 365 040 |
| Archiv, jedna společná fronta a nový den v každé skupině | 39,64 | 15,92 | 364 260 |
| Archiv, více front a nový den v každé skupině | 33,63 | 33,23 | 376 685 |

Největší rozdíl je u společného prohlížení historie jedné bitvy. Při rozdělení mezi různé fronty měla starší verze rozsah 26,61 až 57,33 ms a novější 26,49 až 33,58 ms. Z těchto měření nelze vyvodit obecné zrychlení všech dotazů.

Samostatná kontrola načetla 104 dalších hlášení různých front a dnů, více než kapacitu serverové mezipaměti. Po opětovném načtení se původní živá i archivní data shodovala. Při posunu sdíleného světa na 2. února zůstalo otevřené přehrávání na 1. únoru. Po jeho zavření se načetl stav ke 2. únoru a po dalším kroku se detail zvoleného útvaru přepnul na 3. února. Za celý průchod prohlížeč stáhl pro každý z těchto dnů po jednom hlášení.

## Zobrazení obsazeného území

Předchozí tabulky popisují optimalizaci před doplněním šrafování. Nové měření porovnává stejný základ `db8b18d` se sestavením `efa400a`, v němž živá i archivní hlášení obsahují také údaje o územní kontrole. Mezi těmito dvěma měřeními se nezměnila pravidla simulace. Výpočty poloh a záboru v prohlížeči sdílejí jeden průřez souší pro každý obrys regionu a denní profil fronty. Posun kamery uvnitř regionu tento průřez nemění.

Při opakování HTTP testu ve stejném pořadí vyšly tyto mediány. Mezi běhy se lišilo zatížení počítače. Srovnávat je proto vhodné dvojice v rámci jednotlivých tabulek.

| Dotazy po 20 pozorovatelích | Výchozí P95 (ms) | P95 s kontrolou území (ms) | Komprimované odpovědi za 12 skupin (B) |
|---|---:|---:|---:|
| Živý den na jedné frontě | 13,59 | 12,97 | 365 040 → 378 000 |
| Archiv jedné fronty | 45,25 | 23,90 | 364 260 → 377 280 |
| Archiv více front | 34,60 | 26,36 | 376 685 → 389 675 |

U stejné fronty přibylo na jedno hlášení po kompresi 54 B. Nejpomalejší ze tří nových měření společného prohlížení archivu mělo P95 36,08 ms, nejrychlejší ze tří výchozích 34,21 ms. Rozsahy se překrývají.

Stejný postup v Chromiu jako výše dal tyto mediány ze tří průchodů. Časy ve sloupcích pro rozmístění zahrnují výpočet poloh popisků a skupin, samotná kresba a přenos dat se měří zvlášť.

| Úloha | Výchozí sestavení | Se šrafováním |
|---|---:|---:|
| Výpočty rozmístění při třech taženích | 198 | 26 |
| Součet časů rozmístění při tažení | 65,7 ms | 20,0 ms |
| Nová odeslání linie vykreslovacímu vláknu při tažení | 3 | 0 |
| Výpočty rozmístění při 14 změnách dne | 32 | 22 |
| Součet časů rozmístění při změně dne | 8,0 ms | 10,9 ms |
| Počet stažených hlášení za celý průchod | 10 | 8 |
| Hlášení po kompresi | 17 144 B | 14 055 B |

Pro oddělení nákladů samotného šrafování proběhl ve stejné hře a prohlížeči další test. V každém ze čtyř bloků proběhly tři průchody po 14 změnách dne. Vrstva byla postupně vypnutá, zapnutá, zapnutá a vypnutá. Medián celého průchodu včetně obsluhy ovládacích prvků a čekání na zobrazení byl 4,34 s bez vrstvy a 4,44 s se zapnutou vrstvou. Rozdíl 2,1 % je menší než rozdíly mezi jednotlivými opakováními. Výpočet rozmístění zabral v mediánu 6,05 a 5,10 ms, měření rozměrů prvků 6,40 a 10,45 ms. Časy celého průchodu nelze zaměňovat za trvání jednoho snímku nebo kroku simulace.

Při 40 cyklech přiblížení přes prahy vrstev se pro tentýž den a region stáhlo jediné hlášení. Po skrytí vrstvy nezůstal aktivní žádný její obslužný program pohybu ukazatele. Ve 164 zkouškách výběru na osmi velikostech obrazovky zůstaly poloha útvaru, štítek a panel podrobností viditelné bez vzájemného překrytí.

## Změny hranic

Při sestavení atlasu se navazující hrany mezi stejnými regiony spojí do úseků a uloží po státech. Prohlížeč je vyžádá až při skutečné změně státní příslušnosti regionu. Běžný postup vojsk další soubory nevyžaduje. Při přehrávání se v paměti drží nejvýše 12 naposledy použitých souborů. Kontrola při sestavení porovnává hranice 198 výchozích států a 109 699 hran regionů s původní geometrií. Test přehrávání zahrnuje dva po sobě jdoucí převody regionu. Při přechodu přes obě data a zpět se každý ze tří dotčených souborů stáhne právě jednou.

## Zátěž po doplnění historie hranic

Po doplnění historie převodů území následovaly ještě tři dvojice běhů scénáře `coalition:125`. V každé dvojici jsme porovnali `db8b18d` s `9ad38d2` na stejných dvou logických CPU. Po obnovení cloudového počítače se změnilo prostředí, proto výsledky uvádíme odděleně od předchozích dvanácti dvojic. Pro opakování použijte stejnou proměnnou `base` a nastavení procesorů jako výše.

```bash
for run in 1 2 3
do
  taskset -c 0,1 python3 scripts/check-performance.py "/tmp/fronts-final-$run" \
    --reference-cli "$base" --cases coalition:125 --workers 2 \
    --checkpoint-every 14 --min-contact-pairs 30 --min-contact-days 90
done
```

| Pokus | Celkem (s) | Medián dne (ms) | P95 dne (ms) | Alokace (MB) |
|---|---:|---:|---:|---:|
| 1 | 89,46 → 87,68 | 515,5 → 525,1 | 1 162,7 → 1 111,1 | 10 361,9 → 10 073,8 |
| 2 | 100,06 → 94,91 | 719,1 → 676,1 | 1 016,9 → 928,4 | 10 360,1 → 10 078,9 |
| 3 | 88,65 → 96,50 | 637,2 → 645,4 | 1 129,7 → 1 160,1 | 10 361,8 → 10 073,4 |
| Medián | 89,46 → 94,91 | 637,2 → 645,4 | 1 129,7 → 1 111,1 | 10 361,8 → 10 073,8 |

Každý pokus splnil všech sedm výkonnostních limitů. Shodovalo se 24 průběžných otisků a všechny tři konečné stavy, kalendáře i denní počty sil, front a operací. Alespoň 30 dvojic států bylo ve styku 106 dnů v řadě. Nejvíce současně bojovalo 126 front.

Celkové alokace klesly v každé dvojici o 281 až 288 MB. Špička RSS se v mediánu změnila o méně než 1 MiB. Součet časů všech tří pokusů byl 278,18 → 279,08 s (+0,3 %), medián celkového času vzrostl o 6,1 %. Rozptyl časů je příliš velký na závěr o spolehlivém zrychlení celé simulace.
