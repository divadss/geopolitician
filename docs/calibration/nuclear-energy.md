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

## Výchozí zkouška bezpečnosti civilních elektráren ve válce

Následující roční výsledky zachycují stav před dlouhodobou kalibrací v revizi `e6487136`. Tehdy se opakované poškození mohlo vykázat jako další havárie. Aktuální metodiku a výsledky uvádí poslední oddíl.

Příkaz pro zopakování osmi běhů po sestavení CLI podle postupu nahoře

```sh
for seed in 1701 8137
do
  dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll plant-audit data/scenarios/00-world.json "$seed" 12 > ".local/nuclear/safety-$seed.csv"
done
```

Každé semeno má společnou první uzávěrku a čtyři samostatné větve. Měří se únor 2000 až leden 2001. Výchozí region s elektrárnou je určen podle sousedství v síti. Příkaz mění pouze počáteční stav větví, další vývoj určuje denní simulace světa. Kontrola nemá vynucený konflikt. Okupace začíná místní bitvou a vojenskou kontrolou. Souběh přidává k bitvě regionální následky jaderného výbuchu. Větev úniku začíná bitvou a již potvrzenou těžkou havárií s únikem. Ta se v CSV nepočítá mezi nové události následujících měsíců.

### Výsledky

Výroba je jaderná elektřina země vlastnící elektrárnu. Dovoz a neuspokojená poptávka zahrnují celou její síť. Poslední sloupec uvádí výdaje na řešení mimořádné události za sledované období.

| Semeno | Scénář | Výroba v TWh | Dovoz v TWh | Nepokryto v TWh | Náklady v mil. USD |
| --- | --- | ---: | ---: | ---: | ---: |
| 1701 | Kontrola | 1,786 | 0,024 | 0,125 | 0 |
| 1701 | Okupace | 0,225 | 0,937 | 0,324 | 16,74 |
| 1701 | Souběh | 0 | 1,014 | 0,300 | 81,74 |
| 1701 | Únik | 0 | 0,986 | 0,280 | 81,59 |
| 8137 | Kontrola | 1,786 | 0,024 | 0,119 | 0 |
| 8137 | Okupace | 1,001 | 0,576 | 0,115 | 0 |
| 8137 | Souběh | 0 | 0,985 | 0,354 | 80,62 |
| 8137 | Únik | 0 | 0,962 | 0,338 | 80,21 |

- Obě kontrolní větve byly bez nové havárie. Okupace trvala podle semene deset a pět uzávěrek. Šestiměsíční omezení vývozu služeb skončilo v obou případech. Výpadek částečně nahradil dovoz. Spotřebu i další zdroje současně měnily ostatní děje ve světě.
- V souběhu nastala v obou větvích vážná havárie bez dodatečného úniku. Při dalším poškození v pátém měsíci semene 1701 se prodloužila sanace. Samostatný test obou pořadí událostí ověřuje, že původní akutní zátěž a odpis kapitálu zůstaly zaúčtované jednou.
- Po vloženém úniku bylo zasaženo šest regionů, z toho dva zahraniční. Omezený návrat se týkal v prvním měsíci 3,97 % území výchozího regionu, po roce 2,79 % a 2,68 %. Ke konci bylo ve všech šesti regionech celkem 7 998 a 7 600 dočasně vysídlených. Čísla obsahují i vysídlení samotnou válkou. Součet indexů zátěže vody klesl oproti prvnímu měsíci přibližně o polovinu, u půdy zhruba o šestinu.
- V každé uzávěrce souhlasily součty výroby, kapacity a použitého paliva. Všech osm koncových stavů prošlo kontrolou obnovitelnosti. [Testy bezpečnosti](../../tests/WorldSim.Tests/WorldIntegrationTests.PlantSafety.cs) navíc pokrývají dlouhodobý ústup kontaminace, otevření zóny a trvalé vyřazení zničené elektrárny.

### Omezení kalibrace

Technologická generace vychází z přibližného roku uvedení do provozu v katalogu. Závažnost poškození, pravděpodobnost úniku, sanační výdaje, trvání omezení a přenos zátěže do sousedních regionů jsou herní předpoklady. Dvě semena a řízené výchozí události ověřují návaznost mechanismů. K odvození skutečné četnosti havárií by byla potřeba další data. Rozptyl je omezen na sousedství regionů bez modelování fyzikálních dávek nebo počasí.

