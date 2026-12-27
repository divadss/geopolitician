# Výkon běžícího světa a válečných scénářů

[Jednotky na frontách](PERFORMANCE-WAR-FRONTS.md) sledují výpočet boje po úsecích, načítání hlášení více hráči a práci mapy při pohybu a přehrávání.

[Válka 198 států](PERFORMANCE-WAR-COALITIONS.md) měří dvě koalice v jediném konfliktu a kontroluje účast států každý den.

[Měření přesunů, zásobování a letectva](PERFORMANCE-WAR-CORRIDORS.md) zahrnuje kontrolní otisky během roku a porovnání počtu pracovníků.

Předchozí [měření tras a aktualizací](PERFORMANCE-WAR-ROUTING.md) porovnává výkon při shodných pravidlech říční přepravy.

Podrobný postup pro roční běh včetně říční přepravy a ověření klientských aktualizací uvádí [měření velké války](PERFORMANCE-WAR-YEAR.md).

## Opakovatelné ověření

Po sestavení Release spusť z kořene repozitáře následující příkazy. Každý běh potřebuje nový výstupní adresář. První příkaz s Pythonem použij před další změnou výpočtů, druhý po novém sestavení.

```bash
dotnet build WorldSim.slnx -c Release
export DOTNET_PROCESSOR_COUNT=2
taskset -c 0,1 python3 scripts/check-performance.py /tmp/world-before
taskset -c 0,1 python3 scripts/check-performance.py /tmp/world-after --baseline /tmp/world-before
```

Výchozí semeno je 42. Argument `--cases control:125 world:125 global:31` vybírá scénáře a délky. Přímé měření konkrétního konfliktu podporuje také všechny ostatní případy z `war-series`.

```bash
dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll profile-war data/scenarios/00-world.json pacific 42 125
```

Každý scénář začíná vytvořením světa se všemi zeměmi. Po počátečních vyhlášeních války běží standardní denní krok včetně událostí a případného míru. Kontrolní scénář ponechává i přirozeně vzniklé konflikty. SHA-256 pokrývá celý serializovaný konečný WorldState. Pro tento výpočet se klíče slovníků řadí ordinálně. Pořadí polí, událostí, jednotek a číselné hodnoty se zachovávají.

Skript selže při jiné kontrolní hodnotě, chybějících dnech nebo překročení tolerance. Výchozí relativní tolerance 20 % platí pro celkový čas, alokace, špičku rezidentní paměti, medián času i alokací běžných dnů po prvním týdnu, P95 času těchto dnů a průměr měsíčních uzávěrek. Změnit ji lze pomocí `--tolerance`. Počty vojenských operací se srovnávají přesně pro každý den. Pro porovnání použij stejný stroj a stejné zatížení. Čas GC je diagnostický. Řádky `detail.*` rozkládají vojenské fáze a do celkového času se podruhé nepřičítají.

## Rozsah úprav v pořadí implementace

