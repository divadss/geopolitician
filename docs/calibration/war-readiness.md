# Vedení války ve World 2000

Kalibrace používá [denní krok hry](../../src/WorldSim.Simulation/SecuritySimulation.cs).
Vstupem je svět k 1. lednu 2000, deklarace konfliktu a semeno náhodných událostí.
Pohyby, nákupy, výrobu, boj, vyjednávání a další vstupy států řídí hra.
Výpočet zachovává samostatný chod ekonomiky i ostatních zemí.
Příkazy k pohybu jednotek hráč nedostává.

## Rozsah změn

| Bod | Co se počítá v denním kroku |
|---|---|
| 1 | Velení uchovává hlavní směr na 75 až 120 dní. Zánik fronty nebo delší izolace umožní přehodnocení. |
| 2 | Riziko ztrát je index z poměru hlášeného odporu, stavu zásob, stresu a kvality velení. Ovlivňuje výběr směru a odklad postupu. |
| 3 | Plán vyčlení 25 až 40 % záloh podle rizika a schopností velitelů. Při nouzi mohou být zálohy uvolněny. |
| 4 | Spojenci synchronizují první možný nástup podle začátku války ve čtrnáctidenních intervalech. |
| 5 | Vedlejší, zásobený směr může krýt hlavní útok. Klamný manévr mění rozložení sil a účinek součinnosti. |
| 6 | Doktrína upravuje použití dělostřelectva, manévru, kombinovaných sil nebo obrany do hloubky. |
| 7 | Izolace, selhání zásobování a zkušenost z boje mění váhu rizika při dalším plánování. Zkušenost postupně klesá. |
| 8 | Štáb hodnotí informace, zkušenosti a připravenost. Místní velení závisí i na důstojnících a výcviku. |
| 9 | Rozkazy mají prodlevu, někdy se postup změní na krytí. Rušení dále zhoršuje koordinaci. |
| 10 | Málo hodnotné izolované pozice se při vysokém stresu a existující cestě mohou vyklidit. |
| 11 | Podíl vodních ploch a mokřadů určuje obtížnost přechodu. Boje poškozují mosty. |
| 12 | Dostupní ženisté opravují přechody a snižují překážku při překonání řeky. |
| 13 | Zaminování se ukládá pro obě strany linie. Odminování závisí na podpoře a počasí. |
| 14 | Zastavěnost, hory, lesy a suché oblasti mění podmínky manévru a palby. |
| 15 | Podnebí a roční doba na příslušné polokouli ovlivňují sníh, bahno, horko a deště. |
| 16 | Výcvik rozlišuje stálou službu, brance, zálohy a mobilizované. Smíšená služba má podíly podle země a roku. |
| 17 | Úmrtí, vystavení boji a poruchy velení oslabují důstojnický sbor. Doplnění trvá déle než jeden měsíc. |
| 18 | Dezerce, vzpoura a kapitulace reagují na izolaci, stres a rozpady morálky. |
| 19 | Součinnost obrněnců, pěchoty, dělostřelectva a letectva vyžaduje místní techniku, velení a zásoby. |
| 20 | Každá strana může postupně vybudovat až tři obranná pásma. |
| 21 | Národní sklad odděluje pěchotní, tankovou, hlavňovou, raketovou a leteckou munici, díly a palivo v tunách. Každý člen koalice hradí palbu vlastní techniky. [Bilance munice](nuclear-policy.md#vlastnictví-munice) rozlišuje výdej a ztráty ve skladech a při přepravě. |
| 22 | Náhrady tanků, ostatních obrněnců a děl mají samostatné denní výkony, zlomky se přenášejí. |
| 23 | Přestavba průmyslu nabíhá a ustupuje postupně. Mění výrobní kapacitu a využití civilních pracovníků. |
| 24 | Mobilizace a lidé vyslaní do ciziny ubírají kvalifikované pracovníky. |
| 25 | Závislost dílů na dovozu vychází z domácí výroby, nákupů a omezení dodavatelů. |
| 26 | Kompatibilita darů závisí na technické rodině a spojenectví. Nepoužitelná část nedoplní sklad příjemce. |
| 27 | Týdenní přesuny mezi sousedními bezpečnými sklady odečítají přebytek ze zdroje a zabírají kapacitu obou míst. |
| 28 | Silniční a železniční síť sdílí omezenou kapacitu s přesuny armád. |
| 29 | Přepravní zátěž, nedostatek paliva a konverze snižují průchodnost civilní dopravy. |
| 30 | Nedostatek pěchotní munice může vyčerpat konečnou předválečnou zásobu výstroje. Obnova vyžaduje nové dodávky. |
| 31 | Hlídky poměřují místní síly podle dojezdu, podpory a protivníka. Účastní se i spojenci. |
| 32 | Miny a blokády působí u konkrétního terminálu. Jiný přístav ve stejné zemi zůstává použitelný. |
| 33 | Doprovod funguje i bez letadlové lodě. Objem ohrožené obchodní tonáže vychází z provozu daného přístavu. |
| 34 | Vzdálené předmostí závisí i po prvním vylodění na průchodnosti trasy, palivu a opakovaných dodávkách. |
| 35 | Námořní dojezd omezuje vytrvalost a doplňování na moři. Zahraniční stanice vyžaduje platnou dohodu. |
| 36 | Letecká převaha je lokální, reaguje na průlety, doprovod a ztráty. Při nečinnosti slábne. |
| 37 | Potlačení obrany přetrvává po útocích na letiště a elektronicky podporovaných zásazích, denně slábne o 3 %. |
| 38 | Ztráty letadel snižují dostupnost pilotů. Kurzy podle možností země trvají 360 až 660 dnů. |
| 39 | Rušení ovlivňuje součinnost, přesnost a využití průzkumu v zasaženém regionu. |
| 40 | Samostatné kontroly letecké kampaně a ponorkových ztrát mají vlastní časová okna a tři semena. |
| 41 | Nepřímý účastník odesílá skutečné skladové zásoby. Náklad se odečte při odjezdu, připíše při doručení a při zrušení cesty se vrátí. |
| 42 | Vyslaní frekventanti dočasně chybějí při nasazení. Dokončený devadesátidenní výcvik zlepší připravenost. |
| 43 | Zahraniční dobrovolníci dočasně sníží mobilizovatelné zálohy dárce a posílí příjemce. Bojové kontingenty spojenců používají existující sestavy. |
| 44 | Nepřátelství k protivníkovi umožní nepřímou podporu státu bez vyhlášení války sponzorem. |
| 45 | Výstroj s podmínkou domácí obrany nepomáhá při zahraničním útoku. |
| 46 | Postoj člena koalice k míru zohledňuje plnění vlastního cíle. |
| 47 | Jednotliví spojenci mohou uzavřít separátní příměří. Stabilizace dohody trvá 21 až 49 dnů podle účastníků a rozdílů v postojích. |
| 48 | Intenzivní boj u hranic může vyvolat incident v sousední zemi. Opakování zvyšuje její ochotu zasáhnout. |
| 49 | Jaderná pohotovost stoupá i klesá po stupních 0 až 3. Mění obavy soupeřů, ochotu vstoupit do války a jednání. Sama nespouští útok. |
| 50 | Schopní spojenci a dárci mohou chránit napadenou stranu pět let po míru. Při novém napadení záleží na věrohodnosti garance. |

## Jak výsledky zopakovat

Po sestavení `dotnet build WorldSim.slnx -c Release` spusť `python3 scripts/world-war-calibration.py --jobs 4 --out /tmp/world-war.csv`.
Příkaz volá `front-audit data/scenarios/00-world.json` s volbou `--losses`.
Pro Rusko proti USA přidává tento režim Čínu na ruskou stranu. U uzavřených konfliktů
končí pozorování nejvýše sedm dní po míru. Délka války se měří do uzavření míru.
[Kontrolní tabulka](world-war.csv) obsahuje také zmrazené hodnoty před úpravou.
Pro vlastní srovnání lze předat adresář původních výstupů pomocí `--baseline` a nové
výstupy pomocí `--reports`, například `RUSUSA-17-780.json`. Bez původních výstupů
zůstávají srovnávací sloupce prázdné.

Kontrola ověřuje součty padlých, zajatých, ztracené techniky a nákladu,
jedinečnost sektorů a návaznost časových řad. U všech vedených skladů kontroluje
meze zásob, termíny uzávěrky, součet podílů letců v kurzech, lidi vyslané do ciziny
a ztracenou tonáž. Sloupec `low_supply_country_days` sčítá dny členů konfliktu,
kdy krytí některé položky kleslo pod 75 %. `min_shell_pct` je nejnižší konečná
naplněnost mezi účastníky s nenulovou kapacitou. Údaje o národních skladech,
pomoci, hlídkách a pohotovosti mohou zahrnovat i souběžné konflikty účastníků.
Počty úmrtí a bojových dnů patří pouze sledovanému konfliktu.

## Nastavení a meze přesnosti

* V prvním průchodu kontrola zachytila chybu při kombinování záloh. Nový výpočet dodržuje původní minimum 25 % plánu. Nouzové uvolnění se provede až při přidělování sil.
* V dalším průchodu zůstaly v koaliční válce na konci 120. dne všem třem hlavním účastníkům plné sklady. Zásoba se nově odvozuje od 24 až 66 dní standardního odběru podle připravenosti místo 36 až 90. Výchozí denní výrobní podíl se změnil z 1/90 na 1/135 cílové náplně. Při plné intenzitě připadá na nasazené dělo 1,25 t denně a na zapojeného vojáka 5 kg pěchotní munice. Skutečná spotřeba se krátí intenzitou kontaktu. Hodnoty slouží k testování citlivosti, historická data pro každý stát nemáme.
* V pilotu se část koaliční palby chybně připisovala i zemím bez příslušné techniky. Po opravě přispívají ke spotřebě munice děl a letecké výzbroje nasazené kusy konkrétního člena. Velký stát s malým zapojením pozemních sil může i nadále doplnit domácí sklady. Nedostupnost zásob na frontě se sleduje odděleně.
* Rozložení řek vychází z regionálního pokryvu, mosty a obranná pásma jsou ve stavu bojiště. Používáme [fyzické charakteristiky regionů](../../data/catalogs/physical-atlas-2000.json) a [výchozí inventář](../../data/catalogs/equipment-2000.tsv). Nové koeficienty spotřeby, výcviku, zpoždění a průmyslu jsou předpoklady simulace. Původ dílů a schopnost údržby aproximuje domácí průmysl a dostupnost zahraničních dodávek.
* Obchodní tonáž je aproximace z měsíčního obratu. Na 10 milionů USD průchodu připadá v modelu 10 tisíc tun kapacity. Poškození a obnova se vedou u terminálu. Simulace neeviduje identitu jednotlivých plavidel. Kapacity přístavů mohou výrazně zkreslit ztráty při odlišném složení nákladu.
* Nepřímá válka zde znamená materiální a personální podporu bojujícího státu. Dobrovolníci jsou dočasnou personální podporou. Nevzniká samostatná soukromá armáda ani nová povstalecká frakce. Omezení použití se týká výstroje, palivo a náhradní díly ve společném skladu se podle dárce dále nerozlišují.
* Vzdušná operace může začít i před vznikem pozemní fronty. Po týdnu příprav může stát při nedostatečném doletu využít dočasné předsunuté lety. Vyžadují souhlas hostitele, platnou dohodu, existující posádku, letiště a kapacitu tankování. Letadla i ztráty se odečítají doma.

## Dlouhé scénáře a historická kontrola

V boji Ruska a Číny proti USA zahrnují součty všechny účastníky. Vstup do války je zadaný.
Délka, cíle, aktivita spojenců i uzavření míru jsou výsledky hry.

| Semeno | Dní do míru | Dní pozemního střetu | Maximum aktivních front | Mil. osobodnů ve střetu | Úmrtí vojáků před úpravou | Úmrtí vojáků po úpravě | Přímá civilní úmrtí |
|---|---:|---:|---:|---:|---:|---:|---:|
| 17 | 602 | 509 | 5 | 41,15 | 75 711 | 82 038 | 10 261 |
| 42 | 574 | 394 | 4 | 17,63 | 104 080 | 36 713 | 11 163 |
| 73 | 602 | 488 | 8 | 61,66 | 56 341 | 113 982 | 13 906 |

U semene 42 klesl proti původnímu běhu rozsah pozemního kontaktu z 52,32 na
17,63 milionu osobodnů. Pozemní úmrtí klesla ze 73 663 na 8 484. Rozsah
nasazení vysvětluje část rozdílu, změnila se i úmrtnost na osoboden. Počet
úmrtí nepoužíváme jako předepsaný cíl. Historická válka této sestavy neexistuje.

Všechna tři semena vedla ke sledovanému příměří. Čína odešla vždy 1. července
2001 při podpoře války mezi 27,05 a 29,90 body a politické zátěži mezi
58,45 a 59,79 body. Datum odchodu v pravidlech není předepsané. Členství
a souhlas vlády se vyhodnocují k prvnímu dni v měsíci. U semen 17 a 73
obě strany schválily podmínky 1. srpna, u 42 už 1. července. Týdenní
kontrola poté uzavřela mír 25. srpna nebo 28. července. Příčinu odchodu
nelze ze samotného konečného skóre podpory války určit. Je odlišné od
podpory vlády, kterou používá proces stažení. Malý rozptyl termínů zůstává
omezením kalibrace.

### Vzdušná válka

[Operace Allied Force](https://www.nato.int/cps/en/natohq/topics_49602.htm)
trvala 78 dní a zahrnovala 10 484 úderných letů celé aliance. Dříve
[kalibrovaný limit](air-campaigns.md) je 135 za den pro tisíc plně nasazených
letadel. S výchozím světem roku 2000 jsme ověřili dvě oddělené války
se Srbskem v délce stejného pozorovacího okna. Před opravou všech šest běhů
vykázalo nulu. Po opravě byly počty pilotovaných úderných letů obou stran
78, 81 a 80 pro USA proti Srbsku a 122, 106 a 97 pro Itálii proti Srbsku.
Žádný z těchto šesti scénářů nevyžadoval pozemní bitvu. Americké bombardéry
využily tankování. V dlouhých koaličních bězích se navíc uskutečnilo 524,
854 a 848 úderných letů z cizího území. Kontrola ověřuje dostupnost a omezení
letů. Rozsah skutečné alianční kampaně tyto dvojice nereprodukují.

### Ponorky

Pro 74 dní [války o Falklandy](https://www.iwm.org.uk/history/a-short-history-of-the-falklands-war)
je referencí vyřazení argentinské ponorky Santa Fe, návrat San Luis a potopení
křižníku General Belgrano britskou ponorkou Conqueror.
Viz [argentinské síly](https://en.wikipedia.org/wiki/Argentine_naval_forces_in_the_Falklands_War)
a [britské síly](https://en.wikipedia.org/wiki/British_naval_forces_in_the_Falklands_War).
Poškození a opuštění Santa Fe nepočítáme jako dva různé případy.

V simulaci Argentina–Británie připadly na tři semena 4, 5 a 6 dnů námořního
kontaktu. Hlášení o protiponorkových hlídkách zaznamenala postupně 0, 0 a 1
ztracenou ponorku. U dlouhého běhu se semenem 17 byl mír po 329 dnech,
pozemní kontakt trval 14 dní. V modelu se mohou přidat další země,
námořnictva mají stav roku 2000 a střet není geograficky vynucený na
Falklandách. Tyto kontroly umožňují odhalit řádově přemrštěné ztráty.
Tři běhy nestačí ke statistickému určení pravděpodobnosti ztráty ponorky.

### Vyčerpání zásob

Po hlavní devítici běhů o nejvýše 120 dnech jsme prodloužili střet Číny s Tchaj-wanem.
Při semenu 17 zůstalo Tchaj-wanu 120. den 2,66 % cílové náplně skladu
dělostřelecké munice. Dosud dokázal pokrýt denní potřebu. Při shodném vývoji
se později projevilo omezení dodávek. Krytí znamená podíl dnešní potřeby,
který bylo možné vydat ze skladu a z dnešní výroby. Při nulovém odběru se
použije ukazatel zbývající rezervy. Hra uplatní omezení při dalším doplnění bojiště.

| Semeno | Dní války ve sledovaném okně | Dní s krytím pod 75 % na Tchaj-wanu | Konečná zásoba granátů vůči cíli | Konečné krytí dělostřelecké munice |
|---|---:|---:|---:|---:|
| 17 | 240 | 117 | 0 % | 38,3 % |
| 42 | 240 | 110 | 0,33 % | 4,9 % |
| 73 | 168 | 79 | 6,00 % | 90,1 % |

Semeno 73 skončilo mírem 17. června 2000, poslední stav je už sedm dní po něm.
V 120denních bězích se žádné zemi nedostalo krytí pod 75 %. Ani v dlouhých
koaličních bězích nebyl tento práh překročen směrem dolů. Vyčerpání skladu
tedy není povinným důsledkem dlouhé války. Tuto část modelu je vhodné dále
ověřovat na válkách s lépe známou spotřebou než u hypotetické koalice.

Sloupec `sea_days` používá denní kontakty na moři, včetně společné přítomnosti
v sektoru. Týdenní hlídky před přístavy a samostatné letecké útoky se evidují
zvlášť. Ztráty lodí proto mohou nastat i při nulové hodnotě tohoto sloupce.

Při opakování 120denního běhu Číny a Tchaj-wanu se semenem 17 v samostatném
procesu byl celý JSON výstup po bajtech shodný. Ověření se vztahuje na stejné
sestavení, vstupní data a nastavení jednoho procesoru pro jeden běh.
