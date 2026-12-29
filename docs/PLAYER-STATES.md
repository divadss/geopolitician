# Vlastní stát ve World 2000

Po přihlášení otevři **Účet → Můj stát**. Začít můžeš také z detailu regionu na mapě. V přehledu můžeš porovnávat i území dražší než tvůj zůstatek. Ve hře během pauzy můžeš volby připravit. Založení potvrdíš v běžícím světě.

## Průvodce založením

1. **Území.** Vyber zemi a region. Náhled přepneš mezi okolím a celou zemí. Připnutý region zůstane pro porovnání při dalším hledání.
2. **Vláda.** Vyber formu vlády. Srovnání ukáže počet dostupných událostí, cenu režimu a pravomoci tvé funkce. Zjistíš, o čem můžeš rozhodnout přímo, kdy potřebuješ souhlas a kde smíš jen předložit návrh nebo vyjednávat.
3. **Událost.** Vyber, jak se vláda dostane k moci. U každé možnosti vidíš příplatek a riziko zásahu. Po výběru se dozvíš podmínky, důsledky a výchozí politický kapitál. V oddílu **Další události a jejich podmínky** najdeš cesty, kterým zatím brání situace v regionu. Změna vlády vyžaduje nový výběr události a obnoví výchozí listinu. Jméno a vlajka zůstanou.
4. **Zakládací listina.** Zadej jméno a vytvoř vlajku. Podrobnější volby upravují fungování parlamentu, nástupnictví, správu, hospodářství, měnu, zahraniční orientaci a pověření vlády.
5. **Potvrzení.** Zkontroluj rozpis ceny včetně volitelných článků, zůstatek po rezervaci, první funkci a podmínky předání. Potvrzením se rezervují kredity i území. V časové ose následují příčina odtržení, jednání o předání moci a výsledek.

Při výběru i těsně před rezervací server kontroluje původní stát, aktuální správu, okupaci, spory a rezervace. Nelze založit stát v regionu, který už ovládá jiný hráč, ani koupit odtržení z hráčského státu. Původní zemi musí zůstat alespoň jeden region. Obě části potřebují nejméně 10 000 obyvatel. V jedné původní zemi může probíhat jen jedno placené odtržení najednou. Po úspěchu následuje roční lhůta.

Nezávislost vzniká druhého dne měsíce po uzávěrce, nejdříve osm dnů od potvrzení. I při nejdelším čekání se vejde do **40 herních dnů**. Datum se řídí herním kalendářem. Odhlášení přípravu nepřerušuje. Pokud například území mezitím převzal jiný hráč nebo už nezůstala životaschopná původní správa, rezervace se zruší. Účet získá zpět disponibilní kredity i možnost založení.

Úspěšným vznikem se platba zaúčtuje právě jednou. Jeden účet může za celou dobu založit **jediný stát**. Změna vlády, smrt postavy, ztráta území ani začátek nové větve nárok neobnoví. Běžné politické, vojenské a hospodářské vztahy pokračují. Založený stát se může rozšířit i přijít o území.

## Jak číst cenu

Server používá výchozí podmínky scénáře. Pozdější inflace, poškození regionu ani přímý zásah za kredity nezlevní nákup. Vývoj světa může změnit přípustnost cesty, režim původní vlády a podmínky předání.

| Složka | Výpočet |
|---|---|
| Region | Výkon, obyvatelstvo a plocha vůči referenčnímu regionu. Další vlivy upravují základ v rozmezí −25 až +45 %. Minimum je 250 kreditů. |
| Cesta | Samostatně zaokrouhlené procento z ceny regionu. Referendum má nulovou přirážku, vojenský převrat 30 %. |
| Forma vlády | Shodné uspořádání je bez příplatku. U změny se porovnává politická soutěž, občanské svobody, kontrola moci, pravomoci hlavy státu a pravidla nástupnictví. |
| Volitelné články | Příplatek se týká jen dodatečné moci hráčovy funkce. Již zahrnuté pravomoci se podruhé neúčtují. |

