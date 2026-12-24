# Trasy, letecké cíle a aktualizace pro 20 pozorovatelů

Srovnání vychází z commitu `1a25b1f`. V obou variantách je zapnutá dřívější oprava říční přepravy. Scénář, pravidla, pořadí vyhodnocení příkazů i formát JSON zůstávají stejné.

## Rozsah úprav

| Bod | Co se počítá a kdy |
|---:|---|
| 1 | Graf sdílí základní dobu jízdy po jednotlivých směrech podle mobility. Souběžné spoje mají vlastní záznamy. Úseky s časovým omezením se pro zadané datum přepočítají. |
| 2 | Kolony se stejnými právy sdílejí kontrolu průjezdnosti v daném dni. Zohlední se druh vojska, mobilita i režim soustředění. |
| 3 | Plánovač si pamatuje nalezenou i zamítnutou objížďku. Změna rezervací nebo vytížení řek vyvolá nové hledání. |
| 4 | Shodná tranzitní oprávnění dovolují sdílet plánovač. Oddělené zůstávají zásahy do směru cesty, cíle, podmínek či platnosti oprávnění. |
| 5 | D* Lite ukládá náklady a stav navštívených vrcholů v blocích po 32 regionech, které vznikají podle potřeby. |
| 6 | Časové A* sdílí v rámci jednoho hledání vzdálenost do cíle a cenu hrany. Přetížení závisí na čase příjezdu a vyhodnocuje se zvlášť. |
| 7 | Změnu vytížení překladiště sledují oba konce říčního úseku. Jiná hmotnost kolony vyžaduje kontrolu i dříve zamítnutých plaveb. |
| 8 | Každý rezervovaný region má jedno pole pro čtrnáctidenní výhled. Skutečný průjezd dál čerpá denní kapacitu. |
| 9 | Přístavy a letiště sdílejí denní výpočet volné kapacity. Po další rezervaci nebo nakládce se kapacita přepočítá. |
| 10 | Po částečném nalodění se do pořadí uchazečů vrací jen změněné jednotky. Při shodě rozhodne původní pořadí. |
| 11 | Nasazení vyhledává podle bitvy a oblasti pozastavené fronty. |
| 12 | Křídla a obrana sdílejí geografické vzdálenosti k pevným a pohyblivým cílům. Zpravodajské informace zůstávají oddělené. |
| 13 | Výběr misí používá připravené dolety s tankováním i bez něj a jediný průchod signály protivníka. |
| 14 | Počet paralelních výpočtů zohledňuje nezávislé úlohy, počet účastníků i dostupné procesory. Horní mez jsou čtyři pracovníci. |
| 15 | Státy mohou připravovat plány souběžně nad stejným seznamem uzavřených oblastí. Přidělování kapacit a zápis událostí jsou postupné. |
| 16 | Hledání znovu využívá pracovní pole a prioritní fronty. Číslo průchodu odděluje staré hodnoty od aktuálních. |
| 17 | Plánování a pozorování cílů omezují dočasné kolekce a opakované průchody. |
| 18 | Výpočet kapacity terminálů používá dávky až 128 položek a SIMD se skalární variantou. Rezervace se odečítají před zaokrouhlením. |
| 19 | Server serializuje společné veřejné části změn jednou pro přesnou dvojici revizí. Detaily vybraných států se doplní zvlášť. |
| 20 | Diagnostika odlišuje simulaci uzávěrky, porovnání pohledů, zápis JSON a kompresi. Zátěžová zkouška vypisuje časy těchto fází. |

## Jak číst měření

Linux x64, .NET 11 Release, semeno 42, celý svět od 1. ledna 2000, zapnuté události a měsíční uzávěrky. Každá verze běžela na vyhrazené dvojici logických procesorů stejného hostitele. Během části ročního běhu probíhala na dalším procesoru kontrola sestavení a testy. Sdílený hostitel ovlivňuje časování. Kontrola bez vynucené války a scénář proti USA jsou průměry dvou dvojic s prohozenými procesory. U světové války jde o jednu dvojici a prvních 125 dní téhož ročního běhu.

