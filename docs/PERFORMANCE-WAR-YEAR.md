# Výkon velké války v průběhu jednoho roku

Zkouška používá celý svět, denní krok se zapnutými událostmi a běžné měsíční uzávěrky. Zásah do simulace nastává při vyhlášení konfliktu. I pokud válka skončí, měření pokračuje do zadaného počtu dní. Prvních 365 kroků od 1. ledna přestupného roku 2000 končí 31. prosince.

## Jak měření zopakovat

```bash
dotnet build WorldSim.slnx -c Release
python3 scripts/check-performance.py .local/rocni-beh --seed 42 --cases control:125 global:31 world:125 world:365
cd web
node tests/bench-observers.mjs --countries
node tests/bench-observers.mjs --countries --steps=25
node tests/bench-observers.mjs --countries --war
node tests/bench-observers.mjs --countries --war --verify --steps=2
node tests/bench-observers.mjs --push --war --steps=2
```

Každý výstupní adresář musí být nový. Pro další měření se stejnými pravidly přidejte `--baseline .local/rocni-beh`. Skript porovná otisk světa, kalendář kroků a dobu i alokace. Denní medián a P95 vynechávají prvních sedm kroků a uzávěrky. Celkový čas započítává všechny kroky. Nástroj zaznamená i čítače tras do samostatného CSV. Podrobné časy `detail.deploy.*` jsou součástí času nasazení a nesčítají se znovu s nadřazenými fázemi.

Webová zkouška měří 20 souběžných pozorovatelů s různými vybranými státy, pět kroků a jednu měsíční uzávěrku. Probíhá na lokálním serveru a v nové databázi. Parametr `--days=N` posune počáteční snímek před úvodním příkazem měsíce. Režim `--verify` kontroluje po každé vlně klientské sloučení s úplným pohledem včetně výběru země. Dodatečné dotazy ovlivňují následné zahřátí mezipaměti, proto měřte latenci odděleně. Zkouška s přepínačem `--push` místo `--countries` kontroluje společný přehled.

Limit souběžných výpočtů serveru určuje `LiveViews:MaxConcurrentBuilds` (výchozí hodnota 20, rozsah 1–64). Stejný požadavek sdílí jeden výpočet. Při překročení limitu se čeká asynchronně. Během odesílání dat po síti je místo pro další výpočet volné.

## Co se změnilo

| Body | Změny |
|---|---|
| 1–5 | Nasazení si připraví pozice jednotek, zálohy jednotlivých druhů vojsk, obsazené mise, oddíly odloučené od mateřské jednotky a počty na frontách. Při vyslání oddílu aktualizuje jen příslušné záznamy. |
| 6–9 | Výpočet volného místa respektuje změny v seznamu jednotek. Přepravená zátěž se sčítá průběžně. Doplňování mateřských útvarů používá prioritní fronty. Návraty a slučování zachovávají pořadí při jednorázovém zhuštění seznamu. |
| 10–12 | Při více cílech se pro daný den a sadu povolení označí souvislá území od příjemce. Pro jediný cíl stačí zpětné vyhledávání plánovače. Nepřátelský cíl lze napadnout bez práva dalšího průjezdu. Nedostupné dvojice odpadají před plánováním přesunu i při opakovaném hledání objížďky. |
| 13–15 | Místní obránci kryjí poptávku bez pochodu. Pokryté fronty se dál započítávají při dělení první vlny. Síť dostane hrany pro skutečně využitelné zdroje, rezervace opravují dotčené cesty. |
| 16–20 | Přehled nalodění rozlišuje přesun k terminálu, nakládku, plavbu, vylodění a návrat. Zachovává omezení pro vojáky, náklad i neúplné zásilky. Při odjezdu se příslušná skupina odečte ze shromaždiště. |
| 21–24 | Opakovaně se využívá itinerář příjezdu, dostupnost výchozích terminálů, vlastnosti doprovodu a denní výpočet podpory operace. Nová rezervace mění další nabídku míst. |
| 25–28 | Pozorování se člení podle protivníka. Hlášení partnerů se indexují podle původce a cíle. Důvěra se vyhodnotí jednou pro dvojici. Výběr uchovává nejvýše 100 unikátních hlášení ve stabilním pořadí. V dalších konfliktech téhož účastníka se pořadí v rámci dne aktualizuje průběžně. Vyhodnocený cíl se z výběru odebere. |
| 29–32 | Pevná i pohyblivá stanoviště používají prostorový filtr. U plujícího cíle se pás rozšíří o uraženou část oblouku. O zásahu rozhoduje přesná vzdálenost. Výsledky pro stejnou polohu a složení flotily platí v daném dni. |
| 33–35 | Bojiště sdílejí soupis techniky po přesunech. Připravenost používá stejnou množinu přítomných jednotek jako přidělení výzbroje. Účast při ztrátách se vyhledává podle regionu a státu. |
| 36–38 | Ztráty a dezerce upravují společný seznam jednotek daného státu. Léčení zachovává pořadí případů včetně výměn zajatců a dávky se sestavují najednou. Od 32 aktivních střetů běží nezávislé výpočty na nejvýše čtyřech vláknech. Čerpání zásob, změny front a události stále probíhají v původním pořadí. |
| 39–44 | Úseky mají číselné klíče, hledání znovu využívá pracovní seznamy, nabídka a poptávka jsou v polích. Regionální přítomnost vzniká jediným průchodem. Nezměněné záznamy lze sdílet, vlastnosti jednotek se určují jednou pro celý plán. |
| 45 | Časování rozlišuje přípravu, střídání, cestu, slučování, poptávku, pozemní plán, odeslání, přidělení a návraty. Čítače rozlišují vyhledání, zásah v paměti, pokrytou a nedosažitelnou frontu a časově rozlišené hledání. |
| 46–50 | Server sdílí rozdíl základních řádků a opraví výběr staré i nové země. Při zobrazení značek zná index výběru. Souběžné výpočty různých pohledů mají společný limit. Diagnostika správce odděluje čekání od času práce a alokací. Lokální zátěžový test umí založit válečný scénář a ověřit jednotlivé pohledy. |