U volených úřadů se za každý dodatečný rok řádného mandátu přičte 2,5 % ceny regionu. Odstranění výchozího limitu mandátů stojí 5 %. Právo jednou vrátit finanční zákon stojí 2,5 %, veto přehlasovatelné dvěma třetinami 5 %. Odstranění povinného referenda v direktoriu stojí 2,5 %. Když zachováš tutéž funkci a pravomoc už patřila původnímu úřadu, hra účtuje pouze rozdíl. Další komora, kratší limit, soudní kontrola nebo veto svěřené jinému úřadu jsou bez příplatku. U panovníka delší období volené komory neprodlužuje držení koruny.

Každá položka se zaokrouhluje na 25 kreditů. Nejmenší kladný příplatek za článek činí 25 kreditů. Označme poměr k referenční hodnotě jako `x` pro roční výkon, `p` pro populaci a `a` pro rozlohu. Základ před úpravami je `550 × x^0,4 + 350 × p^0,4 + 200 × √a / (1 + √a)`. V Praze mají všechny tři poměry hodnotu jedna. Výsledkem je **1 000 kreditů**. Při převratu stojí cesta dalších 300 kreditů a případná změna ústavy se přičte zvlášť.

Model využívá 45 vstupů. Rozlišuje pobřeží a skutečně dostupný přístav, dopravní spojení, výrobu, služby, zásobování, půdu a správní význam. Náročnost udržení státu se zobrazuje zvlášť. U vnitrozemského města může o zásobování rozhodovat jediný soused.

## Cesty a pravomoci

Dekolonizace je dostupná jen na závislém nebo autonomním území se souhlasem spravujícího státu. Odchod z federace vyžaduje členské území federace a ratifikované hlasování o nezávislosti. Mírová dohoda musí platit pro právě toto území a jeho současný stát. Dokud je hlasování přerušené nebo čeká na provedení schválené připojení k jiné zemi, region nelze rezervovat. U regionů, kterých se tyto možnosti netýkají, se nezobrazují ani mezi podmíněnými událostmi.

Hra rozlišuje 27 událostí. Každá dostupná forma vlády má nejméně dvě místní cesty. Další závisejí na podmínkách v regionu. Nabídka, přepočet ceny i rezervace používají stejná pravidla. Už potvrzené rezervace z dřívější verze dokončí rozdělení podle původních podmínek.

| Zvolená vláda | Příklady vzniku |
|---|---|
| Parlamentní republika | Ústavodárné shromáždění nebo občanská stávka. Referendum navíc vyžaduje nejméně 55 % hlasů při účasti alespoň 50 %. |
| Parlamentní monarchie | Ústavodárné shromáždění nebo ústavní pakt s korunou. |
| Absolutní nebo dynastická monarchie | Založení dynastie nebo přísaha věrnosti. |
| Monarchie s rotací koruny | Dohoda panovnických domů nebo společný zemský sněm po zajištění partnerské monarchie. |
| Vojenská junta | Vzpoura důstojníků nebo předání moci civilním výborem. Vojenský převrat navíc vyžaduje ochotné místní vojáky. |
| Osobní diktatura | Mimořádné pravomoci nebo převzetí moci hnutím. |
| Stát jedné strany | Slučovací sjezd nebo převzetí moci hnutím. |
| Teokracie | Sněm duchovních nebo pakt náboženských obcí. |

Místní iniciativa sama nezajistí souhlas původního státu, uznání hranic ani dodatečné vojáky. Při vojenském převratu se skutečně převedené místní jednotky odečtou původní zemi. Válka závisí také na mandátu k nasazení, silách a přístupu k území. Politický kapitál při převzetí funkce ovlivní ještě reakce místních stran, posádky a obchodních partnerů.

Šestnáct forem vlády zahrnuje šest monarchií. V parlamentní monarchii vedeš vládu jako premiér. V dualistické, absolutní, volební nebo dynastické monarchii rozhoduješ jako panovník v mezích dané listiny. Rotace koruny vyžaduje federaci monarchií. Forma vlády určuje funkci i zákonné pravomoci. Změna ústavy za hry vyžaduje politický proces.

Vliv jazykové politiky na postoj veřejnosti se počítá jen tam, kde místní hnutí nebo výchozí regionální údaje ukazují jazykovou rozmanitost. U vícejazyčné správy se zohledňují skutečně hrazené služby po měsíční uzávěrce. Při jediném úředním jazyku pomáhají pravomoci místních úřadů.

