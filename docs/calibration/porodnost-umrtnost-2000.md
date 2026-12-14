# Regionální porodnost a úmrtnost v roce 2000

[Katalog místních sazeb](../../data/catalogs/regional-vital-rates-2000.json) pokrývá 726 herních regionů ve 23 zemích. K původním 14 českým krajům, 16 německým zemím a 47 japonským prefekturám přibylo osm slovenských krajů, 117 oblastí v dalších pěti zemích, 215 oblastí USA, Španělska, Francie a Nizozemska a 112 oblastí Itálie, Kanady a Austrálie. Dalších 115 regionů pokrývají údaje z Argentiny, Bulharska, Kolumbie, Islandu, Jižní Koreje a Litvy. [Rusko](rusko-2000.md) přidává 82 oblastí. V ostatních 2 744 regionech používá hra odhad založený na [národní nebo územní řadě OSN](https://population.un.org/wpp/) s místními úpravami podle modelu. Počet regionů s přímým podkladem v příkazu `m3-coverage` vyžaduje konkrétní regionální publikaci. Samotné rozlišení sazeb podle hustoty osídlení už k tomu nestačí.

## Slovenské kraje

[Zdravotnícka ročenka Slovenskej republiky 2000, tabulka 1.2](https://www.nczisk.sk/Documents/rocenky/rocenka_2000.pdf#page=14) uvádí údaje Štatistického úradu SR. Dělíme počty živě narozených a zemřelých v kraji za rok 2000 jeho stavem obyvatel k 1. červenci 2000. Součet osmi krajů činí 5 400 679 obyvatel, 55 151 živě narozených a 52 724 zemřelých. V Bratislavském kraji vychází z 4 895 narozených, 5 839 zemřelých a 617 129 obyvatel přibližně 7,93 a 9,46 ‰.

Import vybírá z [ročenek](../../data/research/inbox/m4-local-demography/svk-original-regional-and-district-vital-events-1999-2001/packet.json) pouze osm krajů a národní kontrolu za rok 2000. Další okresní řádky by stejné osoby započetly podruhé. Všech 16 počtů událostí se shoduje s [regionálními řadami Eurostatu](../../data/research/inbox/m4-local-demography/svk-regional-vital-events-and-age-profiles-1999-2001/packet.json). V tabulce `demo_r_gind3` chybějí sazby roku 2000 pro sedm z osmi krajů, proto používáme pro všechny kraje shodnou dobovou metodiku.

## Další země

[Eurostat, tabulka demo_r_gind3 za rok 2000](https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/demo_r_gind3?lang=en&freq=A&time=2000) zveřejňuje hrubé míry porodnosti a úmrtnosti (`GBIRTHRT`, `GDEATHRT`) na tisíc osob [průměrné roční populace](https://ec.europa.eu/eurostat/cache/metadata/en/demo_r_gind3_esms.htm). Hra přebírá publikované sazby s přesností na desetinu promile. [Dávka 610 hodnot](../../data/research/inbox/m4-local-demography/eurostat-regional-birth-and-death-rates-2000/packet.json) uchovává také kontrolní počty osob k 1. lednu (`JAN`), živě narozených (`LBIRTH`) a zemřelých (`DEATH`). Každá položka uvádí statistický kód území, název a přiřazení k hernímu regionu.

| Stát | Území | Obyvatel 1. ledna | Živě narození v regionech / celé zemi | Zemřelí v regionech / celé zemi |
| --- | --- | ---: | ---: | ---: |
| Rakousko | 9 spolkových zemí, NUTS 2 | 8 002 186 | 78 200 / 78 268 | 76 900 / 76 780 |
| Švýcarsko | 26 kantonů, NUTS 3 | 7 164 444 | 78 450 / 78 458 | 62 550 / 62 528 |
| Finsko | 19 regionů včetně Åland, NUTS 3 | 5 171 302 | 56 742 / 56 742 | 49 339 / 49 339 |
| Rumunsko | 41 žup a Bukurešť, NUTS 3 | 22 455 485 | 234 521 / 234 521 | 255 820 / 255 820 |
| Švédsko | 21 krajů, NUTS 3 | 8 861 426 | 90 441 / 90 441 | 93 461 / 93 461 |

Hranice odpovídají regionům scénáře a retrospektivním řadám Eurostatu. Samostatnou položkou Finska jsou Ålandy (`FI200` odpovídá `ALD`). Bukurešť a Ilfov zůstávají oddělené. Tato shoda sama o sobě nepotvrzuje dobové hranice každé obce. Výchozí počty obyvatel ve scénáři se nemění.

Lednové počty obyvatel se ve všech pěti zemích sčítají přesně na národní údaj. Jako váhy slouží pouze ke kontrole, že souhrn regionálních sazeb leží do 0,1 ‰ od národní sazby. Počty událostí jsou v rakouských regionech násobky 100 a ve švýcarských násobky 10. U těchto dvou zemí připouštíme v součtu odchylku do poloviny příslušného kroku na region. Jde o předpoklad zaokrouhlení. U ostatních zemí se počty událostí musí shodovat přesně.

Belgie zůstává u modelového odhadu. Stejná tabulka uvádí 115 000 živě narozených v součtu 11 regionů a 116 396 celostátně. Rozdíl zatím zůstává nevysvětlený. U Bulharska pomohlo rozlišení živě a mrtvě narozených v původních výkazech NSI.

## USA, Španělsko, Francie a Nizozemsko

[Dávka 917 pozorování](../../data/research/inbox/m4-local-demography/usa-esp-fra-nld-resident-vital-statistics-2000/packet.json) obsahuje zveřejněné hodnoty i kontrolní územní celky. Záznamy typu `other` slouží pouze ke kontrole pokrytí. Hra z této dávky nemění počáteční stavy ani hranice.

### USA

Počty živě narozených a zemřelých podle bydliště uvádějí [NCHS, tabulka 10](https://www.cdc.gov/nchs/data/nvsr/nvsr50/nvsr50_05.pdf#page=40) a [NCHS, tabulka 33](https://www.cdc.gov/nchs/data/nvsr/nvsr50/nvsr50_15.pdf#page=96). V původním vydání pracoval úřad s odhadem obyvatelstva vycházejícím ze sčítání v roce 1990. [Pozdější tabulka 3](https://www.cdc.gov/nchs/data/nvsr/nvsr51/nvsr51_05.pdf#page=19) potvrzuje počty zemřelých za rok 2000 a pro státy uvádí přepočtené sazby s počtem obyvatel k 1. dubnu 2000.

Pro obě míry používáme stejné [sčítání k 1. dubnu](https://www2.census.gov/programs-surveys/decennial/tables/2000/2000-quick-facts/tab05.pdf) jako přiblížení průměrné populace roku 2000. Součet 50 států a federálního distriktu přesně odpovídá 281 421 906 obyvatelům, 4 058 814 narozeným a 2 403 351 zemřelým. Distrikt Columbia (`US-DC`) a stát Washington (`US-WA`) mají ve scénáři stejný název, proto se přiřazují samostatně podle identifikátoru.

Portoriko má vlastní řádek sčítání. Pro Americkou Samou, Guam, Severní Mariany a Americké Panenské ostrovy používáme [tabulku 1307 statistické ročenky USA](https://www2.census.gov/prod2/2004pubs/03statab/outlying.pdf#page=3). Sousední tabulka 1306 uvádí u Portorika 28 369 zemřelých. Pro výpočet používáme 28 365 podle shodných údajů obou vydání NCHS. Každé z pěti území dostává vlastní míry mimo národní součet. Menší odlehlé ostrovy USA (`UMI`) zůstávají u odhadu.

### Španělsko

Přebíráme [porodnost INE 1470](https://www.ine.es/jaxiT3/files/t/es/csv_bdsc/1470.csv) a [úmrtnost INE 1482](https://www.ine.es/jaxiT3/files/t/es/csv_bdsc/1482.csv) za rok 2000 pro 50 provincií a dvě autonomní města. Podle [metodiky INE](https://ine.es/metodologia/t20/metodologia_idb.pdf) se sazby vztahují k průměrnému počtu obyvatel. Samostatné provincie Las Palmas a Santa Cruz de Tenerife mají vlastní sazby. Přímá tabulka tak řeší rozdílné členění Kanárských ostrovů u Eurostatu. Národní sazby INE jsou 9,78 a 8,82 ‰. Při orientačním vážení výchozí populací hry vychází 9,775 a 8,821 ‰.

### Francie a Nizozemsko

Ze stejné tabulky Eurostatu přebíráme 12 evropských nizozemských provincií NUTS 2. Kontrolní počet obyvatel je 15 863 950. Nizozemský Karibik leží mimo tuto řadu. U Francie používáme 92 departementů evropské části a samostatně Martinik, Francouzskou Guyanu a Réunion. Každý z 13 evropských celků NUTS 1 i tři dostupné zámořské celky NUTS 2 ověřujeme zvlášť, protože řada za celou zemi zahrnuje i další území. Stejně jako u Rakouska předpokládáme zaokrouhlení regionálních počtů událostí na stovky.

Herní polygon `FR-93` obsahuje vedle Bobigny také středy Paříže, Nanterre a Créteil. Údaje za čtyři departementy `FR101`, `FR105`, `FR106` a `FR107` se započítají jen při kontrole Île-de-France. Samotné Seine-Saint-Denis nelze vztáhnout na celý polygon a přesné překrytí hranic všech čtyř departementů zůstává otevřené. Proto zde, na Guadeloupu, Mayotte a dalších nepřiřazených územích zůstává odhad.

## Itálie, Kanada a Austrálie

[Dávka 484 hodnot](../../data/research/inbox/m4-local-demography/ita-can-aus-regional-birth-and-death-rates-2000/packet.json) obsahuje vedle místních vstupů i geografické a národní kontroly. Publikované odhady obyvatel Kanady a Austrálie mají ve výpisu vlastní označení.

### Itálie

[ISTAT, Popolazione e movimento anagrafico dei comuni, rok 2000](https://ebiblio.istat.it/digibib/Demografia/Movimentostatocivile/IST0005035Pop_mov_ana_com_2000.pdf) uvádí v tabulce 1.7 na stranách 26–29 počty živě narozených a zemřelých podle bydliště. Přebíráme sloupec „Totale MF“ za obě pohlaví včetně událostí zapsaných ze zahraničí. Dělíme je průměrným stavem obyvatel z tabulky 1.6 na stranách 24–25. Jde o průměr stavu k 1. lednu a 31. prosinci 2000. Například Řím měl průměrně 3 833 310 obyvatel, 36 121 narozených a 34 003 zemřelých.

Součty 103 provincií za 20 regionů odpovídají 543 039 narozeným a 560 241 zemřelým. Valle d'Aosta je v ročence zároveň provincií i regionem, do celku vstupuje jednou. Národní průměrný stav činí 57 761 956 osob. Součet zveřejněných průměrů provincií je o 25 osob vyšší. U průměrů připouštíme zaokrouhlení jednotlivých hodnot na celé osoby. Počty událostí musejí souhlasit přesně. Pozdější Eurostat v řadě `demo_r_gind3` uvádí za Itálii 555 502 zemřelých. Ve všech 93 přiřazených provinciích přebíráme počty událostí i obyvatel ze stejného vydání ISTAT.

Přímo přebíráme 93 provincií. Ze [změn italských správních jednotek](https://www.istat.it/wp-content/uploads/2016/12/C01.pdf#page=6) a [popisu vzniku provincií v roce 2009](https://www.istat.it/wp-content/uploads/2011/05/bilanciodemografico-new.pdf#page=8) vyplývá rozdíl oproti 110 jednotkám v atlasu. Deset původních řádků tedy slouží pouze ke kontrole. V atlasu se to týká osmi sardinských provincií, Milána a Monzy, Ascoli Piceno a Ferma, Bari, Foggie a Barletta-Andria-Trani i přesunu sedmi obcí mezi Pesarem a Rimini. V těchto 17 herních regionech zůstává odhad. Janov odpovídá kódu `IT-GE` a Bolzano kódu `IT-BZ`, přestože herní názvy připomínají celé širší regiony.

### Kanada

[Statistics Canada, Annual Demographic Statistics 2005](https://www150.statcan.gc.ca/n1/pub/91-213-x/91-213-x2005000-eng.pdf#page=241) uvádí v tabulce 6.2 míry za kalendářní rok 2000 ve všech deseti provinciích a třech teritoriích. Kontrolujeme je proti počtům událostí podle bydliště z tabulky 6.1 a odhadu obyvatel k 1. červenci z tabulky 1.1. Národní součty jsou 30 689 035 obyvatel, 327 882 narozených a 218 062 zemřelých.

Pořadí sloupců v textové vrstvě PDF vyžadovalo kontrolu. Samostatné zprávy o [narozeních](https://www150.statcan.gc.ca/n1/daily-quotidien/020926/dq020926c-eng.htm) a [úmrtích](https://www150.statcan.gc.ca/n1/daily-quotidien/030925/dq030925c-eng.htm) potvrzují pro Newfoundland a Labrador 4 869 narozených a 4 339 zemřelých, pro Ostrov prince Edwarda 1 441 a 1 229. Nunavut a Severozápadní teritoria mají vlastní řádky.

### Austrálie

Australian Bureau of Statistics poskytuje pro rok 2000 [porodnost](https://data.api.abs.gov.au/rest/data/ABS,BIRTHS_SUMMARY/all?startPeriod=2000&endPeriod=2000&format=csvfilewithlabels) a [úmrtnost](https://data.api.abs.gov.au/rest/data/ABS,DEATHS_SUMMARY/all?startPeriod=2000&endPeriod=2000&format=csvfilewithlabels) podle obvyklého bydliště a roku registrace. Rok registrace může být pozdější než datum události. Používáme zveřejněné hrubé sazby za obě pohlaví. Ověřujeme je proti počtům událostí a odhadu obyvatel k 30. červnu. Stejně jako u Kanady se kontrolní výpočet smí odchýlit od zaokrouhlené sazby nejvýše o 0,05 ‰.

Z osmi státních a teritoriálních řádků přebíráme Victorii, Queensland, Jižní Austrálii, Západní Austrálii, Severní teritorium a Teritorium hlavního města. Podle [vymezení ABS](https://www.abs.gov.au/ausstats/abs%40.nsf/ProductsbyReleaseDate/F886C1E5F565EF95CA257C12000CA035%3FOpenDocument) spadá ostrov Lorda Howa pod Nový Jižní Wales a případné obyvatelstvo ostrova Macquarie pod Tasmánii. V atlasu jsou ostrovy samostatné, a tak oba širší řádky používáme jen při kontrole.

Celá Austrálie má ve výkazech 19 028 802 obyvatel, 249 636 narozených a 128 291 zemřelých. [Samostatná kategorie dalších teritorií](https://www.abs.gov.au/AUSSTATS/abs%40.nsf/39433889d406eeb9ca2570610019e9a5/d7fc58dff2171fcbca256de1007fe905%21OpenDocument) zahrnuje Vánoční ostrov, Kokosové ostrovy a Jervis Bay. Národní hodnoty převyšují součty osmi řádků o 2 618 obyvatel, 41 narozených a osm zemřelých. Rozdíl mezi území nerozdělujeme.

## Argentina, Bulharsko, Kolumbie, Island, Jižní Korea a Litva

[Dávka za rok 2000](../../data/research/inbox/m4-local-demography/arg-bgr-col-isl-kor-ltu-regional-vital-statistics-2000/packet.json) obsahuje počty událostí, populační základ a obě publikované sazby pro každou oblast. Hra přebírá sazby na tisíc osob. Import ověřuje počet obyvatel, narozených a zemřelých proti celostátním součtům i zaokrouhlení jednotlivých sazeb. Přípustná odchylka je 0,05 ‰ u argentinských a bulharských údajů a 0,0005 ‰ v tabulkách OECD.

### Argentina

[DEIS, řada 5 č. 44, tabulka 1](https://www.argentina.gob.ar/sites/default/files/serie5nro44.pdf#page=14) uvádí 23 provincií a samostatné město Buenos Aires podle bydliště. Město má porodnost 14,3 ‰ a stejnojmenná provincie 17,5 ‰. Podřádek obcí Velkého Buenos Aires je součástí provincie. Jmenovatelem je [střední stav](https://www.argentina.gob.ar/salud/deis/ses/definiciones) z INDEC. Registrace z roku 2000 zahrnují děti narozené v letech 1999 a 2000, čímž přibližují samotný rok narození.

K národním 701 878 živě narozeným a 277 148 úmrtím patří také zahraniční bydliště (179 narozených a 169 úmrtí) a neurčené bydliště (2 977 narozených a 1 561 úmrtí). Tyto případy se mezi regiony nerozdělují.

### Bulharsko

V [tabulce NSI 866](https://www.nsi.bg/en/infostat/866) se 74 234 narozených dělí na 73 679 živě a 555 mrtvě narozených. Ve všech 28 oblastech se součet obou kategorií přesně shoduje s regionální položkou živě narozených v datech Eurostatu a OECD. Proto používáme přímo [porodnost NSI 107](https://www.nsi.bg/en/infostat/107) a [hrubou úmrtnost NSI 83](https://www.nsi.bg/en/infostat/83). Kontrolní výpočet používá živě narozené z tabulky 866, [úmrtí všech věkových skupin NSI 1034](https://www.nsi.bg/en/infostat/1034) a [průměrnou populaci NSI 362](https://www.nsi.bg/en/infostat/362). Ve všech pěti tabulkách je třeba zvolit rok 2000, celou zemi a 28 oblastí, u bydliště a pohlaví vždy součet. Celostátně vychází 8 170 172 obyvatel a 115 087 úmrtí. Hlavní město Sofie (`BG-22`) a okolní oblast (`BG-23`) mají různé sazby.

### Regionální statistiky OECD

[OECD Regional demography 2.4](https://data-explorer.oecd.org/vis?df%5Bag%5D=OECD.CFE.EDS&df%5Bds%5D=dsDisseminateFinalDMZ&df%5Bid%5D=DSD_REG_DEMO%40DF_DEMO&df%5Bvs%5D=2.4) poskytuje přímé sazby za obě pohlaví. Dávka uvádí oba dotazy SDMX a kontrolní součty jednotlivých souborů. Živě narození mají věkový kód `Y0`, úmrtí a obyvatelstvo `_T`. Používáme referenční počty obyvatel příslušné tabulky za rok 2000. Národní kontroly zahrnují i řádky, které kvůli odlišným hranicím nelze přímo použít.

| Země | Úroveň | Použité oblasti z původních | Obyvatel | Živě narozených | Úmrtí s přiřazenou oblastí |
| --- | --- | ---: | ---: | ---: | ---: |
| Kolumbie | TL2 | 32 z 33 | 39 140 080 | 750 937 | 183 782 |
| Island | TL3 | 7 z 8 | 279 049 | 4 315 | 1 828 |
| Jižní Korea | TL3 | 14 z 16 | 47 008 111 | 640 089 | 248 740 |
| Litva | TL3 | 10 z 10 | 3 512 074 | 34 149 | 38 919 |

- V Kolumbii [DANE, tabulka 19](https://biblioteca.dane.gov.co/media/libros/COL_ESTADISTICA_2000_2010_TOMO1.PDF#page=63) uvádí 187 432 úmrtí. Rozdíl přesně odpovídá 3 650 případům v řádku OECD `COZZ` bez přiděleného regionu. Ostrov [Malpelo patří do Valle del Cauca](https://www.parquesnacionales.gov.co/wp-content/uploads/2020/10/plan-de-manejo-sff-malpelo.pdf#page=19). Atlas obě části rozděluje, společný řádek `CO76` tak slouží jen ke kontrole.
- Islandský řádek `IS011` zahrnuje Reykjavík i okolí. Obě části v atlasu zůstávají u odhadu. Počty obyvatel východu a jihu odpovídají [dobovému členění](https://hagstofas3bucket.hagstofa.is/hagstofan/media/public/5d8485c6-cc0f-4438-8f60-02a0f6e1211e/pub_doc_aojkSbb.pdf#page=50). Hornafjörður přešel z východu na jih [až v prosinci 2020](https://statice.is/publications/news-archive/inhabitants/a-change-to-the-regional-classification/).
- V Jižní Koreji vznikl [Sedžong v roce 2012](https://theme.archives.go.kr/next/organ/viewDetailInfo.do?code=OG0061487&isProvince=Y&mapInfo=mapno17) z částí [dvou provincií Čchungčchong](https://elaw.klri.re.kr/eng_mobile/viewer.do?hseq=60053&key=10&type=part). Hra ponechává odhad pro město a obě provincie.

## Obnova a ověření

Příkaz `node scripts/prepare-regional-vital-rates-2000.mjs` obnoví katalog z uložených dávek. Kontroluje rozsah každé země, období, jednotky i součty. Následně přidej ruské vstupy příkazem `python3 scripts/prepare-russia-2000.py`. Test historických sazeb v [SecurityTests.cs](../../tests/WorldSim.Tests/SecurityTests.cs) pro každý ze 726 regionů ověřuje výsledky běžného lednového kroku. Počty prvního měsíce vycházejí z počtu obyvatel ve hře násobeného dvanáctinou roční sazby a zaokrouhleného dolů. Jde o modelované měsíční výsledky. Od roku 2001 se sazby dále řídí vývojem národních řad.
