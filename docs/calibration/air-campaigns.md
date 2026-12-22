# Letecké operace ve World 2000

Při běžném kroku hry rozhoduje o nasazení simulace. Kalendář pracuje s regiony, vojenskými formacemi a společným stavem námořnictva. Hráč nedostává ovládání jednotek. K záznamům starších scénářů není nutné doplnit historii misí.

## Pokrytí návrhu

| Body | Pravidla v simulaci |
|---|---|
| 1–3 | Letecké mise probíhají i při pozemních operacích. U přímého výsadku pokračují samostatné střety na moři i ve vzduchu. Více misí sdílí denní možnosti jedné země napříč konflikty. |
| 4–7 | Hra rozlišuje bombardéry, stíhačky a víceúčelovou roli podle technologické úrovně stíhaček. Dolet závisí na roli a kvalitě techniky. Tankování je omezená schopnost s menší velikostí vyslané skupiny. Stíhací doprovod a obrana používají dostupná letadla. |
| 8–10 | Únava posádek, zatížení údržby, počasí, noční podmínky, personál letiště, poškození dráhy a místní kapacita omezují výkony. Den a noc jsou vlastnosti mise v denním kroku. |
| 11–14 | Cílem může být konkrétní jednotka v poli, za pochodu, při soustředění, při plavbě nebo po vylodění. Při zásahu se používá identifikátor jednotky. |
| 15–20 | Ztráty techniky se odečtou z dostupné kategorie včetně nákupů. Rozhoduje stav výsadku, mobilita, terén, opevnění a rozptýlení. Po zásahu může jednotka odpočívat, přerušit přesun, ztratit morálku a mít menší bojovou účinnost. Rozptýlení snižuje viditelnost a následné ztráty. |
| 21–26 | Zásahy dráhy omezují provoz. Na letišti lze přijít o letadla a personál. V regionálním skladu se zvlášť odečítají palivo, munice, potraviny a díly. Přístav a pozemní dopravní spojení mají oddělené škody. Poškození silnice či železnice snižuje propustnost regionu a rychlost přesunů. |
| 27–30 | Útok na provizorní molo odečte dokončené práce a může poškodit čekající náklad. Opravy závisejí na zásobování a připravenosti. Letectvo může využít běžný přesun na dostupné náhradní letiště a vrátit se po opravě. |
| 31–35 | Letecké operace proti námořnictvu a samostatná zásoba protilodních střel. Cíle zahrnují hladinové síly, naložené transporty a zásobovací konvoje. Ochranu poskytují stíhačky a námořní doprovod. |
| 36–40 | Doprovod má společnou denní kapacitu rozdělenou mezi místa nasazení. Dosah se ověřuje pro každou hlášenou polohu. Vyřazení bojových lodí snižuje stav flotily, ztráty přepravy snižují přepravní kapacitu a skutečný náklad. Dostupná palubní letadla využívají stávající palubní skupiny. Jejich bojové lety procházejí cyklem odletu a návratu. |
| 41–44 | Hlášení mají původ, datum, spolehlivost a možnost chybné identifikace. Pohyblivá hlášení ztrácejí použitelnost rychleji. Spojenci sdílejí vlastní pozorování v rámci války. Chybná poloha či identifikace spotřebuje prostředky bez zásahu. |
| 45–50 | Průzkumné, útočné a vyčkávací prostředky mají odlišné časové křivky. Elektronické rušení ovlivňuje poznatky i výsledek útoku. Potvrzený účinek odstraňuje použité hlášení a omezuje opakované nálety na stejnou pevnou instalaci. |
| 51–55 | Cíle vycházejí z mandátu a dostupných hlášení. AI přiřazuje lety na obranu, doprovod a útok. Na totožný cíl se pro novou misi rezervuje jedno místo denně. Po ztrátách klesá aktivita. Stav zásob, finance a průmysl omezují obnovu kapacit. |
| 56–60 | Zprávy o misích evidují způsob útoku, druh cíle, vybavení, vyřazený personál, okamžitá úmrtí a zničené zásoby. Zásahy používají stávající evidenci ztrát. Testy a audit kontrolují připsání ztrát, načítání hry a průběh tří typů války. |

## Dobová dostupnost