- **K vyřízení** obsahuje žádosti, odpovědné úřady, náklady, lhůty a postup při nečinnosti. Po návratu porovnej stav s posledním přečteným přehledem.
- **Rozhodnutí** ukazují, kdo rozhoduje, kolik hlasů je potřeba, případnou druhou komoru a prodlevu do účinnosti. Návrh posuzují členové, kteří mají mandát při hlasování. Po odvolání nemůžeš dokončit neschválený návrh pod starou pravomocí. Platně přijatý zákon zůstává v účinnosti podle svého harmonogramu.
- **Politická situace** ukazuje mandát, zdravotní stav, popularitu, stranické rozložení, ministry, zájmové skupiny a u monarchií i nástupnictví.
- **Program** sleduje skutečné dodávky, výdaje, výpadky, dostupné trasy a podporu vlády. První hodnocení přichází po 90 dnech. Nástupce může závazek převzít, upravit nebo stáhnout. Historie uchovává i původní cíl.
- **Diplomacie** rozlišuje uznání, tranzit, bankovní spojení a formální smlouvy. Zahrnuje mapu uznání, ústavu a protokol o předání. Přijetí do OSN vyžaduje nejméně devět hlasů Rady bezpečnosti bez veta stálého člena a dvě třetiny hlasujících ve Valném shromáždění.
- **Zpravodajství** závisí na schválených a financovaných místech, přístupu úřadu a stáří zprávy. Soukromé údaje nejsou součástí veřejného profilu státu.
- **Záznamy** oddělují rozhodnutí, zamítnutí, provedení, předání pravomocí a jednotlivá funkční období. U nových finančních zákonů uvidíš i po skončení hlasování konkrétní sazbu daně, směr a velikost rozpočtového přesunu nebo cílovou hodnotu programu se zdrojem financování. Pro každou komoru se zvlášť uvádí počet hlasů pro a potřebná většina.

Při nepřítomnosti platí nastavené meze rezervy, úvěrů a delegace. Starší žádost o pomoc nemůže po vypršení lhůty automaticky přepsat pozdější přímý pokyn k rozpočtové prioritě. Útočná válka a změna ústavy vyžadují výslovné rozhodnutí. Zákonná obrana může pokračovat.

## Jak se rozhoduje

**Vznik státu.** Během přípravy uvidíš dosavadní reakce v přehledu rezervace. Po vyhlášení zůstanou v části **Diplomacie → Ústava**. Stanovisko místní organizace závisí na složení rady, místní podpoře stran, jejich programech a navržené listině. Před prvním průzkumem hra využije místní volební výsledky, případně odhad podle zastoupení v parlamentu a dostupných regionálních údajů. Při jednání rozhodují přítomné jednotky, loajalita a stav plateb. Obchodní firmy vycházejí z dodávek dosavadní země, měny a průjezdnosti. Každá reakce může jednorázově změnit výchozí politický kapitál o několik bodů. Zástupci firem nemohou za vládu podepsat smlouvu.

**Podpis zákona.** Jestliže tvoje funkce disponuje vetem, po schválení zákona o dani, rozpočtovém přesunu nebo programu máš sedm dnů na podpis či vrácení. Podpis umožní účinnost následující den. Bez odpovědi zákon nabude účinnosti ve vyznačeném termínu. Po vrácení proběhne za sedm dnů nové hlasování. U běžného veta musí souhlasit většina všech členů každé komory, u silnějšího dvě třetiny. Tentýž návrh lze vrátit jen jednou. Před podpisem vidíš zaznamenané hlasy pro, původní hranici schválení a počet hlasů nutný k přehlasování v každé komoře. Při změně složení parlamentu platí pravidla v okamžiku hlasování.

**První volby.** Pokud v odcházejícím území působí alespoň dvě povolené strany s doloženou podporou, jejich místní organizace mohou podle nové ústavy soutěžit ve volbách. Víc regionů se váží podle počtu oprávněných voličů a účasti. Programy a místní podpora se zachovají, vedení a členská základna vzniknou v novém státě. Původní parlamentní mandáty se na novou sněmovnu nepřenášejí. Ve dvoukomorovém parlamentu bez samostatného volebního kalendáře se obě komory obsadí současně podle potvrzených hlasů. Horní komora se rozdělí samostatně podle hlasů pro kandidátní listiny bez dodatečné volební hranice. Předběžný výsledek nedává právo schvalovat zákony. Chybí-li stranická soutěž, hra vychází z místního postoje k vládě a opozici.

