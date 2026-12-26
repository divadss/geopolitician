# Pozemní a námořní technika na počátku roku 2000

[Katalog](../../data/catalogs/equipment-2000.tsv) obsahuje 200 území. Po přičtení Černé Hory k Jugoslávii a Jižního Súdánu k Súdánu má scénář 198 národních inventářů. Tanky má 126 států, jiná obrněná vozidla 152 a dělostřelectvo 141. U 137 států jsou plavidla, včetně říčních a jezerních člunů. Z toho 62 má aspoň jednu korvetu či větší bojovou loď, 43 má ponorky a 9 má letadlové lodě.

Do vojenského inventáře se počítají jen lodě ve vojenském velení. Dva hlídkové čluny [haitské policejní pobřežní stráže](https://2009-2017.state.gov/j/inl/rls/nrcrpt/1999/919.htm) a třináct plavidel [pobřežní stráže Mauricia](https://police.govmu.org/police/%3Fpage_id%3D4922) spadaly pod policii. [Dobová zpráva o Mauriciu](https://1997-2001.state.gov/global/human_rights/1999_hrp_report/mauritiu.html) potvrzuje společné policejní velení. Tato plavidla proto neslouží k vojenskému nasazení ani nevytvářejí požadavek na posádky námořnictva.

## Podklady a nejistoty

- [rDMC](https://www.militarycapabilities.com/data) zpracovává IISS Military Balance. Základem jsou záznamy roku 1999 z rDMC_raw_v1.csv ve [verzi b680b9c](https://github.com/CenterForPeaceAndSecurityStudies/rDMC/tree/b680b9c0abc245bdeddd140d1f215ea60fdef1cd/data). Pro tento rok existuje záznam některé složky u 164 herních států. Rozsah se liší podle země i kategorie. Údaje s chybějícím počtem se nesčítají. Vynechány jsou výslovně uskladněné položky, neaktivní flotily a zpravidla polovojenské složky. Dostupné zálohy mohou být zahrnuty. Policie či pobřežní stráž státu bez armády se nestává vojenskou flotilou.
- U doložených národních součtů z [dřívějších rešerší](../../data/research/inbox/m4-force-inventories/) mají přednost domácí výkazy, UNROCA, zvolené územně použitelné údaje CFE a NIDS. Počty podle rolí se na součet přepočítají poměrně metodou největších zbytků. Například český inventář zachovává 792 tanků a 1 506 ostatních obrněnců. Odhady součtů podle velikosti armády nahradily dostupné dílčí výkazy, pokud měly použitelný rozsah.
- U neúplných záznamů pomáhá [CSIS, The Asian and Chinese Military Balance, str. 23–25](https://csis-website-prod.s3.amazonaws.com/s3fs-public/legacy_files/files/media/csis/pubs/asianchinese_milbal%5B1%5D.pdf#page=27). Například indická skladba rozlišuje 1 350 bojových vozidel pěchoty, 157 transportérů a 100 průzkumných vozidel. Dvě tabulky CSIS se u čínského dělostřelectva rozcházejí. Pro Čínu je použit přehled pro rok 2000 v [CSIS, obr. 9.7](https://csis-website-prod.s3.amazonaws.com/s3fs-public/legacy_files/files/publication/151010_Cordesman_Chinese_Mil_Bal_Full_Book_0.pdf#page=229), 14 500 tažených, 1 200 samohybných a 2 500 raketometů. Rozdělení 5 500 obrněnců vychází ze staršího přehledu. Nový Zéland [vyřadil Scorpion](https://www.beehive.govt.nz/feature/rebuilding-capability-new-zealand-defence-force-66) již před začátkem hry a měl [78 transportérů](https://ao.parliament.nz/2001/lav-lov/docs/lav-lov.pdf/%40%40download/file/lav-lov.pdf#page=18).
- [Dřívější kontrola lodí](naval-history.md) upřesňuje vybrané flotily. Americký součet 317 lodí má užší definici než některé přehledy zahrnující i malé čluny. U Británie jsou torpédoborce typu 42 započítány jednou. Malá výsadková plavidla nesená jinými loděmi nemají samostatnou kapacitu dálkové přepravy.
- Část počtů je modelová. Jde zejména o ruské pozemní role při neúplném výkazu, rozdělení Bradley mezi bojová a průzkumná vozidla, dostupnost starších ponorek, rozdělení podpůrných lodí, malé a občanskou válkou zasažené státy. U smíšených kategorií má každý kus jednu převládající úlohu. Chybějící typ může mít scénářovou nulu. Počet kusů nepředstavuje počet bojeschopných jednotek.

## Převod do hry

Každý vstupní řádek musí souhlasit se součty ještě před sloučením území. Pozemní část rozlišuje hlavní a lehké tanky, bojová vozidla pěchoty, transportéry, průzkumná vozidla a tři druhy dělostřelectva. U děl se vychází z ráže alespoň 100 mm, bez běžných minometů a protiletadlových kanónů. Raketomety se vedou samostatně v rámci dělostřelectva. Starší souhrnné výkazy mohou mít odlišné hranice kategorií. Při rozdělení země obdrží původní stát přesný zbytek každé role.

Hladinové lodě zahrnují letadlové lodě právě jednou. Od počtu bojových lodí se nejprve odečtou letadlové lodě. Zbytek tvoří korvety, fregaty, torpédoborce a křižníky. Odděleně se rozdělují hlídková, zásobovací, protiminová, výsadková a ostatní pomocná plavidla. Výsadková loď přidává 1 200 modelových tun přepravní kapacity. Eskortu zajišťují bojové lodě. U ponorek se odděluje konvenční, útočná jaderná, strategická a pobřežní role. Poměry se přepočítávají ze zbývajícího stavu dané skupiny. Obecný nákup ponorky přidá konvenční kus. Kapacita letadlových lodí a podíl jaderného pohonu jsou údaje o flotile. Hra nesleduje identitu trupu.

[Personální katalog](../../data/catalogs/armed-forces-1999.json) doplňuje námořní přítomnost a u vybraných států velikost složky včetně zázemí. Jde o rozdělení stávajícího personálu. Říční flotila tím nezíská oceánský přístav. Nákladní vozy, ženijní a vyprošťovací technika a mobilní protivzdušná obrana jsou modelované podle personálu, motorizace a výzbroje. Uplatní se následné ztráty, opravy, omezení posádkami a případné zdržení při přepravě. Tyto čtyři kategorie nemají samostatné historické soupisy.

Testy HardwareMix ověřují inventáře všech států, převod schopností se změnou výzbroje, rozlišení výsadkových lodí od eskorty a podporu při stejném počtu osob. Test CharterDecisions kontroluje zachování jednotlivých rolí po rozdělení země. Starší katalogy s 12 nebo 23 sloupci zůstávají čitelné. Bez profilu se lodím nepřidělují jaderné schopnosti.

## Kontrola v hlavní simulaci

Po prvním dni se u všech 198 států sečetly pozemní i námořní inventáře na výchozí hodnoty. Každá země s plavidly měla personál námořní složky. Při oddělené kontrole importu se načetly všechny tři formáty. Neplatný součet či rozsah v každém z 23 doplněných polí Černé Hory vyvolal chybu před sloučením s federací.

Kontrolní běhy příkazu front-audit trvaly 90 dní s počátečním semenem 2000. Srovnávacím stavem je rozpracovaná verze po úpravě letectva. V každé dvojici je první hodnota před úpravou a druhá po úpravě.

| Scénář | Dny bojů | Vojenská úmrtí | Maximum námořní přepravy osob |
|---|---:|---:|---:|
| Čína a Tchaj-wan | 77 → 77 | 8 163 → 8 162 | 95 708 → 106 673 |
| Rusko a Ukrajina | 81 → 81 | 11 473 → 11 093 | 16 399 → 16 581 |
| KLDR a USA | 28 → 28 | 2 092 → 2 005 | 60 906 → 50 458 |

Tyto jednotlivé běhy dokládají citlivost simulace na kombinaci změn v inventářích, personálu, přepravě a doprovodu. K historické validaci ztrát by byla potřeba samostatná kalibrace na skutečných konfliktech.