## Říční přeprava a shoda

Původní směrování ukládalo náklady úseku podle druhu mobility. Doba přepravy po řece ale závisí také na hmotnosti kolony a na zbývající kapacitě obou překladišť a plavebního úseku. Výběr nyní posuzuje skutečně vysílaný počet vojáků. Při změně nákladu nebo rezervaci říční kapacity znovu vyhodnotí i dříve zamítnuté plavby. Změna ceny opraví vyhledávací strom a zneplatní uložené trasy. Přeprava v opačném směru sdílí kapacitu.

Pro oddělení účinku opravy se porovnávají dva páry. V prvním zůstávají původní pozemní plánovač i výpočet řek. Ve druhém slouží jako reference původní simulace s opravou řek, která při změně zatížení zahazuje celý dotčený strom. Otisk SHA-256 pokrývá celý serializovaný stav světa včetně pořadí událostí. Úplná shoda se vyžaduje vždy uvnitř páru.

## Měření oproti commitu `366010a`

Linux x64, .NET 11 Release, semeno 42, párové běhy se dvěma logickými procesory pro každou verzi. Pro kontrolu a scénář proti USA uvádíme průměr dvou párových běhů s prohozenými procesory. Světová válka je jeden pár ročních běhů a jeho úvodních 125 dní. Výkon závisí na zatížení hostitele. Množství práce závisí i na průběhu konfliktu. U světové války jde proto o srovnání skutečných průběhů v obou verzích. Čas zahrnuje běžný denní výpočet, bez vytváření světa, exportu a kontrolního otisku. Alokace jsou celkové objemy přidělené paměti, nikoli rezidentní paměť.

| Scénář | Celkem (s) | Medián dne (ms) | P95 dne (ms) | Alokace (GB) | Maximum RSS (MiB) |
|---|---:|---:|---:|---:|---:|
| Kontrola, 125 dní | 17,78 → 17,45 | 46,5 → 45,8 | 80,7 → 74,8 | 1,96 → 1,92 | 477 → 479 |
| Všechny státy proti USA, 31 dní | 23,85 → 22,88 | 490,4 → 435,5 | 603,0 → 531,6 | 4,94 → 4,53 | 476 → 479 |
| Světová válka, 125 dní | 111,53 → 94,29 | 783,4 → 689,8 | 1589,4 → 1264,5 | 23,14 → 16,67 | 763 → 708 |
| Světová válka, 365 dní | 609,59 → 504,65 | 1819,7 → 1431,4 | 2701,2 → 2149,9 | 127,42 → 86,46 | 1026 → 887 |

Z ročního běhu připadá na pohyb 369,03 → 332,57 s, na letectvo a zotavení 107,34 → 57,02 s a na pozemní boj 73,72 → 70,06 s. U krátkého scénáře 201 konfliktů odhalila první zkouška pomalejší průchod sítí a opakované sestavování hlášení. Tabulka uvádí nové měření po odstranění této režie. Maximum RSS je nejvyšší denní vzorek rezidentní paměti. Při ročním párovém měření měl každý proces samostatnou dvojici logických procesorů, na dalším procesoru probíhala kontrola sestavení a testy.