| Etapa | Body | Změny a hranice platnosti |
|---|---|---|
| Měření | 1, 30, 40 | Časy jednotlivých vojenských činností, kontrola výkonu a výsledného stavu v běžném světě i ve válce. |
| Námořní síť | 31, 32, 37 | Dijkstrův strom pro každé výchozí kotviště. Jedna síť uchovává nejvýše 256 stromů a 65 536 tras. Hlídky sdílejí vzdálenosti od domácích přístavů. Přístup k cizím základnám se kontroluje při nasazení. Evidence ztrát používá index událostí a sestaví změněnou řadu léčených vojáků jednou. |
| Pohyb | 33, 34, 35, 38 | Přehledy podle armády, fronty, mise a regionu. Úspěšné pochody a návraty se sdílejí při stejném počátku, cíli, mobilitě a oprávnění. Opakované hledání používá pracovní paměť vlákna. Výběr letišť a přístavů odděluje pevné podmínky od aktuální kapacity a povolení. |
| Poloha | 36, 2, 3, 5 | Letadla jsou indexována podle základny. Vzdálenosti k pevným cílům se sdílejí v daný den, poloha plujícího cíle se vyhodnocuje zvlášť. Scénář sdílí rejstřík zemí, regionů a vlastníků. Kontrola území zůstává dynamická. |
| Paměť a uložení | 11–15 | Dočasná pole turistiky se pronajímají z ArrayPool. Ekonomická časová řada používá perzistentní strom ImmutableList a sdílí starší části mezi stavy. Měsíční výkazy mají vlastní stránky SQLite. Při čtení se kontroluje odpovídající země. Starší manifest lze dál přečíst. |
| Přenos | 19–21, 27, 39 | Rozdíly sdílených zemí, přesunů a značek se počítají pro konkrétní dvojici pohledů. Přibyly změny jednotlivých polí regionů, volba podrobností panelu a souhrn příčin úplných odpovědí. |
| Obchod | 4, 6–10 | Pevné parametry párů zemí se připravují podle scénáře. Indexy partnerů, výrobní profily a výsledky strukturálního výpočtu se používají znovu jen pro nezměněné vstupy. Nezávislé řádky kupujících vznikají souběžně. Společné příděly, cla, sankce, ceny a konečné zúčtování se vždy posuzují v původním pořadí. |
| Úložiště a diagnostika | 16–18 | Čtyři země na běžnou stránku a dvanáct výkazů na samostatnou stránku. Pro nezměněné výkazy se zachová komprimovaná stránka. Měří se špička RSS a kumulované pauzy GC. |
| Rozhraní | 22–26, 28, 29 | Dlouhá řada přichází s ekonomickým panelem. Při shodné předchozí historii se přenášejí pouze nové vzorky. Přehledy armád a politiky, porovnávání polí a nezměněné kolekce lze sdílet. Rozpočet mezipaměti zůstává 192 MiB, váha zahrnuje přesuny, délku tras i historii. |

## Smlouva živého pohledu

Klient může vyžádat `panel=basic`, `panel=economy` nebo `panel=politics`. Rozvoj používá politický panel kvůli názvům stran. Bez parametru zůstává úplný pohled. Klient se přihlásí k vnořeným změnám pomocí `X-Country-Fields: 1` a `X-Nested-Fields: 1`. Změny regionů se použijí jen při stejném pořadí identifikátorů. Změněná historie bez shodné předpony se nahradí celá. Při neplatném odkazu si klient vyžádá nový úplný pohled. Starší klienti dostanou původní formát.

## Kontrola na plném světě

Výchozí stav zahrnuje předchozí ekonomické změny v pracovním stromu. Sestavení Release použilo .NET 11, dva logické procesory na běh a semeno 42. Dvě samostatné dvojice CPU obsluhovaly scénář světové války a postupně scénáře kontroly a všech zemí proti USA. Časy zahrnují všechny kroky včetně měsíčních uzávěrek. Inicializace, vyhlášení války a závěrečný otisk jsou mimo měření. Jeden průchod každou variantou ukazuje i přirozený rozptyl systému.

| Scénář | Dnů | Celkem před → po | Medián dne | P95 dne | Průměrná uzávěrka | Medián alokací za den |
|---|---:|---:|---:|---:|---:|---:|
| Kontrolní svět | 125 | 18,66 → 16,95 s | 48,6 → 44,7 ms | 87,6 → 73,7 ms | 2,56 → 2,31 s | 8,7 → 8,3 MB |
| Světová válka | 125 | 161,95 → 120,72 s | 1 189 → 806 ms | 2 605 → 1 848 ms | 3,68 → 2,91 s | 271,6 → 210,9 MB |
| Všechny ostatní státy proti USA | 31 | 63,62 → 25,03 s | 483 → 546 ms | 572 → 598 ms | 4,38 → 3,97 s | 165,9 → 160,0 MB |

Denní statistiky vynechávají prvních sedm kroků a měsíční uzávěrky. U všech států proti USA se druhý krok zkrátil z 41,58 na 3,20 s. Nejvyšší pozorovaná RSS po denním kroku se změnila v kontrolním světě z 542 na 491 MiB, ve světové válce ze 743 na 803 MiB a u všech proti USA ze 468 na 501 MiB. Válečné scénáře tedy potřebovaly více rezidentní paměti i při menších denních alokacích.

U všech 281 dnů se porovnávaly datum, počty válek, účastníků, otevřených front, probíhajících bojů, formací, přiřazených a přesouvaných jednotek a mobilizovaných vojáků. Všechny hodnoty souhlasily. Úplný otisk se vyhodnotil na konci každého scénáře. Shoda se vztahuje na testované vstupy a období.

