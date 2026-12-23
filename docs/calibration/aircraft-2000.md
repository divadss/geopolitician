# Letectvo na počátku roku 2000

Ve [výchozím katalogu](../../data/catalogs/equipment-2000.tsv) je 200 řádků. Černá Hora a Jižní Súdán jsou na začátku součástí jiných států. Po sloučení má každý ze 198 států vlastní rozpis. Vojenské letectvo má v tomto vymezení 155 států. U 43 je výchozí stav nulový. Flotila zahrnuje i armádní a námořní letectvo. Policie, komerční dopravci, spojenecké stroje a zahraniční posádky se automaticky nepřičítají.

## Podklady a hranice přesnosti

- [rDMC, Distribution of Military Capabilities](https://www.militarycapabilities.com/data), data odvozená z IISS Military Balance, [verze b680b9c](https://github.com/CenterForPeaceAndSecurityStudies/rDMC/tree/b680b9c0abc245bdeddd140d1f215ea60fdef1cd/data). Pro výchozí stav jsou použity řádky roku 1999 z rDMC_raw_v1.csv a dobové poznámky v IISS_equipdata_1999.xlsx. Započítány byly kategorie aircraft a helicopters napříč službami mimo paramilitary. U 154 zemí existoval aspoň jeden číselný podklad, včetně Lucemburska, kde letouny NATO nejsou národním majetkem. Použitá agregace není kopií výkazů. Obsahuje i ruční úpravy.
- [Původní inventáře a dobové prameny](../../data/research/inbox/m4-force-inventories/world-2000-equipment-scenario-defaults/packet.json) slouží zejména pro bojové počty při neúplných záznamech. Prázdný údaj v rDMC sám o sobě neznamená nulovou flotilu. Pomocné, cvičné a víceúčelové stroje, počty v rezervě a hlášení různých složek se mohou překrývat. Zjevné duplicity jsou odstraněny při sestavení scénáře. U zemí bez doložené vlastní vojenské flotily je nula scénářový předpoklad.
- Pro Demokratickou republiku Kongo je základem starší záznam Zairu z roku 1996 a odhad přeživších sil. Tádžikistán vychází z popisu [letectva v letech 1992–1997](https://acig.org/artman/publish/printer_284.shtml) a [zpětného srovnání vrtulníkové výzbroje](https://ciaotest.cc.columbia.edu/book/dcaf004/dcaf004c.pdf). U obou zemí je nejistota vysoká.
- Příklad doplnění neúplného záznamu poskytuje [přehled ruského letectva za rok 1999](https://www.airandspaceforces.com/PDF/MagazineArchive/Magazine%20Documents/2000/October%202000/1000russian.pdf). Ze 425 transportních letounů připadá 220 na těžké Il-76 a 24 na An-124. Rozdělení zbývajících strojů je přibližné. U Indie byla z výchozího stavu vyřazena šestice Il-78, protože [první letoun vstoupil do služby v roce 2003](https://www.rediff.com/news/report/iaf/20030304.htm). Pozdější zpráva slouží ke kontrole časové správnosti. Ve hře nemá žádný automatický termín dodávky.
- Smíšené role se započítávají jednou. Například u britských TriStarů a VC-10 je celkem 33 letounů rozděleno na 26 tankovacích a 7 přepravních. U KLDR se stejná hlášení o Mi-8/17, Z-5 a Mi-2 neopakují. Z registrace letadla ani ze stavu objednávek samotných se neodvozuje operační dostupnost.

## Výpočet

Bojový součet zahrnuje stíhačky a víceúčelové bojové letouny spolu s bombardéry. Sloupec bombardérů je jeho podmnožinou. K bojovému součtu se přičtou bitevní vrtulníky, čtyři přepravní třídy, tankery, cvičné, průzkumné, výstražné a pomocné letouny a podpůrné vrtulníky. Vstupní kontrola vyžaduje rovnost s celkovým počtem. Všechny počty jsou celé a nezáporné.

Dopravní třídy rozlišují lehké typy jako An-26, taktické jako C-130, těžké jako Il-76 nebo C-17 a stroje pro nadrozměrné náklady jako C-5 a An-124. Třídy používají [společný model užitečného zatížení a doletu](../WAR-REVIEW.md). Skladbu lze měnit i za běhu dodávkami a ztrátami. Dostupnost ovlivňuje připravenost, palivo, výcvik a posádky. Tankery ani včasná výstraha nevznikají procentem z dopravních nebo průzkumných strojů, pokud má země rozpis. Zpětně kompatibilní výpočet zůstává pro obecné scénáře a neklasifikované stroje.

Národní evidence není zárukou přítomnosti stroje na frontě. V katalogu personálu je doplněno 12 míst nasazení letecké složky, která dříve chyběla u zemí s technikou. Jde o výchozí regiony v členění hry. Personál se rozděluje ze stávajícího národního počtu. Regionální přiřazení samo o sobě nevytváří veřejné letiště, přístup do cizího vzdušného prostoru ani povolení k přesunu.

Při rozdělení země se flotila rozdělí metodou největších zbytků. Zemi původu zůstane přesný zbytek v každé roli. Při výpočtu souboje se všechny dopravní třídy posuzují společně, takže samotná rozmanitost přepravního parku nezvyšuje bodový strop.

## Kontrola nasazení

Při otevření světa a po prvním denním kroku jsou součty všech rolí v souladu s katalogem. Ze 70 035 strojů je 5 762 zařazeno jako dopravní letadla u 142 států. Předchozí metoda přiřazovala dopravě 21 935 strojů. Nižší počet nemusí znamenat stejný pokles přepravní kapacity. U konkrétní třídy se použije její nosnost a dřívější srážka za neznámou skladbu odpadá.

V kontrolních konfliktech proběhlo vždy 90 dní se semenem 2000. Úprava rozmístění a národních počtů ovlivňuje i další složky armády. Čísla nelze vykládat jako izolovaný účinek letadel.

| Konflikt | Dny pozemních bojů před | Po | Nejvíc letecky před | Po |
|---|---:|---:|---:|---:|
| Čína a Tchaj-wan | 77 | 77 | 0 | 0 |
| Rusko a Ukrajina | 81 | 81 | 45 049 | 45 121 |
| KLDR a USA | 14 | 28 | 100 045 | 86 710 |

Národní rozpis vychází ze stavu na začátku nového světa. Při srovnání s dříve rozehranou hrou mohou uložené stavy a starší záznamy o ztrátách používat ještě společnou kategorii dopravních letadel.
