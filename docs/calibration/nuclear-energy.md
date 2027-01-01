# Kontrola jaderné energetiky a strategických programů

## Postup

Kontrolní příkaz spouští World 2000 od prvního herního dne bez hráčských zásahů. Používá běžnou denní simulaci s ekonomikou, politikou, smlouvami, událostmi a případnými konflikty. Měsíc 1 označuje uzávěrku ledna 2000 a měsíc 120 uzávěrku prosince 2009.

```sh
dotnet build src/WorldSim.Cli -c Release
mkdir -p .local/nuclear
for seed in 193 827
do
  dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll nuclear-audit data/scenarios/00-world.json "$seed" 120 > ".local/nuclear/$seed.csv"
done
```

Dva běhy s odlišnými semeny mají ukázat citlivost na odlišné události. Nepostačují k určení četnosti vzácných havárií ani vzniku nových vojenských programů. Pro tyto případy používáme řízené [integrační testy](../../tests/WorldSim.Tests/WorldIntegrationTests.CivilNuclear.cs). Ty ověřují také rozdělení země, přednost domácího skladu, mezinárodní dodávky, načtení uloženého světa a financování první elektrárny.

### Bilance

Kontrola porovnává vývoz s dovozem, přijaté platby s úhradami, národní kapacitu a výrobu se součtem jednotlivých elektráren a odběr ze skladu s výrobou elektřiny. V rámci souvislého státu kontroluje také návaznost hotového paliva a nevyřízených zakázek. Tolerance před zaokrouhlením je 0,000001 příslušné jednotky. Cena služby je v milionech USD za ekvivalent TWh. Těžba je v tunách uranu. Výroba, zásoba i zpracování jsou v TWh.

## Podklady k porovnání