**Koalice.** Vyber více klubů, dohodni resorty a závazky. Každý partner ve vládě musí dostat alespoň jeden resort. U ostatních členů kabinetu se při rozdělování zohlední počet mandátů. Po podpisu najdeš v politickém přehledu i poměr sil a konkrétní hodnotu slíbeného cíle. Klub mimo kabinet může slíbit podporu při hlasování o důvěře a rozpočtu. Jeho mandáty se tím automaticky nepřičítají při hlasování o ostatních zákonech. Ujednání se vyhodnocují podle skutečných mandátů, obsazení ministerstev a plnění programu. Ztratí-li vláda potřebnou většinu, má čtrnáct dnů na obnovení podpory. Následek závisí na ústavě a vztahu vlády ke sněmovně.

**Vlastní program.** Závazek může sledovat podíl veřejného dluhu na HDP, zaměstnanost nebo stav železnice v konkrétním regionu. Vyber dosažitelný směr změny, termín a 1 až 20 % kapitoly, ze které se uvolní prostředky. Snížení výdajů samo neumoří jistinu dluhu. Na železnici je potřeba alespoň 36 měsíců. Přednost v plánování nezaručuje dostupnost staveniště ani peníze na dokončení. Skutečné čerpání a výsledek najdeš v programu.

## Jednání mezi státy

Po domácím schválení najdeš nabídku u obou vlád v části **K vyřízení**. U dvoukomorového parlamentu uvidíš pro každou komoru vlastní počet potřebných hlasů. Volba **Přijmout podmínky** otevře kontrolu před předložením návrhu ke schválení. Druhá strana může návrh přijmout, odmítnout nebo upravit. Změna vyžaduje nové souhlasy a nahrazuje starou verzi. Jedna verze platí 30 dnů a celé jednání má nejvýše šest kol. Hlasování musí skončit před vypršením. Výměna odpovědné vlády zneplatní rozjednaný text. Podepsaná smlouva zůstává mezi státy. Jednání nespotřebovává kredity a nelze je zaplatit za protistranu.

- **Mapa uznání** ukazuje počet vlád, které stát uznávají, a počet těch, které ho neuznávají. Datum v legendě odpovídá poslednímu vyhodnocení. V živé hře se mapa po novém posouzení obnoví sama. Po změně postoje otevři nad legendou **Změny od**. Přehled porovnává postoje vlád přítomných při otevření mapy i při aktuálním hodnocení. Výběrem vlády přiblížíš její území. Při výpadku zůstane poslední potvrzená mapa s původním datem. Pomocí **Zkusit znovu** můžeš načíst aktuální stav. V archivu zůstane mapa k vybranému dni.
- Tlačítkem s názvem státu se z mapy uznání vrátíš k vlastní vlajce. Pokud stát přijde o zakládající region při změně hranic, vlajka se přesune na zbývající území. Po zániku státu vlajka zmizí. Na politické mapě se název nové země zobrazí při takovém přiblížení, kdy se vejde mezi její hranice.
- **Diplomacie → Území** ukazuje právního vlastníka, civilního správce, příjemce daní, okupaci a dostupnost přechodů. Na mapce vyber svůj region a pak sousední oblast. Nad seznamem spojení je počet průjezdných přechodů z vybraného regionu. Kliknutím na souseda se seznam posune na odpovídající řádek. Směr šrafování s legendou odlišuje obsazení vlastními a cizími vojsky. Souhrn u země uvádí průjezdnost, pokud funguje aspoň jedno spojení. Okupace sama nevytvoří novou právní hranici. Válka uzavře přechody mezi protivníky i bez okupace. Po míru se znovu posuzuje skutečná kontrola přechodu a možnost dojednat tranzit.
- Dohodu o tranzitu, velvyslanectví nebo bankovním spojení lze sjednat na jeden, tři či pět let nebo bez časového omezení. U půjček se při podpisu kontrolují finance obou stran a zachovává se směr úvěru i při protinávrhu věřitele.
- Po právním převodu otevírá **Profil státu** zemi, které region nově patří, pokud ji založil hráč. Tlačítko **Původní stát** vede k dřívějšímu hráčskému státu. Historie kreditních zásahů se řídí příjemcem daní. Dokud má v regionu hráčská země svrchovanost, správu, daňová práva, okupující vojsko nebo podíl na sporné kontrole, přímé zásahy za kredity zůstávají zablokované.
- Záruka pokrývá konkrétní region. Nově získané území vyžaduje další souhlas garanta. Omezení platí i při výběru území na mapě.
- Při vstupu do války stanovíš politický cíl. Velení řeší operace. Obrana vlastního území, společná obrana a držení domácích pozic se liší v rozsahu automaticky povoleného nasazení.
- Při mírovém jednání lze nabídnout příměří na 7, 14 či 30 dnů, navrhnout konferenci nebo vybrat obsazený region. Rozlišuj návrat pod původní správu, předání civilní správy a převod svrchovanosti. Schválená územní podmínka se provede až při uzavření míru. U dohod lze dohledat, kdy se rozhodnutí skutečně projevilo.
- Změna kontroly během vyjednávání může zneplatnit návrh i probíhající hlasování. Při narušené okupaci lze stále dojednat stažení vojsk, pokud o kontrolu nad regionem nesoupeří další strany. Překrývající se návrhy příměří nelze schválit současně.