[Smithsonian National Air and Space Museum](https://airandspace.si.edu/collection-objects/general-atomics-aeronautical-systems-mq-1l-predator-a/nasm_A20040180000) popisuje průzkumné nasazení Predatorů nad Bosnou v roce 1995 a vyzbrojený let 7. října 2001. To jsou časové kotvy příslušných amerických schopností. [Historie IAI Harpy](https://en.wikipedia.org/wiki/IAI_Harpy) uvádí první test roku 1989 a prodej do Číny roku 1994. Pro Izrael a Čínu proto existuje již na počátku hry malá dostupnost vyčkávací munice. Běžné útočné drony v roce 2000 nasadit nelze.

Rozšíření do dalších zemí je modelové. Rozhodují technologická úroveň, výcvik, průmysl a zásoby. Počáteční výjimky představují zjednodušený pilot pro několik doložených zemí. Historické počty kusů všech typů v jednotlivých armádách nemáme. Drony používají personál a kapacitu letiště, společné zásoby a vlastní denní limit. Nepotřebují volná pilotovaná letadla ani jejich letové rotace. Jejich ztráta neodečítá piloty. Tankery, varianty stíhaček a doprovod konvojů jsou agregované schopnosti.

## Kalibrace a interpretace

[NATO uvádí pro operaci Allied Force](https://www.nato.int/cps/en/natohq/topics_49602.htm) více než 38 000 letů za 78 dnů, z toho 10 484 úderných. Při [přibližně tisíci zapojených letadlech](https://en.wikipedia.org/wiki/NATO_bombing_of_Yugoslavia) vychází 134,4 úderného letu na den celé operace. Pro srovnatelnou nominální sílu, plné úsilí a připravenost je referenční limit nových leteckých misí 135 letů denně. Nižší připravenost a menší intenzita jej snižují. Rozsah bojů, dostupné cíle a místní kapacita mohou výkon snížit daleko pod tuto mez. Jde o kalibraci jediného parametru podle jedné operace. Neověřuje samostatně počet zásahů, průběh vzdušné války nebo ztráty.

Při ladění přímého výsadku vznikla situace, kdy pozemní boj zabral celé zemi i námořní a vzdušnou účast. Oddělení těchto rezervací zachovalo souběh po vylodění. V prvním koaličním běhu připadalo 1 989 z 2 491 cílených misí na letiště či přístavy. Proto byl doplněn odstup od potvrzeného zásahu pevného cíle, limit na podíl těchto cílů a menší účast členů koalice bez společného vyhlášení války.

Výsledky nejsou předpovědí skutečné války. Každý běh začíná ve World 2000, má horizont nejvýše 180 dní a může skončit po uzavření míru dříve. Příkaz pro Rusko proti USA přidává Čínu na ruskou stranu. Samostatné mise a předchozí regionální nálety se v souhrnu počítají dohromady. V jedné misi může být více letadel. Zásah má vlastní vyhodnocení, průnik obranou sám o sobě zásah nezaručuje. Palebná podpora zahrnutá do výpočtu pozemní bitvy se do počtu samostatných náletů nepočítá.

Po sestavení CLI v režimu Release lze [kontrolní tabulku](air-campaign-runs.csv) obnovit příkazem `python3 scripts/air-campaign-calibration.py`. Sloupec `strike_sorties` počítá úderné lety pilotovaných letadel, `escorts` jejich doprovod. Sloupec `targeted` obsahuje nové cílené mise napříč kategoriemi. Další čtyři sloupce rozdělují tyto mise podle cílů. Sloupec `direct_deaths` udává okamžitá vojenská úmrtí na straně cíle nových misí. Nezahrnuje pozdější úmrtí na zranění ani všechny bojové ztráty. Sloupec `aircraft_in_flight` zahrnuje ztráty útočících pilotovaných letadel, `aircraft_on_ground` označuje odpisy na letištích při nových cílených misích. Ztráty nákladu jsou v metrických tunách.

### Srovnávací série před opravou účtování a polohy na moři

Následující hodnoty zachycují výchozí měření před změnou. Aktuální výstupy a meze srovnání uvádí [audit devíti válek](war-audit.md).

Při hodnotě generátoru 17 bylo v původním auditu pro Čínu proti Tchaj-wanu nula samostatných náletů a nula raketových útoků, pro Rusko proti Ukrajině deset a nula, pro Rusko s Čínou proti USA jedenáct a dvacet tři. Nová kategorie cílených misí zvyšuje počet zaznamenaných událostí. Počet letů jednoho letadla a velikost škod se proto mají vyhodnocovat samostatně.

- Čína proti Tchaj-wanu při hodnotě 17 měla 166 dní pozemních střetů. Při výsadku bylo zaznamenáno také 18 dní samostatných vzdušných a 20 dní námořních střetů. Ze 924 cílených misí směřovalo 67 proti hladinovým silám, 31 proti přepravě osob a 34 proti nákladu na cestě. Nejvíce bylo na otevřeném pobřeží 118 056 vojáků.
- V koaliční válce bylo 222 z 1 003 cílených misí založeno na hlášení jiného člena. Na letiště a přístavy připadlo 505 misí. Zásah vojenských zásob v tomto běhu nevedl k měřitelné ztrátě nákladu. Na výsledky vzdálené přepravy proto nelze přenést čísla z krátkého ostrovního scénáře.
- V pozemním scénáři Ruska proti Ukrajině činily ztráty techniky v cílených misích 10 tanků, 50 obrněných vozidel a 27 dělostřeleckých systémů. Používají se národní zásoby dostupné techniky a charakter jednotky. Přiřazení konkrétního výrobního čísla k formaci simulace nevede.

Během plavby se poloha odvozuje ze zbývající doby na trase po síti námořních sektorů. Podrobnosti uvádí [audit devíti válek](war-audit.md). Jednotlivé lodě, přesné body na železnici a detailní trasy letu se neevidují. Vzdušná obrana, chybovost průzkumu, rychlost oprav i škody jsou parametry hry. Průběh bojů v několika scénářích sám neumožňuje ověřit správnost všech těchto parametrů.