| Scénář | Shodný SHA-256 před a po |
|---|---|
| control | `EE745912AE6B743AB2C34259967D8596D12F410B927A9144255A968E275AB580` |
| world | `B28DACBCCEBBC5EFC9B320652D078F1EEA8A64B1897BC5FB7A8D433A4CD2A305` |
| global | `02B5E9047B519280E29FFDBDCE2B5E1DAC3F2F78435502F06132DDB40463B43B` |

Další kontrola běžného světa s výchozím semenem scénáře pokryla 366 kroků do 1. ledna 2001. Čas klesl z 33,22 na 32,26 s a celkové alokace z 5,87 na 5,63 GB. Původní i nové měření příkazem `profile` dalo SHA-256 `F58AC508357C991FB254025C281D62727047C6FA5C9F3351A6F0A2BDAFD5A978`.

## Dvacet připojených pozorovatelů

Server i klienti sdíleli dvě logická CPU. V každém případě se měřilo pět denních příkazů a jeden posun k dalšímu měsíci z 6. února. Tento poslední příkaz zahrnuje i zbývající dny února. Uvádí se medián pěti denních P95 od zadání příkazu po doručení, P95 měsíčního příkazu a medián součtu komprimovaných těl odpovědí všech klientů za den. Výchozí hodnoty pocházejí z předchozího měření ve stejném prostředí. Zátěž s 20 různými zeměmi používala dočasnou SQLite hru vytvořenou předchozí verzí, plný detail vybrané země a v novém běhu také vnořené změny polí.

| Pohled | Denní doručení před → po | Posun k březnu | Denní přenos |
|---|---:|---:|---:|
| 20 zemí, kontrolní svět | 457 → 357 ms | 6,08 → 5,89 s | 189 → 179 kB |
| 20 zemí, světová válka | 635 → 1 010 ms | 30,02 → 20,64 s | 922 → 273 kB |
| Sdílený přehled HTTP | 139 → 246 ms | 5,23 → 4,90 s | 164 → 164 kB |
| Sdílený přehled SignalR | 213 → 183 ms | 6,05 → 4,70 s | 164 → 164 kB |

Ve válce vyšel pro samotné požadavky HTTP po oznámení změny medián P95 245 → 171 ms. Většinu zhoršení celkového času způsobila část před doručením. Medián trvání denního příkazu vzrostl z 384 na 770 ms. U sdíleného přehledu HTTP se prodloužil i čas stažení po oznámení změny z 52 na 114 ms. Jde o krátké série, které zahrnují zahřívání serveru. Z těchto měření nelze vyvozovat stabilní zlepšení všech režimů.

## Opakování bez souběžného scénáře

U všech zemí proti USA se při měření obou verzí postupně na stejných dvou CPU změnil celkový čas z 52,22 na 22,10 s. Medián běžného dne klesl z 517 na 400 ms, P95 vzrostl z 602 na 611 ms. Konečný otisk souhlasil s předchozími běhy. Samostatný běh automatické kontroly stejného scénáře s podrobným profilováním prošel proti původnímu měření při výchozí toleranci. Zaznamenal 23,38 s kroků, 1,16 s pauz GC a špičku RSS 510 MiB.

U světové války se stejným semenem 2000 jako při testu HTTP byla samostatně ověřena také první dvě měsíční období. Délka byla 60 dnů, od 1. ledna do 1. března 2000. Celkový čas klesl z 45,45 na 30,42 s a P95 běžného dne z 3 220 na 846 ms. Medián běžného dne vzrostl z 316 na 412 ms. Všech devět denních kontrol včetně data, počtu aktivních bojů a mobilizovaných vojáků souhlasilo. Oba stavy měly SHA-256 `9CB1E090A830DB3945E8C779111B46BB343483B9C9936DF4F78F618AE26AB92A`.

V pěti dnech měřených u HTTP vyšel i bez SQLite a klientů medián 308 → 709 ms. Největší rozdíl byl v pohybu formací (177 → 438 ms) a ve fázi letectva a obnovy (82 → 239 ms). Zrychlení dlouhého běhu pramení zejména z menších špiček. Pro další ladění je důležité sledovat odděleně 2.–6. únor a dny s velkým množstvím výpočtů tras. Tato měření sama neurčují příčinu rozdílu mezi jednotlivými dny.