Čas je součet volání `WorldEngine.Advance` včetně měsíčních uzávěrek. Založení světa, export a otisky se měří mimo něj. Medián a P95 běžného dne vynechávají prvních sedm kroků a uzávěrky. GB znamenají součet alokací za všechny kroky. RSS je nejvyšší denní vzorek rezidentní paměti. Při opakování porovnávejte obě verze na stejném stroji.

[Postup měření a příkazy](PERFORMANCE-WAR-YEAR.md#jak-měření-zopakovat) platí i pro tento běh. Podrobné měření navíc zaznamenává denní stav přes sondu `WarProbe` se stejným vyhlášením války jako v `WarSeries`. V přiloženém archivu lze spustit `python3 check.py` pro přepočet tabulek a kontrolu uložených výsledků.

## Světová válka

| Metrika za 365 dní | Původní verze | Nová verze | Změna |
|---|---:|---:|---:|
| Celkový čas kroků | 552,05 s | 396,97 s | −28,1 % |
| Medián běžného dne | 1 498 ms | 1 024 ms | −31,6 % |
| P95 běžného dne | 2 203 ms | 1 462 ms | −33,6 % |
| Průměr kroku s uzávěrkou | 4,07 s | 3,58 s | −12,1 % |
| Alokace | 86,59 GB | 79,72 GB | −7,9 % |
| Maximum RSS | 823 MiB | 872 MiB | +5,9 % |

Přesuny armád zabraly 348,97 → 195,53 s, letectvo a zotavení 63,55 → 63,06 s a výpočet bojů 75,00 → 77,03 s. Téměř celá úspora pochází z přesunů. Za celý rok se počet kolekcí druhé generace snížil ze 132 na 102. Na konci běhu měl proces RSS 810 → 833 MiB. Nižší celkové alokace tedy neznamenají menší potřebnou kapacitu operační paměti.

### Shoda stavu

V každém z 365 dní se shodují datum a počty válek, účastníků, aktivních front, front s bojem, útvarů, útvarů s misí, přesouvaných útvarů a mobilizovaných vojáků. Nejvýše bylo zapojeno 39 zemí a 24 aktivních front. Na konci roku zůstalo 25 zemí a 11 aktivních front. Následující otisky jsou společné pro obě verze i dříve uložený běh s opravenými řekami. Shoda se vztahuje na měřené scénáře a semeno.

| Den | SHA-256 serializovaného stavu světa |
|---:|---|
| 125 | `088BBCA6060204740E5CC5AD3A5AC78F1CEF81758A2F5BABAB05536A1704C5ED` |
| 180 | `7E1AD046243DCC7EB30191C18CEDD5EB39F47DB35AC8918325F7D0E6AFEB0CA0` |
| 270 | `E7A29583F98278CF479360C59C9B5ED7DEED8B9A140AB8B617CA3D5E31638814` |
| 365 | `40EF02BB9B1A4D10AF08AAF3B4736495B4A3767E5E122FC152851E3E9B931C6A` |

## Kratší běhy

| Scénář | Celkem (s) | Medián dne (ms) | P95 dne (ms) | Alokace (GB) | Maximum RSS (MiB) |
|---|---:|---:|---:|---:|---:|
| Kontrola, 125 dní | 18,01 → 17,97 | 47,7 → 46,6 | 77 → 74 | 1,92 → 1,92 | 491 → 491 |
| Všechny státy proti USA, 31 dní | 24,91 → 24,47 | 479,9 → 474,8 | 611 → 584 | 4,54 → 4,49 | 481 → 490 |
| Světová válka, prvních 125 dní ročního měření | 136,60 → 122,25 | 848,4 → 679,2 | 1 591 → 1 747 | 16,66 → 16,01 | 703 → 745 |
| Světová válka, samostatné opakování 125 dní | 99,15 → 81,13 | 713,0 → 568,9 | 1 372 → 988 | 16,70 → 16,00 | 686 → 737 |

U prvních 125 dní vyšel při ročním běhu vyšší P95, proto jsme tento úsek zopakovali s prohozenými procesory bez souběžného sestavování. Zhoršení P95 se ve druhé dvojici neprojevilo. Čas celého úseku a medián se zlepšily v obou dvojicích, maximum RSS bylo v obou vyšší. V kontrolních scénářích je rozdíl celkového času malý. U všech kratších běhů shodně vyšly denní počty i výsledný otisk.

## Aktualizace pro 20 pozorovatelů

Každý pozorovatel sleduje jiný stát. Lokální měření používá čistou databázi, gzip a JSON. Válečný scénář webu má semeno 2000. Po úvodním posunu měsíce následuje pět denních příkazů a jeden měsíční. Delší kontrola používá pro zahřátí prvních pět kroků a pro měření dalších dvacet. Pro každou vlnu se měří P95 ze dvaceti klientů, z denních vln medián a nakonec průměr dvou běhů s prohozenými dvojicemi procesorů.

Sloupce HTTP měří pouze přenos aktualizací od odeslání požadavků včetně přípravy odpovědí na serveru. Celkový čas od příkazu navíc zahrnuje posun simulace a čekání na oznámení. Měsíční příkaz dopočítává zbývající dny do dalšího měsíce. Čas `view.shared.serialize` spadá do fáze porovnání, proto se k ní znovu nepřičítá.

| Scénář | HTTP den (ms) | Od příkazu den (ms) | HTTP měsíc (ms) | Od příkazu měsíc (ms) |
|---|---:|---:|---:|---:|
| Kontrola, 5 dní | 269,5 → 327 | 429,5 → 505,5 | 682 → 845,5 | 5 083,5 → 6 788,5 |
| Světová válka, 5 dní | 302,5 → 284,5 | 1 217 → 948,5 | 807,5 → 390,5 | 19 190,5 → 17 923 |
| Kontrola, dny 6–25 | 160 → 159,5 | 256,3 → 260 | 859 → 608 | 4 107,5 → 3 787 |

V první verzi úprav vyšla válečná odezva HTTP po uzávěrce o 17,5 % delší. Server proto nyní připravuje společné změny cest jednotek, správy území a konfliktů jednou pro stejnou dvojici pohledů. Odpadlo i samostatné čekání na zápis každého státu. Tabulka obsahuje nově změřené páry po úpravě serveru. První série je v adresáři `first` v archivu.

Ve válečném scénáři se HTTP po uzávěrce zrychlilo v obou opakováních. U krátké kontroly bez války se odezva naopak zhoršila. Po zahřátí vychází běžná odezva téměř stejně a po uzávěrce je příznivější. Dvojice jednotlivých měření po zahřátí vyšly pro běžné dny 120,5 → 197 ms a 199,5 → 122 ms. Z těchto vzorků proto nelze vyvozovat všeobecné zrychlení HTTP. Celkový objem komprimovaných aktualizací se u krátkých běhů změnil o méně než 0,1 %.

### Kontroly

Sestavení Release prošlo bez chyb a varování. Výběr 262 testů .NET zahrnuje pět nových regresních kontrol pro zaokrouhlení SIMD, rezervace a uzavírky, pořadí při dílčím nalodění, opětovné zpřístupnění trasy a rozdělení práce mezi vlákna. Samostatná kontrola webu ověřuje sloučení změn oproti úplným pohledům ve třech vlnách pro 20 zemí. Přes SignalR zkouší ve třech vlnách shodu identifikátorů všech 20 odběratelů a obsah společného přehledu. Proměnlivý čas hodin se při porovnání obsahu sjednocuje.