## Co přechází na nový stát

Obyvatelstvo a zařízení se vztahují k území. Dluh, peníze, nedoplatky, bankovní vklady a úvěry se dělí podle podílu obyvatel. Odděleně se vypořádávají vázané fondy, práva ke zdrojům a případné splátky původní vládě. Závěrky za již skončená období zůstávají původní vládě. Přehled čísel je v části **Diplomacie → Protokol o předání**.

**Dluh.** Zděděná jistina je už součástí státního dluhu. Přehled ji rozepisuje podle evidovaných věřitelů a skupin držitelů dluhopisů. Do souhlasu věřitele zůstává původní vláda právním dlužníkem. Obě pokladny vedou vyrovnání uhrazených částek, záloh a nedoplatků. Nesouhlas věřitele neruší dluh. Nové posouzení zohledňuje uznání, průchodnost plateb, dluhovou zátěž a dosavadní splácení.

**Důchody.** Příjemce určuje bydliště, výši nároku ovlivňuje věk a doba pojištění. Hra rozlišuje tři věkové skupiny a tři délky pojištění. Tam, kde chybí úplná regionální data, použije odhad z věkové skladby země, zaměstnanosti, neformální práce a dostupných místních údajů. Nároky za práci na druhé straně hranice vyrovnávají pokladny v původní měně. Válka nebo nedostatek peněz mohou zpozdit vyrovnání. Při exilu vlády se nároky dál evidují, platby se pozastaví. Pokud některý stát zanikne, poslední saldo zůstává v evidenci pro případ obnovení. Další mezistátní nároky za období zániku nepřibývají. Důvod odkladu je vidět u poslední uzávěrky. Už vyplacený měsíc se neplatí podruhé.

O možnosti ponechat si dřívější občanství a vzájemném právu pobytu a práce rozhodují obě vlády při dohodnutém rozdělení nebo pozdější smlouvou. Válka může pozastavit přeshraniční práci. Samotné uzavření hranice neruší občanství. Ozbrojené síly cizích států si zachovávají velení.

**Jaderné zbraně.** Pokud jsou v regionu hlavice původního státu nebo do něj míří zásilka, uvidíš upozornění při výběru události i před potvrzením. Prohlížení nabídek nic nepřesouvá. První herní den po potvrzení rezervace původní stát stáhne dostupné i zapečetěné hlavice ze skladů pod svou kontrolou a přesměruje příchozí zásilky. Kontrolu opakuje až do předání území. Stejné pravidlo platí i při odtržení bez účasti hráče.

Přesun je součástí herní logistiky. Pokud země ztrácí svůj jediný sklad, zřídí náhradní na zbývajícím území. Při uzavření všech cílů zůstane zásilka na cestě. Během převozu a po dobu kontroly po příjmu jsou hlavice nepoužitelné. Již obsazený sklad dál podléhá pravidlům ochrany zásob při okupaci. Nový stát žádné hlavice nezíská ani v případě vojenského převratu. Počty odeslaných a přesměrovaných hlavic najdeš v historii založení a v protokolu o předání.