- [Ročenka OECD NEA a MAAE, tabulky 2 a 9](https://www.oecd.org/content/dam/oecd/en/publications/reports/2002/08/uranium-2001_g1gh2c35/uranium-2001-en.pdf) uvádí 36 112 tun uranu v roce 2000. Součet jaderné výroby ve [výchozím energetickém katalogu](../../data/catalogs/energy-2000.json) činí 2 540,456 TWh.
- [MAAE, International Status](https://www.iaea.org/sites/default/files/np10.pdf) uvádí za rok 2009 výrobu 2 558 TWh. [Přehled historické těžby podle WNA](https://aa.ecn.cz/img_upload/eafd8382e68de047a49213a9ed52af69/ceske-uranove-sny.pdf#page=12) uvádí 50 772 tun. Vývoj po roce 2000 používáme jen pro kontrolu.
- Popis herních zjednodušení a původu dat je v [dokumentaci jaderné energetiky](../NUCLEAR-ENERGY.md).

## Změny po zkušebních bězích

Původní kapacita zpracování rostla přímo s velikostí jaderné flotily a prakticky každý odběratel si vystačil sám. Menší soustavy nyní častěji využívají společné kapacity velkých dodavatelů. Další průchod odhalil čekání na konec smlouvy při nedostatečném objemu nasmlouvaných dodávek. Při nízkém stavu skladu lze dodávky znovu sjednat. Dokončený zdroj se do dostupné výroby i měření nedostatku paliva zapojí až v následující uzávěrce.

V první desetileté verzi modelu chyběla samostatná zásoba z předchozích let. Těžba v roce 2009 dosáhla při semeni 193 pouze 38 147 tun a při semeni 827 pak 37 599 tun. Proti historickému objemu chyběla přibližně čtvrtina. S konstantním převodem vyrobené elektřiny na čerstvě vytěžený uran se celý rozdíl mezi těžbou a potřebou z roku 2000 přenášel i do dalších let. Nyní se část rozdílu kryje z konečného skladu. Jeho čerpání klesá s tím, jak ubývá suroviny. Kontrola ověřuje i to, že každá uvolněná tuna zmizí z dlouhodobých zásob.

## Čtení výstupu

- `extracted` je skutečná těžba. `legacyTonnes` označuje zůstatek dřívějších komerčních zásob a `releasedTonnes` měsíční čerpání. Všechny tři sloupce jsou v tunách.
- `output` je výroba elektřiny. `imports` vyjadřuje objem paliva zpracovaný v zahraničí, `stock` hotové palivo a `unprocessed` objem čekající na zpracování. Jednotkou paliva je energetický ekvivalent v TWh.
- `shortages` počítá v daném měsíci země, kde pro nedostatek paliva zůstala část dostupné kapacity nevyužitá. `shortfall` měří tuto nevyrobenou elektřinu v TWh. Část mohou nahradit jiné zdroje, proto z tohoto údaje nelze přímo vyčíst výpadky dodávek domácnostem.
- `firstProjects` počítá země s rozestavěným zdrojem a nulovou provozní kapacitou. `operators` počítá země s kladnou kapacitou. `holders` označuje země s vojenským arzenálem a `programmes` počet programů v aktivní fázi vývoje.

## World 2000, leden 2000 až prosinec 2009

| Období a ukazatel | Srovnání | Semeno 193 | Semeno 827 |
| --- | ---: | ---: | ---: |
| 2000, těžba (t) | 36 112 | 36 995 | 36 855 |
| 2000, výroba (TWh) | 2 540,46 | 2 527,03 | 2 527,03 |
| 2004, těžba (t) | — | 41 221 | 40 650 |
| 2004, výroba (TWh) | — | 2 521,32 | 2 521,19 |
| 2009, těžba (t) | 50 772 | 50 288 | 53 245 |
| 2009, výroba (TWh) | 2 558 | 2 780,67 | 2 740,55 |

Oba běhy prošly všemi měsíčními kontrolami bilancí. Na konci roku 2009 se těžba od historického objemu lišila o −0,95 % a +4,87 %. Roční čerpání dlouhodobých zásob kleslo z 13 082 t v roce 2000 na přibližně 3 705 t v roce 2009. Oběma světům zbylo kolem 24 586 tun.

| Za celé desetiletí | Semeno 193 | Semeno 827 |
| --- | ---: | ---: |
| Jaderná výroba (TWh) | 25 878,06 | 25 805,46 |
| Palivo zpracované v zahraničí (TWh) | 1 892,29 | 2 007,11 |
| Nevyrobeno kvůli nedostatku paliva (TWh) | 41,42 | 24,28 |
| Podíl na možné výrobě po odečtení odstávek | 0,160 % | 0,094 % |
| Součet měsíců s nedostatkem paliva přes všechny země | 79 | 46 |
| Počet elektráren na konci období | 220 | 221 |
| Země s jadernou kapacitou na konci období | 32 | 32 |
| Státy s vojenským arzenálem na konci období | 8 | 8 |

### Kontrola poslední opravy

Obě semena jsme porovnali i před opravou a po opravě, která zabraňuje vykázání výstavby dolu bez stanovené těžební kapacity. Po dokončení takového prázdného projektu se dříve mohla zvýšit modernizace ložiska. U semene 193 se všech 120 řádků auditu shodovalo. U semene 827 se první rozdíl objevil v červnu 2007. Za deset let se vytěžilo o 8,90 t více a v zahraničí se zpracovalo o 0,90 TWh více paliva. Změnily se také měsíční sklady, rozestavěná kapacita a součet obnov vojenského arzenálu na konci období (o jednu). Samotná výroba elektřiny a její omezení z nedostatku paliva se v přesnosti výstupu nezměnily. Tabulky uvádějí výsledky po opravě.

### Interpretace a omezení

Většina přírůstku kapacity je časově soustředěná. Model začíná s provozovanými elektrárnami bez detailního historického seznamu rozestavěných jaderných bloků. Řada investic se rozběhne v prvním roce a vyžaduje stejných 84 financovaných měsíců. Od prosince 2006 do konce roku 2007 proto v obou světech přibylo 20 elektráren. Za stejné období měsíční kapacita vzrostla z 220,17 na 242,25 a 239,18 TWh. V roce 2009 je výroba o 8,70 % a 7,14 % vyšší než historická. Časové rozložení výstavby a tempo růstu tak zůstávají méně přesné než počáteční výroba. Pro další zpřesnění by pomohla rozpracovanost projektů k začátku scénáře a různá délka staveb podle velikosti a zkušeností dodavatele.

První projekt v zemi, která dosud nevyráběla elektřinu z jádra, začal v únoru 2001 a ve druhém světě v dubnu 2002. Počet zemí s provozní kapacitou vzrostl z 31 na 32 v červenci 2008 a ve druhém světě v květnu 2009. V obou bězích se nedostatek paliva poprvé projevil na jaře 2007. Krácení výroby měříme na úrovni elektráren před náhradou z jiných zdrojů nebo dovozem elektřiny.

Žádný z obou běhů nezaznamenal novou aktivní fázi strategického vývoje, havárii, prodloužení životnosti ani vyřazení elektrárny. Pro desetiletý horizont je většina výchozích zdrojů příliš mladá na dosažení provozního limitu. Chování při těchto přechodech ověřují samostatné testy. Četnost vzácných událostí z těchto běhů nevyvozujeme.