## Dlouhodobá kalibrace provozních havárií a následků úniku

### Výběr vzorku a zdroje

Pro četnost používáme čtyři semena z předchozích zkoušek energetiky a bezpečnosti. Každý svět běží od ledna 2000 do prosince 2009 s veškerou denní simulací a běžnými náhodnými událostmi. Ve větvi `natural` se nevkládá konflikt ani havárie. Dvě samostatné sedmileté větve `release` začínají po první uzávěrce vloženým únikem při válce. Slouží ke sledování sanace, kontaminace, obnovy výroby a návratu obyvatel. Do odhadu četnosti nevstupují.

- [Výroční zpráva MAAE za rok 2000](https://www.iaea.org/sites/default/files/anrep2000_full.pdf) uvádí 438 provozovaných energetických reaktorů na konci roku. Ve hře je na počátku 195 areálů, z nichž některé sdružují více bloků.
- [MAAE, Nuclear Power Reactors in the World, vydání 2025](https://www-pub.iaea.org/MTCD/Publications/PDF/RDS-2-45_web.pdf) uvádí přes 20 163 reaktororoků zkušeností. [Přehled World Nuclear Association](https://world-nuclear.org/information-library/safety-and-security/safety-of-plants/safety-of-nuclear-power-reactors) rozlišuje tři závažné havárie civilní výroby na více než 20 tisících reaktororoků. Při prostém přepočtu na velikost flotily z roku 2000 jde přibližně o 0,065 události za světový rok. Toto hrubé měřítko směšuje různé generace, období i příčiny včetně vnějších katastrof. Tři případy nestačí k určení přesné pravděpodobnosti pro současné elektrárny.
- [UNSCEAR, hodnocení následků Fukušimy](https://www.unscear.org/unscear/en/areas-of-work/fukushima-report-faq.html) rozlišuje expozici obyvatel, zdravotní následky a dopady evakuace. Herní index zátěže vyjadřuje souhrnné nároky na služby. Nelze ho převádět na počty lidí s konkrétní diagnózou.

### Postup pro zopakování

Po sestavení CLI podle úvodu lze spustit měření následujícími příkazy.

```sh
cli=src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll
for seed in 193 827 1701 8137
do
  dotnet "$cli" plant-audit data/scenarios/00-world.json "$seed" 120 natural > ".local/nuclear/natural-$seed.csv"
done
for seed in 1701 8137
do
  dotnet "$cli" plant-audit data/scenarios/00-world.json "$seed" 84 release > ".local/nuclear/release-$seed.csv"
done
python3 scripts/plant-calibration.py --months 120 .local/nuclear/natural-*.csv
python3 scripts/plant-calibration.py --months 84 --branch release .local/nuclear/release-*.csv
```

Základní jednotka je areál způsobilý k provoznímu losování v daném měsíci. Plánované výměny paliva, odstávky, likvidace a opravy včetně závěrečné kontroly jsou vyloučeny. Při opakovaném poškození stále probíhající havárie se prodlužuje sanace. Případné úplné zničení tvoří samostatnou eskalaci. V každém měsíci kontrolujeme výrobu vůči kapacitě a spotřebě paliva, výskyt duplicit v evidenci regionů a soulad losování s historií havárií.

Očekávaný počet je součet individuálních pravděpodobností před losováním. Starý vzorec se přepočítává na stejných způsobilých areálech a při stejném průběhu světa. Jde o porovnání sazeb, samostatný svět se starou verzí by se po odlišné havárii mohl vyvíjet jinak. Součin pravděpodobností přežití bez havárie je orientační při zaznamenaném průběhu expozice. Interval četnosti pozorovaných událostí předpokládá Poissonův proces. Výsledky nelze vydávat za přesnou předpověď skutečných havárií.

Koeficient 0,000013 za měsíc se upravuje podle velikosti areálu, stáří, personálu, infrastruktury a bezpečnostního standardu. Cílem je držet provozní riziko pod hrubým historickým měřítkem zahrnujícím i vnější příčiny. Konkrétní váhy jsou návrhové předpoklady. Simulace nepředepisuje minimální počet havárií ani konkrétní rok nebo zemi.

### Čtyři desetileté světy

| Semeno | Způsobilé měsíce areálů | Původní očekávání | Nové očekávání | Provozní havárie | Válečné havárie | Nové úniky |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 193 | 22 731 | 0,106 | 0,294 | 0 | 0 | 0 |
| 827 | 22 687 | 0,107 | 0,297 | 0 | 1 | 0 |
| 1701 | 22 640 | 0,107 | 0,296 | 1 | 1 | 0 |
| 8137 | 22 737 | 0,107 | 0,297 | 0 | 0 | 0 |
| Celkem | 90 795 | 0,426 | 1,184 | 1 | 2 | 0 |

Čtyři světy daly celkem 7 566,25 způsobilých roků provozu jednotlivých areálů. Očekávaná četnost provozních havárií stoupla na 0,0296 za světový rok, tedy v průměru jednu za 34 světových let. Za tohoto průběhu expozice vychází i pravděpodobnost zcela nulového výsledku přibližně 31 %. Pozorovaná sazba byla 0,132 události na tisíc způsobilých roků provozu areálu. Orientační 95% interval od 0,003 do 0,736 je široký. Data připouštějí i původní sazbu a přesnou velikost změny z nich nelze určit.

K provozní havárii došlo při uzávěrce ledna 2009, takže část opravy leží za koncem měření. Obě válečné havárie nastaly dříve, ve 23. a 31. měsíci příslušných světů. Všech 480 měsíčních bilancí prošlo kontrolami, všechny čtyři světy prošly kontrolou obnovitelnosti. Do žádného z těchto běhů nevstoupila kontaminace z elektrárny. Následná oprava návratů při kontaminaci se proto týkala pouze řízených větví.

### Dlouhodobé následky vloženého úniku

V první verzi měření se ve 30. měsíci větve 1701 objevilo 309 202 vysídlených osob. Příčinou bylo započítání další vzdálené válečné havárie bez úniku a již vysídleného obyvatelstva jejího regionu. Po omezení měření na regiony spjaté s původním únikem a po opravě návratů ukázal opakovaný běh pro stejný měsíc 3 266 lidí. Celosvětové ukazatele nových událostí zůstávají oddělené od regionálního sledování následků. Vysídlení v dotčených regionech nadále zahrnuje i další místní příčiny.

Druhou chybou bylo započtení přetrvávající potřeby péče jako intenzity bojů. To blokovalo vydávání povolení k návratu také tam, kde už skončily boje. Zdravotní zátěž a omezení produkce zůstávají součástí regionálních účtů. Mimo uzavřenou část území lze postupně obnovovat osídlení podle reálné dostupnosti bydlení a základních služeb.

| Výsledek ve sledovaných regionech nebo domácí síti | 1701 | 8137 |
| --- | ---: | ---: |
| Kontaminované regiony včetně zahraničních | 6 | 6 |
| Z toho zahraniční | 2 | 2 |
| Nejvíce vysídlených osob | 7 476 | 7 005 |
| Vysídlené osoby po třech letech | 1 634 | 1 623 |
| Vysídlené osoby po sedmi letech | 0 | 0 |
| První měsíc s obnovenou výrobou | 41 | 36 |
| První měsíc bez územního omezení návratu | 43 | 43 |
| První měsíc bez vysídlených osob | 75 | 75 |
| Součet měsíčních nouzových výdajů domácí sítě v mil. USD | 253,55 | 223,58 |

Po sedmi letech zůstávalo přibližně 25 až 26 % počátečního součtu indexů zátěže půdy, méně než 0,5 % u vody a přibližně 18 % u zátěže péče. Jde o podíly vůči první uzávěrce v šesti regionech. Přetrvávající účinky tedy trvají déle než omezení návratu. Před opravou zůstávalo v obou případech na konci období 3 871 vysídlených. Obě opakování prošla všemi 84 měsíčními kontrolami i závěrečnou kontrolou obnovitelnosti.