Stát nejprve užívá dosavadní měnu. Vstup do měnové unie podléhá souhlasu členů. Vydání vlastní měny vyžaduje fungující správu a dostatek likvidních rezerv. Tuzemské účty se převádějí v poměru jedna ku jedné. Zahraniční závazky si ponechávají sjednanou měnu.

## Odchod z funkce a veřejná hra

Po ztrátě většiny lze podle ústavy vyjednat koalici nebo se vrátit do voleb z opozice. Při okupaci či převratu může následovat exil. Návrat závisí na stavu území a platnosti předchozího mandátu. Po smrti postavy se posuzuje oprávnění dědice, regentství nebo možnost nové kariéry ve stejném státě. V parlamentní monarchii změna panovníka sama o sobě neodvolává premiéra.

**Jednání z exilu.** Pokud ti dál právně patří některý z okupovaných regionů, po ukončení války můžeš požádat o stažení vojsk. V části **Rozhodnutí → Usilovat o obnovu státu** vyber region na mapě nebo v seznamu. Nabídka vynechává oblasti se spornou kontrolou, sjednaným stažením nebo převodem. Při projednání se znovu ověří svrchovanost, okupující stát a průběh okupace. Změna podmínek žádost zruší. Novou můžeš podat hned, jakmile se podmínky splní.

K úspěchu pomáhá podpora hostitelské vlády, mezinárodní uznání, místní odpor i vztahy s okupující zemí. Dohodnuté stažení trvá 14 dní. Po vyřízené žádosti se dalších 90 dní čeká na možnost nového podání. Běžné žádosti kabinetu mají vlastní lhůtu. O návratu do funkce rozhoduje mandát a aktuální ústava. Návrat do země může znamenat také působení v opozici.

**Po zániku státu** najdeš datum zániku, záznamy o výkonu funkce a poslední diplomatické hodnocení v dokumentech státu. Kliknutím na zakládající region otevřeš jeho současnou správu. Předávací protokol zůstává dostupný. Dokud země znovu nezíská svrchovanost nad územím, nemůžeš z exilu žádat o stažení vojsk.

Kancelář zemřelé postavy uvádí datum a věk při úmrtí. Novou kariéru začínáš v opozici. Původní stát zůstává spojený s účtem a zachová si závazky i historii. Pokud chceš kandidovat, musíš splnit podmínky ústavy a získat stranickou nominaci. Na kartě **K vyřízení** uvidíš, který krok případně chybí.

Jméno má 3 až 32 viditelných znaků. Server porovnává normalizované názvy, kontroluje nepovolená slova a záměny některých podobných písmen. Editor používá šest rozvržení a tři rozlišitelné barvy. Hráči mohou jméno nebo vlajku nahlásit. Správce může schválit neutrální náhradu a zakladatel může požádat o přezkum. Původní identita zůstává rezervovaná.

## Provoz a ověření

Veřejný profil je dostupný pod `/api/v1/worlds/world-2000/states/public/{polity}`, také s parametrem `date` pro stav k vybranému dni. Soukromé operace vyžadují přihlášení. Zápisy používají ochranu proti podvržení požadavku. Rezervace ověřuje aktuální větev, zůstatek a shodu nabídky. Příkaz kanceláře navíc kontroluje stát, účet a aktuální mandát. Při opakování stejného požadavku se vrací uložená účtenka. Změněný obsah pod stejným identifikátorem je zamítnut.

Pokud ve stejný den vzniká více států, každé vyhlášení vychází z hranic a správy po předchozím rozhodnutí. Zrušená žádost mapu nezmění. Stejné pořadí platí při vydávání měn. Správu posádek a otevření nových sporů lze vyhodnotit hned. Výpočetní modely dopravy, obchodu, energetiky, institucí a válečných operací se sestavují až při prvním použití na dané mapě.

Vazba účtu a státu je v platební databázi. Simulační snímky uchovávají samostatný volitelný oddíl `PlayerStates`. Výsledek předání a vypořádání rezervace se zapisují společně. Při zálohování uchovej databázi včetně plateb a aktivních rezervací.

Po sestavení projektu v režimu Release lze cílené kontroly zopakovat z kořene repozitáře.

```sh
dotnet tests/WorldSim.Tests/bin/Release/net11.0/WorldSim.Tests.dll -class WorldSim.Tests.FoundingTests -class WorldSim.Tests.InterventionTests
npm --prefix web run test:ci -- states.spec.mjs
```
