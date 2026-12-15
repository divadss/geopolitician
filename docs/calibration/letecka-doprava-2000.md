# Letecká doprava a návštěvy v lednu 2000

World 2000 používá spojení Londýna s Prahou, Varšavou, Frankfurtem, Naritou a Singapurem v obou směrech. Každý směr má vlastní poptávku po návštěvách. Linky sdílejí průchodnost londýnského terminálu i regionální nabídku služeb s ostatními cestami.

## Výchozí hodnoty

| Letiště | Region | Cestující za měsíc v terminálu | Místa na lince za měsíc a směr | Jízdné za úsek v USD |
| --- | --- | ---: | ---: | ---: |
| Heathrow | GB-LONDON | 6 300 000 | | |
| Ruzyně | CZ-10 | 516 667 | 25 000 | 92,20 |
| Okęcie | PL-MZ | 400 926 | 24 000 | 129,81 |
| Frankfurt | DE-HE | 4 533 629 | 95 000 | 57,77 |
| Narita | JP-12 | 2 579 218 | 59 000 | 847,45 |
| Changi | SG-04 | 3 666 667 | 53 000 | 961,53 |

Heathrow a Ruzyně zůstávají přímo ve scénáři. Varšava, Frankfurt a Narita přebírají [odhady provozní kapacity](../../data/research/inbox/m3-airport-capacity/opening-monthly-airport-passenger-cargo-and-movement-capacity/packet.json) podle ročního provozu při 90% využití a doložených měsíčních maxim. Kapacita Changi vychází z [oznámení ze 7. října 2000, odstavec 3](https://www.nas.gov.sg/archivesonline/data/pdfdoc/2000100702/yct20001007c.pdf#page=2). Pro leden předpokládáme stejných 44 milionů cestujících ročně ve dvou terminálech. T3 je vynechán.

[Roční](https://data.gov.sg/datasets/d_ed5a20574d59d59a3131ed3a3b19a4cb/view) a [měsíční](https://data.gov.sg/datasets/d_98e2567a033e812081b78aabe250fc13/view) výkazy CAAS dávají za rok 2000 shodně 28 618 200 cestujících, z toho 1 654 017 v tranzitu. Vrcholem byl prosinec s 2 614 036 cestujícími. Měsíční součty odletů převyšují roční výkaz o devět v roce 2000 a zaostávají o jeden v roce 2001. Měsíční dovoz nákladu v roce 2001 je o tunu nižší. U měsíčních údajů roku 1999 chybí náklad. [Dávka Changi](../../data/research/inbox/m3-airport-capacity/changi-traffic-and-terminal-capacity-1999-2001/packet.json) zachovává rozdíly i chybějící údaje. Pohyby letadel, pošta a obecný náklad neposkytují podklad pro stanovení přepravy jídla či energie.

## Z osobocest na návštěvy

[Britský úřad CAA](https://www.caa.co.uk/Documents/Download/3088/6305d9d6-dbfa-4eb6-8d4b-0b7f1cb89374/71) uvádí v tabulce 12 oba směry dohromady. Východiskem je poslední celý rok před začátkem hry. Srovnávací sloupce roku 1999 mají u všech pěti spojů shodné měsíční a roční součty. V roce 2000 vychází u Singapuru ze součtu měsíců o 2 773 osobocest méně než z ročního výkazu stejného vydání.

Pro [Ruzyni](../../data/research/inbox/m3-airport-capacity/heathrow-prague-monthly-civil-traffic-1999-2001/packet.json) přebíráme původní odhad 25 tisíc míst za měsíc jedním směrem. Pro ostatní spoje bereme větší z poloviny špičkového měsíce 1999–2000 a ročního provozu 1999 děleného 24 a obsazeností 69,8 %. Počet míst zaokrouhlujeme nahoru na tisíce. [British Airways, výroční zpráva 1999/2000, s. 60](https://media.corporate-ir.net/media_files/irol/24/240949/AnnualBA/ra00.pdf#page=62) uvádí pro hlavní pravidelnou síť tuto obsazenost a výnos 5,84 pence za osobokilometr. Náhradní cenu jednoho úseku získáváme násobením ortodromické vzdálenosti výnosem a přepočtem podle kurzu GBP v katalogu World 2000. Model účtuje jedno segmentové jízdné na návštěvu dopravci ve výchozím regionu. Skutečné tarify, dopravci a počty sedadel po směrech zůstávají otevřené.

1. V [průzkumu CAA za rok 2000](https://www.caa.co.uk/media/401kbzon/caa-passenger-survey-report-2000.pdf) připadá na cestující se začátkem či koncem cesty na Heathrow 40 170 z 56 309 tisíc mezinárodních osobocest (tabulka 3). Tento podíl používáme u všech pěti linek.
2. Na druhém konci odečítáme pro [Frankfurt](https://starweb.hessen.de/cache/DRS/16/7/06057.pdf#page=12) 50 % přestupů a pro [Changi](https://elib.dlr.de/139382/1/77_EWGT_Pres_The%20development%20of%20transfer%20rates.pdf#page=15) odhad DLR 44 % za rok 2002. Přímý tranzit CAAS se znovu neodečítá. Pro [Naritu](../../data/research/inbox/m3-airport-capacity/narita-annual-and-monthly-civil-traffic-1999-2001/packet.json) používáme 4 804 110 tranzitních pohybů z 27 307 537 mezinárodních pohybů v roce 1999 podle stejné metodiky provozovatele NAA. Prefektura započítává tranzit jen jednou. Pro Prahu a Varšavu chybí podíl přestupů, takže jejich počet návštěv může být nadhodnocen.
3. Dvě osobocesty odpovídají jedné návštěvě. [Průzkum IPS 2000, tabulky 4.07 a 5.07](https://doc.ukdataservice.ac.uk/doc/4397/mrdoc/pdf/a4397ucb.pdf#page=93) uvádí návštěvy britských a zahraničních rezidentů přes Heathrow. Použijeme poměr obou skupin pro Německo a Japonsko, pro Česko a Polsko společný údaj střední a východní Evropy a pro Singapur skupinu ostatní Asie. Počty IPS zahrnují více letišť na zahraniční straně, proto z nich nepřebíráme celkový objem linky.
4. V každém směru oddělíme služební a soukromé cesty podle tabulky 12.7 průzkumu CAA. V každé ze čtyř skupin uplatníme samostatný podíl Greater London z tabulky 7.7. Ta zahrnuje i vnitrostátní pravidelné lety. Malou charterovou složku aproximujeme stejnou skladbou.
5. U evropských letů počítáme s podílem návštěv bez přenocování z tabulek 4.06 a 5.06 IPS. Podíly jsou za všechny druhy dopravy daného trhu. Na mezikontinentálních linkách počítáme jen s přenocováním. V Evropě používáme délku pobytu podle [evidence ubytování](ubytovani-2000.md) v cílovém regionu. Pro cesty do Japonska a Singapuru vycházíme z průzkumu CAA. Z průměru vyčleníme návštěvy do 24 hodin s předpokládaným trváním půl dne. Z průměru delších cest odečteme jeden den a výsledek zaokrouhlíme na celé noci.

Například pro Prahu dává 456 924 osobocest v roce 1999 po úpravě o přestupy, směry a londýnskou spádovou oblast odhad 48 717 návštěv z Londýna a 33 011 návštěv opačně za rok. Z toho je 278 a 982 jednodenních. [Vstupní tabulky IPS](../../data/research/inbox/m5-real-economy/heathrow-visits-by-residence-and-destination-2000/packet.json) také evidují výdaje. Příjem za celý pobyt zahrnuje více kategorií služeb a nákupů. Výdaje proto zůstávají podkladem k další kalibraci.

Na cizím konci připisujeme návštěvy spádové oblasti letiště. Zejména u Narity simulace připisuje návštěvy prefektuře Čiba, přestože část cest pokračuje do Tokia. Souřadnice Changi odpovídají fyzickému letišti a leží východně od zjednodušeného pobřeží herní mapy. Přiřazení k jihovýchodu Singapuru je ruční. Hranice se nemění.

## Letiště a další cesta do cíle

World 2000 používá letiště z [katalogu civilní dopravy](../../data/catalogs/transport-2000.json). Při změně atlasu nebo seznamu letišť spustíme `node scripts/prepare-airport-regions.mjs`. Skript přiřazuje letiště podle regionálních polygonů a u části pobřežních a hraničních letišť podle místa uvedeného v katalogu. Pro jeden region slouží jeden terminál. Přednost mají výslovně kalibrovaná letiště, potom nejvyšší zaznamenaný počet cestujících. U dalších letišť se měsíční kapacita počítá z ročního provozu s 25% rezervou. Kde provoz chybí, používá se měsíční průměr přiřazené poptávky s 45% rezervou.

Na obou koncích cesty má přednost místní letiště a poté nejbližší domácí letiště dostupné po zemi. Přes hranici se hledá letiště do 300 km na stejné pevnině. Přejezd po vodě se účtuje jako samostatná trajektová trasa mezi přístavy. Pravidla pro [námořní a železniční spoje](pristavy-a-spoje-2000.md) platí i pro přístup k terminálům. Cesty se stejnou dvojicí letišť společně čerpají jejich kapacitu. Noclehy a útraty náleží cílovému regionu.

## Obnova a ověření

Po obnově ubytování příkazem `node scripts/prepare-regional-tourism-2000.mjs` spustíme `node scripts/prepare-airport-opening-2000.mjs`. Druhý příkaz ověří [výkazy a průzkumy](../../data/research/inbox/m3-airport-capacity/heathrow-international-passenger-visits-1999-2000/packet.json) a obnoví `data/catalogs/airport-opening-2000.json`. Při načtení historického světa mají tyto spoje přednost před obecnými odhady. Výsledný počet cest závisí na příjmu, cenách, sezóně, otevřenosti hranic, dostupnosti služeb, lůžek a terminálů.

Test `HistoricalAirTrafficTests` uzavírá leden 2000 běžným krokem. Kontroluje návštěvy s přenocováním ve všech deseti směrech, návaznost na výnosy z jízdného a soulad počtu cestujících s odbavením na obou koncích každého spoje.