Kontrola bez vynucené války i scénář všech států proti USA se shodují s původní verzí. V roční světové válce při původním směrování souhlasí otisky ve dnech 125, 180, 270 a 365 i osm ukazatelů za každý den. S opravenými řekami odpovídá výsledek po 125 a 365 dnech referenci obsahující pouze opravu řek. První rozdíl v denních počítadlech oproti původním pravidlům nastal 45. den, kdy bylo evidováno 2 371 místo 2 370 útvarů. Po 365 dnech bylo aktivních 11 front místo 9. Zkouška nezaručuje stejný výsledek pro všechna semena a všechny scénáře.

Roční scénář dosáhl nejvýše 39 účastníků a 24 aktivních front. Na konci roku se v opravené verzi účastnilo válek 25 zemí oproti původním 24. Pro samostatnou kontrolu paralelního vyhodnocení jsme v diagnostickém sestavení snížili práh z 32 střetů na jeden. Ve scénáři všech států proti USA se po 31 dnech shodoval výsledný otisk s původním sestavením i všech osm denních počtů. Tato zkouška ověřuje výsledek, neměří škálování na více jádrech.

| Pravidla | SHA-256 po 365 dnech |
|---|---|
| Původní směrování | `FCD99A1A374C9079661ADC6B1D85EEE6BE04803ABF58017A769A4AFD947BBFE8` |
| Opravené řeky | `40EF02BB9B1A4D10AF08AAF3B4736495B4A3767E5E122FC152851E3E9B931C6A` |

### Pozorovatelé

Webová zkouška zachovává výchozí semeno scénáře 2000. Tabulka uvádí průměr dvou měření s prohozenými procesory v milisekundách. Každé měření udává medián P95 z pěti vln dvaceti klientů. Sloupec HTTP měří samotnou odpověď na dotaz po změně. Celá odezva zahrnuje příkaz, simulaci, oznámení a načtení. Poslední dva sloupce ukazují průměr časů obou uzávěrek.

| Scénář | Denní HTTP | Celá denní odezva | Měsíční HTTP | Celá měsíční odezva |
|---|---:|---:|---:|---:|
| Kontrola | 264,5 → 374 | 366 → 573 | 646,5 → 985,5 | 5053 → 6652 |
| Světová válka | 311,5 → 233,5 | 1215 → 1093 | 704,5 → 599,5 | 21784,5 → 20055 |

Při kapacitě 20 vyšlo P95 čekání na volný výpočet v obou párech 0,00 ms. Při kapacitě dvou a osmi výpočtů dosáhlo v kontrolním světě stovek milisekund. Zkrácení fronty neodstranilo zpomalení HTTP v krátkém kontrolním běhu. Ve válečném scénáři se průměrná celá denní odezva zkrátila o 10 %, samotné načtení o 25 %.

Pro rozlišení vlivu zahřátí jsme zopakovali kontrolu ve dvou samostatných párech po 25 denních krocích. Po vynechání prvních pěti vln vychází HTTP na 178,5 → 188,5 ms a celá odezva na 294,5 → 297 ms. Rozdíly mezi jednotlivými páry byly větší než rozdíl průměrů. Po uzávěrce se ale HTTP zpomalilo v obou párech, v průměru z 536,5 na 991,5 ms. Celá měsíční odezva činila 4 104 → 4 286,5 ms. Příčina zbývajícího zpomalení po uzávěrce není potvrzena.

Při samostatné kontrole dvou denních kroků a jedné uzávěrky se všech 60 aktualizací po sloučení klientem shodovalo s úplnou odpovědí serveru. Požadavky s nezměněným tokenem vracely 304. Další zkouška se 20 odběrateli SignalR ověřila shodu tokenů a sloučení společného přehledu s úplným pohledem po dvou dnech a uzávěrce.

### Regresní test vylodění

V samostatném testu vyhlášení války USA proti Rusku původní i opravená verze po 100 dnech ještě připravovaly vylodění. Expedice změnila cíl a zahájila boj 139. den. Test vyžaduje vybavený konvoj do 100 dní a vylodění do 180 dní. Kontroluje datum přemístění, skutečné přiřazení vybaveného oddílu k frontě, námořní kontakt a obnovitelnost stavu. Tato lhůta platí pouze pro uvedený test.
