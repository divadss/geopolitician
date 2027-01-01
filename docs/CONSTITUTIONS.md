# Ústavní pravidla ve World 2000

## Výchozí stav a srovnání

Soubor [constitutions-2000.json](../data/catalogs/constitutions-2000.json) popisuje rozdělení funkcí k 1. lednu 2000. Úvodní scénář obsahuje 200 záznamů, z toho dvě území začínají uvnitř předchůdců. Aktivních je 198 správ. Z původních volebních zákonů dál vycházejí volební termíny a procedury. Zvlášť se ukládá způsob obsazení hlavy státu, vztah vlády k parlamentu, územní uspořádání a pravidla koruny. Hodnocení politických práv se může vyvíjet při stejné ústavě.

Národní parlament může sestavovat vládu i ve státě s přímo voleným prezidentem. Například v Rakousku je kabinet závislý na parlamentní důvěře, ve Francii vykonává část moci i prezident. V JAR hlavu výkonné moci volí Národní shromáždění. Švýcarská exekutiva je kolektivní. Z prvního hlasování po úplné náhradě ústavy vzniká sněmovna i tam, kde předchozí stát parlament neměl.

Srovnání zahrnuje 45 samostatných monarchií roku 2000 včetně Nepálu, Barbadosu, Andorry a Vatikánu. Cookovy ostrovy a Niue počítáme zvlášť jako samosprávy v rámci Novozélandského království. Dynastická kontrola republiky sama o sobě monarchii nezakládá. Vstupy pro Monako a Tongu zachovávají počáteční dílčí osy. Kategorie politických práv u těchto dvou zemí je modelová. Rozpad centrální správy v Somálsku se projevuje od první uzávěrky. Pro obnovu se používají stejné podmínky klidu a správní kapacity jako po budoucích rozpadech.

### Totožnost ve funkci

Hra při sestavení výchozího světa odloží staré zásobníky fiktivních jmen. Pro obsazení funkce nebo novou kandidaturu používá interní identifikátor v rámci státu. Při obhájení úřadu se identita zachová. Záznamy o úmrtí a vyčerpaných mandátech tak nezablokují další generace po vyčerpání krátkého seznamu. Staré uložené hry zachovávají existující identity. V hráčském rozhraní i API se ukazuje pouze politická příslušnost nebo nezávislé postavení.

O předání vedení v rodině rozhodují pravidla vládnoucího výboru, síla rodiny a výsledek hlasování. U osobní dynastické vlády bez výboru se při vnitřním nástupnictví používá místo síly rodiny průměr loajality vládnoucí skupiny a patronáže. Pro hladší předání je v obou případech třeba alespoň 43 bodů podpory. Jde o modelovou hranici. Příjmení ani dostupnost dalších jmen nemají na výsledek vliv.

### Podklady a hranice přesnosti

- Kalendáře, složení sněmoven, politické osy a profily úřadů jsou vedeny v [politických katalozích](../data/catalogs/competitive-calendars.json). Institucionální profily vycházejí z těchto záznamů a typů ústav. Hodnota HeadPower od 0 do 100 je relativní rozsah pravomocí hlavy státu v exekutivě. Jde o modelový parametr, stejně jako zařazení sporných hybridních ústav, část věkových údajů a výchozí postavení neformálních institucí. Profily nejsou souborem právních posudků ke každé zemi.
- [Francie](https://www.elysee.fr/en/french-presidency/the-institutions) a [složení koalice 1997](https://www.assemblee-nationale.fr/dyn/16/comptes-rendus/ceindener/l16ceindener2223033_compte-rendu.pdf). Koaliční složky se promítají do skupin již zastoupených v katalogu dolní komory. Kategorie Other Left slučuje několik menších uskupení.
- [JAR, článek 86](https://www.gov.za/documents/constitution/constitution-republic-south-africa-1996-chapter-5-president-and-national), [Švýcarsko](https://www.admin.ch/en/the-federal-council), [Bosna a Hercegovina, příloha 4](https://www.ohr.int/dayton-peace-agreement/annex-4/), [Somálsko, OSN](https://digitallibrary.un.org/record/436683/files/som01ap.pdf).
- [Postavení koruny v Commonwealthu](https://commonslibrary.parliament.uk/research-briefings/cbp-11058/), [Nový Zéland](https://gg.govt.nz/office-governor-general/roles-and-functions-governor-general/constitutional-role/constitution/constitution), [Tonga před reformou](https://www.parliament.gov.to/images/parliament_handbook/TonganParliamentaryHandbookEnglish.pdf), [Malajsie](https://www.parlimen.gov.my/yda-senarai-yang-di-pertuan-agong.html?lang=en&uweb=yg), [Kambodža](https://www.constituteproject.org/constitution/Cambodia_2008.pdf). Pozdější zprávy slouží k rekonstrukci výchozího stavu. Budoucí změny zřízení se z nich nespouštějí.

## Obnova státu a volební období

Po odluce zahájí nástupnický stát vlastní prozatímní správu. Přebírá správní kapacitu a použitelné zákony. Volební období, vládní strany, obsazení úřadů ani rozjednané návrhy původního státu nepřebírá. Při úplné změně ústavy se vyjednává rozložení moci podle velikosti stran, síly kontrol, regionů a podpory různých variant. Při zachování koruny se zachová i její nástupnické právo. Při zamítnutí návrhu je třeba znovu získat podporu.

Správa s mandátem k předání pravomocí může připravit místní samosprávu. V roce 2000 tuto povinnost mají správy Kosova a Východního Timoru. Chybí-li řádný volební kalendář, mohou začít jednání po šesti klidných měsících. Překážkou je pokračující boj, kontrola alespoň desetiny území okupantem, silný konkurent, protesty, nedostatek správní kapacity nebo chybějící voličstvo. Měsíční pravděpodobnost dohody při splnění podmínek roste od 10 % o 0,1 procentního bodu za bod správní kapacity a legitimity. Jde o předpoklad modelu. Po dohodě se mandát vyčerpá a prozatímní vláda musí vyjednat ustavení shromáždění. Poradní rada se na něj sama nepřemění. Uznání státu, suverenitu, hranice a členství v OSN dál řeší samostatné postupy.

Při obnově státu bez parlamentu se po nejméně šesti měsících prozatímní správy a čtyřech klidných měsících mohou místní zástupci dohodnout na ustavení ústavodárného shromáždění. Překážkou je slabá správa, převaha soupeřící moci nebo pokračující konflikt. Velikost shromáždění vychází z počtu oprávněných voličů. Delegáti nemají vládní mandát. Příprava prvního návrhu trvá nejméně tři měsíce, při obnovení bojů se hlasování odkládá. Po zamítnutí návrhu se znovu jedná. Při přijetí ústavy mandát delegátů končí. První běžný parlament vyžaduje samostatné volby.

Po přijetí demokratické ústavy v dříve nedemokratické zemi jsou nové záruky ihned součástí práva. Jejich praktické uplatnění závisí na výkonu úřadů, přístupu k území, odolnosti institucí a svobodě médií. [Hodnocení prvního mandátu](calibration/world-regimes.md#první-mandát-po-změně-ústavy) vyžaduje skutečnou volební soutěž, potvrzené výsledky a ustavení vlády.

Odtržením regionu nezaniká jeho fyzické připojení. Dohoda zachycuje měsíční kapacitu společné hranice podle rozvoden na obou stranách. Izolovaným ostrovům takové vedení nevznikne. Přeshraniční vedení a potrubí přecházejí na stranu, která sousedí s odběratelem či dodavatelem. Pokud sousedí obě, používá se při chybějící přesné poloze přípojky podíl výchozího obyvatelstva. Stejnou měrou se rozdělí i rozestavěná kapacita a související smlouvy. Kapacita terminálů na zkapalněný plyn se dělí podle přístavů. Při obnovení hry se mapa regeneruje z historie hranic. Skutečné dodávky dál vyžadují nabídku, poptávku a přístup na trh.

Zastupitelské období trvá v nově vyjednaných systémech tři až pět let. Velikost první volené komory po jmenované radě vychází z třetí odmocniny počtu oprávněných voličů. Varianta zákona zahrnuje volební metodu, uzavírací klauzuli a případné zastoupení regionů v horní komoře. Prezident může mít odlišnou délku mandátu a omezení počtu po sobě jdoucích období pro jednoho držitele. Strana může zůstat u moci s jiným držitelem. Hlasování do sněmovny a volba hlavy státu mají oddělené kalendáře. Mimořádná volba sněmovny nezkracuje prezidentské období.

Výsledek hlasování se odvozuje z účasti a podpory v regionech. Po prvním ustavení parlamentu je pro nový kabinet potřeba dokončit koaliční jednání. Do té doby vláda vykonává pouze prozatímní správu. Zákazy kandidatur a změny volebního práva se ověřují k termínu hlasování.

### Sestavení vlády

Každá zastoupená připuštěná strana může zkusit sestavit kabinet. Mezi možnými partnery rozhoduje programová vzdálenost, důvěra, rivalita, společná kandidatura a spory minulé koalice. Před hlasováním se zkontroluje i vzájemná slučitelnost partnerů. Systém vybírá z návrhů s jedním nebo více členy. Pro každého pověřeného předsedu zkouší různé první partnery a další přibírá v pořadí podle blízkosti. Pro velké sněmovny tak nemusí procházet všechny podmnožiny stran.

Hlasy nezávislých při jmenování nezaručují pozdější podporu rozpočtu. U dohody o vnější podpoře zůstává klub mimo vládu. Při negativním parlamentarismu se zvlášť posuzuje, jestli by se našla nadpoloviční většina **proti** návrhu. Zdržení hlasování nepřidává vládě mandáty. Na konstruktivní vyslovení nedůvěry je vždy třeba většina pro nástupce. Při neúspěšném jednání trvá prozatímní správa. Další pokus může uspět při změně důvěry nebo složení klubů. Předčasné volby vyžadují splnění ústavních podmínek.

Při ohrožení státu může kabinet přizvat další klub. Při výběru se zohlední dostupné mandáty, důvěra, ochota spolupracovat a rozchod v posledních šesti měsících. U každého partnera se počítá délka jeho vlastní nepřetržité účasti v kabinetu. Změny jiné strany mu ji nevynulují.

Srovnání délky jednání, obsazení vlád a délky mandátů popisuje [kontrola vlád](calibration/world-cabinets.md). Časové prodlevy a ochota podpořit další kabinet jsou modelové.

U vlády jedné strany je pro první rozdělení resortů podstatná právní forma a to, zda ve sněmovně působí jediná oprávněná organizace. Názorový proud může mít i větší podporu než ona, sám průzkum ho však neopravňuje k převzetí moci. Úřednická vláda bez stranického mandátu nepřebírá politický program ani pravomoci vedoucí strany v průzkumu.

### Kabinet jmenovaný prezidentem

Jestliže příslušný článek ústavy dává prezidentovi právo navrhovat vládu, určí se její politická příslušnost podle rozložení sil v obsazené komoře, přístupu prezidenta ke klubům a předchozích odmítnutí. Výslovný nárok parlamentní většiny má přednost. Po neúspěchu se hledá i alternativa schopná získat důvěru. Strana, která mezitím ztratila způsobilost, se nemůže ujmout funkce.

Jmenování, vyslovení důvěry, právo odvolat vládu a možnost rozpustit parlament mají samostatná pravidla. Kde se hlasuje v obou komorách, každá většina se počítá zvlášť. Neobsazená křesla nepřidávají hlasy ani nevytvářejí většinu. Odložené hlasování se nepočítá jako odmítnutí. Počty neúspěšných pokusů, termín dalšího projednání a poslední výsledek se ukládají do stavu sněmovny.

Nedůvěra může vést k výměně jednoho ministra, k odchodu celého kabinetu, k výběru nástupce nebo k opakovanému hlasování. Za podmínek stanovených ústavou může následovat referendum či rozpuštění sněmovny. Změna kabinetu sama neukončuje mandát prezidenta. Při změně ústavy se posoudí slučitelnost těchto pravomocí s novým uspořádáním. Přijatou změnu počtu křesel může provést až první skutečná obnova komor.

[Podklady pro výchozí stav a omezení modelu](calibration/world-cabinets.md#kabinety-jmenované-prezidentem) zahrnují i období bez obsazené sněmovny. Veřejný přehled uvádí u rozjednané nominace pouze stranu a procesní údaje.

Prezidentská strana může být ve sněmovně zastoupena společnou kandidátkou. Úvodní vazba platí pro doložený mandát a sněmovnu. Při posuzování většiny se každé křeslo počítá jednou. Menšinová koalice může pokračovat bez rozšíření o nejsilnější opoziční stranu. Podnětem k novým jednáním jsou například volby, rozpad koalice, delší krize, nepřípustnost nebo ztráta posledního mandátu partnera. Dočasné zastupování prezidenta nedává jeho straně automaticky přístup do vlády.

### Přímo volený předseda vlády

Pravomoc je součástí volebního práva dané ústavy. V roce 2000 ji má Izrael podle [základního zákona o vládě z roku 1992](https://www.refworld.org/legal/legislation/natlegbod/1992/93849), zejména článků 3 až 15 a 19 až 24. [Dobový přehled voleb](https://www.gov.il/en/pages/elections-in-israel-1996-background) vysvětluje oba hlasovací lístky. První nabízí strany do parlamentu, druhý přímo vybírá premiéra. Změna podpory tak může v jedněch volbách přinést dvě různá vítězství.

Po rezignaci nebo uvolnění úřadu se při tehdejší úpravě koná hlasování poslední úterý před uplynutím 60 dnů. Pokud by do běžných voleb zbýval rok nebo méně, obě hlasování se spojí. Po vyslovení nedůvěry nebo marném uplynutí rozpočtové lhůty jdou k volbám oba mandáty. Hra nezadává budoucí rezignaci, volební výsledek ani pozdější změnu zákona.

Uchazeč potřebuje nominaci a místo ve sněmovně. Při prvním hlasování potřebuje více než polovinu platných hlasů. Jinak následuje další hlasování o dvou nejúspěšnějších. Jediného kandidáta mohou voliči odmítnout. Zvolený musí nejpozději do 45 dnů představit vládu. Při neúspěchu následuje další hlasování. Dvakrát neúspěšného kandidáta lze nahradit uvnitř stejné strany. Po opakovaném selhání může většina parlamentu přímou volbu zrušit. Tento poslední mechanismus je modelové rozhodnutí parlamentu.

Hra pracuje s podporou stran a odhaduje podpisy z deklarované podpory. Jako den zveřejnění výsledků používá den voleb, neupravuje termíny podle státních svátků a nezpracovává jednotlivé petice. V rozhraní i přehledech se zveřejňuje stranická příslušnost.

## Skutečné rozdělení vlivu

Při měsíční uzávěrce vlády vzniknou dva rozklady po 100 bodech. První popisuje ústavní rozdělení kompetencí, druhý zahrnuje i reálnou možnost rozhodnutí prosadit. Politické strany, armáda, duchovenstvo, podnikatelé a obce mají vedle ústavních orgánů vlastní podíl. Vliv podnikatelů závisí na skutečné koncentraci odvětví, soukromém vlastnictví, korupci a kontrolách. Když není žádná armáda, její faktický podíl je nulový. Při vojenském převratu parlament přestává rozhodovat. U každé instituce se odděleně sleduje důvěra na škále 0 až 100. Tyto hodnoty se nesčítají.

Při soužití prezidenta a vlády různých stran má kabinet vlastní domácí program. Podoba zahraniční a bezpečnostní politiky závisí na pravomocích a legitimitě obou částí exekutivy. Při účasti prezidentské strany v koalici nejde o kohabitaci. V prezidentském systému je menšinová podpora prezidenta v parlamentu samostatnou situací. Vícestranické legislativy mohou místo trvalé menšiny vyjednat prezidentskou koalici podle skutečných mandátů, programové slučitelnosti a vzájemné důvěry. Délka vztahu se přepočítá pouze při změně obsazení či uspořádání. U ceremoniálního prezidenta neovlivní změna jeho strany obrannou doktrínu.

## Rozhodování a odpovědnost

- Zákon potřebuje většinu v příslušných komorách. Podle ústavy lze návrh vrátit, vyžádat ústavní kontrolu či uplatnit konečné veto. Při novém projednání se počítá nová podpora. Požadavek prosté, třípětinové či dvoutřetinové většiny se ověřuje v každé oprávněné komoře zvlášť. Samostatný federální model hodnotí obě komory jednou. Náboženská rada zasahuje jen při platné pravomoci.
- Pevné volební období chrání parlament před rozpuštěním. Jinde může být podmínkou ztráta důvěry, návrh vlády nebo rozhodnutí hlavy státu po uplynutí ochranné lhůty. Sněmovna může dostat samostatné právo zkrátit vlastní mandát. Hra rozlišuje většinu odevzdaných hlasů, přítomných a všech mandátů včetně neobsazených míst a kontroluje také usnášeníschopnost. Konstruktivní nedůvěra vyžaduje současnou volbu nástupce většinou hlasů. Vážná fiskální krize může umožnit dočasné pověření vlády odborníků. Po 180 dnech její reformní pověření vyprší.
- Neúspěšný rozpočet omezuje disponibilní výdaje a veřejné investice. Má-li provizorium časový limit, po jeho vypršení se část služeb pozastaví. Schválení financování tyto překážky odstraňuje. Rozpočtová omezení specializovaného federálního kalendáře se nepřičítají podruhé.
- Při ústavních deliktech lze nejdřív podat návrh, následně hlasovat o obžalobě a poté rozhodnout o odvolání. Rozhoduje skutečná většina, závažnost případu i nezávislost soudů. Změna držitele úřadu během řízení je důvodem k jeho zastavení. Odvolání zachovává parlament i politickou stranu, předání pravomocí je dočasné.
- U nepřímé volby rozhoduje hlasování parlamentních klubů. Pozice v kabinetu, programy a důvěra ovlivňují podporu kandidujících stran. Při chybějící většině se konají další kola. Nestranický parlament může zvolit nestraníka.

Základní postupy jsou modelová zjednodušení typu ústavy. Zvláštní články ve vstupních datech se ukládají jen pro odlišné pravomoci. Příklady zahrnují [články 67 a 68 v Německu](https://www.bundestag.de/parlament/aufgaben/rechtsgrundlagen/go_btg/go_btg-197104), [článek 12 ve Francii](https://www.legifrance.gouv.fr/codes/article_lc/LEGIARTI000006527473), [prezidentské veto v USA](https://history.house.gov/Institution/Presidential-Vetoes/Presidential-Vetoes/) a [srovnání pravidel konstruktivní nedůvěry](https://nujslawreview.org/wp-content/uploads/2018/05/NUJS-Law-Review-Working-Paper_Response-Paper-to-Law-Commission-Draft-Recommendations-on-Simultaneous-Elections.pdf). Jednotlivé lhůty, riziko žaloby, chování klubů a velikost dopadu na výdaje jsou modelové. Hra vede měsíční kroky a souhrnné počty hlasů.

## Koruna

V každém měsíci se posoudí věk, zdraví, právní pořadí a případný odchod panovníka. Nástupnická řada sleduje nejbližší způsobilý nárok, případně konkurenční nárok. Model rozlišuje přednost staršího potomka, přednost mužů, výhradně mužskou linii, dohodu vládnoucího rodu a volbu na dobu určitou či doživotně. Při nezletilosti, nezpůsobilosti a během sporu převezme část skutečné moci rada nebo kabinet. Návrat k výkonu úřadu nevyžaduje změnu ústavy. Volitelé mohou potřebovat několik hlasování. Malajsie střídá vládce, jiné volitelné úřady mohou mandát obnovit.

Společná koruna má jeden nástupnický kalendář pro všechny její státy. Vyhodnocuje se nad posledním uzavřeným stavem a její změna sama o sobě nevyvolá volby ani nesesadí premiéra. Výměna z titulu jiné funkce sleduje počátek mandátu příslušného zahraničního úřadu. Z dvojice andorrských spoluknížat je takto navázán francouzský prezidentský úřad. Samostatnou personální evidenci biskupství hra nevede. Postavení koruny se může postupně posilovat nebo oslabovat. Převzetí odpovědnosti parlamentem vyžaduje použitelnou sněmovnu a politickou soutěž.

Postupné změny pravomocí koruny vycházejí z podpory dvora, loajality bezpečnostních složek, politické soutěže a kontroly výkonné moci. Zasedající zákonodárný sbor může reagovat na protesty i koncentraci pravomocí. Předání části moci vyžaduje obsazenou řádnou sněmovnu. U ceremoniální koruny s formálním souhlasem a vládou odpovědnou sněmovně vyžaduje přechod k výkonné roli novou ústavu. Běžná změna přesouvá nejvýše čtyři body, na okrajích škály pravděpodobnost klesá s rozsahem dostupných pravomocí. Dosažená horní hranice nikdy nezpůsobí pokles při posilování koruny.

Zrušená monarchie může být předmětem nové ústavní volby nejdříve po pěti letech, opakovaný návrh nejdříve osm let od posledního hlasování. Předchozí účast v personální unii se neobnovuje automaticky. Vstupní podpora v Albánii, Brazílii a Řecku vychází z podílu platných hlasů pro monarchii při posledním příslušném referendu před zahájením scénáře. Síla pozdější poptávky, čekací doby, průběh zdravotních změn a pravděpodobnost vzniku soupeřícího nároku jsou parametry simulace. Věk se zvyšuje při změně roku, veřejná funkce nepotřebuje jméno držitele.

Podklady pro pravidla a vstupní hodnoty tvoří [britská pravidla nástupnictví](https://www.royal.uk/encyclopedia/succession), [začátek panování](https://www.royal.uk/queen-elizabeth-iis-accession-and-coronation), [úprava regentství](https://researchbriefings.files.parliament.uk/documents/CBP-9374/CBP-9374.pdf), [článek 43 andorrské ústavy](https://www.consellgeneral.ad/fitxers/documents/constitucio/copy_of_const-fr#page=22), [lichtenštejnské rodové právo](https://fuerstenhaus.li/en/princely-house/house-law/) a výsledky hlasování v [Albánii](https://www.sudd.ch/event.php?id=al011997&lang=en), [Brazílii](https://www.tse.jus.br/eleicoes/plebiscitos-e-referendos/plebiscito-1993) a [Řecku](https://en.wikipedia.org/wiki/1974_Greek_republic_referendum).

## Stranické vedení a osobní režimy

Vláda jedné strany, převaha jednoho člověka a rodinná kontrola jsou různé stavy. Kromě síly ústavních orgánů se sledují složení rozhodujícího výboru, obměna generace, funkční období státního úřadu a vliv reformního proudu. Sjezd může odmítnout pokračování stávajícího vedení, změnit politický kurz nebo předat vedení nové generaci. Předsednictví státu se obsazuje vlastním postupem. Současný výkon obou funkcí může skončit i bez výměny vedení strany. Volební období a limity vycházejí z úpravy při zahájení hry.

- Při soustředění moci, dlouhém působení a podpoře rodiny lze prosadit rodinné nástupnictví. Rodina může převahu ztratit. Republika zůstává republikou.
- Úspěšnost dohledu závisí na kapacitě zpravodajské služby, loajalitě aparátu a občanských právech. Při ztrátě podpory může vedení napadnout skupina uvnitř režimu. Takový převrat nevyžaduje armádu a vede se odděleně od vojenských převratů. Čistky poškozují soudržnost, odolnost institucí a kvalitu informací.
- Pokud funkce hlavy státu vyplývá přímo ze stranické funkce, změna vedení současně předá státní mandát. Při uprázdnění úřadu zastupuje hlavu státu vedení rady. Nevzniká samostatná řada prezidentských voleb. Zákonodárná rada může mít vlastní kratší volební období. Sjezd vyvolá obnovu starší rady. Boje nebo ztráta kontroly volby odloží. Sledovat lze účast a souhrnné zastoupení hnutí. Vnitřní soutěž jednotlivců o křesla se v tomto modelu nerozlišuje.
- Po úmrtí či vynuceném odchodu musí výbor schválit nástupce. Dokud hlasování vázne, dočasně přebírá pravomoci. Při rozpadu většiny může být zapotřebí prozatímní vláda.
- Výrazná převaha soudržné strany může ve společnosti s omezenými právy, kontrolou médií a slabou soudní ochranou vyústit v monopol. Při obnovení soutěže zaniká výhradní přístup k mandátům i výbor. Pravomoc připravovat hospodářské plány se ověřuje podle aktuálního zřízení. Výchozí hodnoty cílů vyjadřují modelovou ambici, výsledek závisí na ekonomice.

Příklady vstupních podkladů zahrnují [čínský sjezd v roce 1997](https://cpc.people.com.cn/GB/64162/64168/64568/65400/4429281.html), [vietnamský sjezd 1996](https://download.vietnamembassy-usa.org/vi/node/1068), [přehled vedení Laosu](https://library.fes.de/libalt/journals/swetsfulltext/14218832.PDF), [organizaci kubánské strany](https://tile.loc.gov/storage-services/master/frd/frdcstdy/cu/cubacountrystudy00huds/cubacountrystudy00huds.pdf), [souběh stranických a obranných funkcí v KLDR](https://tile.loc.gov/storage-services/master/frd/copr/North_Korea.pdf), [irácké potvrzovací referendum](https://digitallibrary.un.org/record/243147/files/CCPR_C_103_Add.2-EN.pdf), [libyjské instituce](https://tile.loc.gov/storage-services/service/ll/llglrd/2019669899/2019669899.pdf) a [doživotní funkci v Turkmenistánu](https://www.rferl.org/a/1092989.html). Počet členů výboru používá podle dostupnosti stálý výbor, politbyro či zástupnou velikost užšího vedení. U neformálních vlád jsou délky cyklů, věk odchodu a rozložení sil aproximace. Historická data nikdy neurčují vítěze budoucího hlasování.

## Sdílení moci a veřejná hlasování

Kolektivní hlava státu má vlastní období, členy a případně střídající se předsednictví. Výměna předsedajícího sama o sobě neukončuje mandát kabinetu. Nesoulad programů členů zvyšuje náklady společného rozhodnutí. Výchozí švýcarská vláda spojuje sedm resortů s rotací předsedy. [San Marino](https://reggenzadellarepubblica.sm/pub2/ReggenzaSM/en/Capitani_Reggenti/Capitani_Reggenti_In_Carica.html) volí společně dva regenty na šest měsíců. V [Bosně a Hercegovině](https://www.ohr.int/dayton-peace-agreement/annex-4/) se v tříčlenném předsednictvu střídá předseda po [osmi měsících](https://www.ohr.int/ohr-dept/legal/laws-of-bih/pdf/010%20-%20ADMINISTRATION%20AND%20ADMINISTRATIVE%20ORGANS/BH%20Rules%20of%20Procedure%20of%20the%20Presidency.pdf).

Zastoupení skupiny se určuje podle seznamu politických subjektů v ústavním profilu. Příslušnost jednotlivých občanů se neodvozuje z jazyka ani víry. Neobsazený mandát nemůže vetovat zákon. U ochrany zásadních zájmů model zastupuje složitý postup kvalifikovaným nesouhlasem alespoň dvou třetin příslušného bloku. Platí jen pro vyhrazená témata. [Libanonské rozdělení resortů](https://www.cc.gov.lb/en/constitution-and-laws/constitution/final-and-temporary-provisions/) používá vyvážený počet pozic. [Fidžijská pravidla z roku 1997](https://wipolex-res.wipo.int/edocs/lexdocs/laws/en/fj/fj011en.pdf) zajišťují účast politickým stranám s alespoň 10 % křesel. Model předpokládá přijetí nabídky a omezenou sadu resortů. Vláda se může opírat i o jiné strany při hlasování o důvěře.

Poradní rada tradičních představitelů může navrhnout změkčení návrhu. Povinné postoupení přidává jedno čtení. Jednotlivé varianty popisují [Botswana](https://www.parliament.gov.bw/index.php?Itemid=611&id=221&option=com_content&view=article), [Vanuatu](https://parliament.gov.vu/index.php/constitution) a článek VIII ústavy Palau. Podle [íránských pravidel](https://wipolex-res.wipo.int/edocs/lexdocs/laws/en/ir/ir001en.pdf) se vedle přezkumu přijatých zákonů může před volbami měnit okruh schválených kandidátek. Síla přezkumu vychází z rozdílu mezi programem, platnými právy a postavením vedení. Zákaz se týká konkrétní soutěže a neodebírá křesla dosavadním zastupitelům. Rozdílná označení prezidentské kandidátky a parlamentní strany propojuje seznam v katalogu.

U hlasování se ukládá lhůta, počet podpisů, případná podmínka účasti a regionální souhlas. Počet podpisů nemůže přesáhnout počet oprávněných voličů. V nových systémech bez konkrétního zákonného limitu platí jako modelový výchozí podíl jedno procento pro přezkum a dvě procenta pro občanský návrh. Okna sběru a návrhy témat jsou zjednodušené. Přímá hlasování probíhají nad zákony, u kterých model dokáže promítnout přijetí či zrušení do provádění.

- [Švýcarsko](https://www.ch.ch/de/politisches-system/politische-rechte/referendum/) má 50 tisíc podpisů během 100 dní nebo 100 tisíc podpisů během 18 měsíců pro iniciativu. Při změnách ústavy záleží i na hlasování kantonů. Šest kantonů má poloviční váhu.
- [Lichtenštejnsko](https://verfassung.li/Art._64) používá dva prahy. Menší se uplatní u přezkumu zákona a vyšší u iniciativy ústavního rozsahu.
- [Itálie](https://www.senato.it/istituzione/la-costituzione/parte-ii/titolo-i/sezione-ii/articolo-75) umožňuje zrušení platné úpravy po získání 500 tisíc podpisů a při účasti více než poloviny voličů. Rozpočtová, daňová a smluvní rozhodnutí jsou vyloučena.
- [Austrálie](https://peo.gov.au/understand-our-parliament/your-questions-on-notice/questions/why-are-territory-votes-only-counted-in-the-national-majority-in-a-referendum-and-could-this-ever-change) při změně ústavy vyžaduje souhlas voličů i většinu šesti států. Ostatní území přispívají pouze do celostátního součtu. V [Irsku](https://www.irishstatutebook.ie/pdf/ga.cons.pdf) je nezbytné celostátní schválení ústavní změny.
- Omezení vstupu do obranných aliancí se řídí platnou ústavou a přijatým mandátem. Rakousko vyžaduje kvalifikovanou většinu. U Irska model používá veřejný mandát při zásadní změně politiky neutrality jako aproximaci politické překážky. Nejde o univerzální právní povinnost u každé vojenské spolupráce.

## Místní správa při rozpadu státu

Katalog výchozích poměrů odlišuje skupinu držící skutečnou moc od psané ústavy. Po změně vládnoucího hnutí či ústavy přestane platit vstupní údaj o jeho soupeři. O vzniku konfliktu rozhoduje vývoj simulace.

Každý měsíc se v regionu porovnají nároky místních hnutí, ozbrojených frakcí, aktivních front a stran občanského konfliktu. Rozhoduje nejsilnější doložený nárok. Pro vítězství povstalců na základě bojů musí vítězná síla ovládat území alespoň poloviny voličů. Mezinárodní uznání se vyhodnocuje samostatně. Při rozpadu státu v ostatních regionech dál působí místní rady. Jejich schopnost poskytovat služby závisí na příjmech, bezpečnosti, kvalitě správy a místní autoritě. Stávky a spory o kontrolu se projeví v cestovním ruchu i ve skutečné výrobě.

K obnově společné prozatímní vlády je potřeba souhlas většiny regionů zastupujících zároveň většinu oprávněných voličů. V historii se zobrazí výsledek konference včetně zamítnutých dohod. [Pravidla pro jednání rad](calibration/world-regimes.md#obnova-ústřední-správy-po-rozpadu) zohledňují i regiony, kde právě nemá kdo svobodně jednat.

Místní příjmy jsou položkou uvnitř již vybraných daní. Správa může použít nejvýše svůj podíl na uskutečněných nákupech civilních veřejných služeb. Výpočet vylučuje obranu i sociální pojištění. Souhrnné příjmy i výdaje obsahují každou částku jednou, centrální část ji nezahrnuje. Rozdíl mezi službami a vlastními příjmy vyjadřuje závislost na dalších poskytovatelích. Převodem pravomoci nevzniká hotovost, půjčka ani dodatečný HDP. Při osamostatnění zůstávají uzavřené účty původní zemi, budoucí povinnosti přecházejí s územím.

## Dočasný mandát a hospodářské zájmy

Úřednická vláda s důvěrou většiny má 180 dní od účinnosti dohody. Smí řešit stabilizační opatření v daních, službách a investicích. Její návrhy vyžadují hlasování. Po skončení dohody nebo ztrátě většiny může parlament sestavit jinou vládu i tam, kde předčasné volby ústava vylučuje. Běžná dočasná správa bez mandátu nemůže prosazovat vlastní program.

Vliv podnikatelských skupin vychází z rozdělení čistých likvidních úspor, soukromého vlastnictví kapitálu, koncentrace trhů a podílu darů na financování stran. U domácností s nízkými úsporami má větší váhu rozdělení příjmů. Rozložení majetku mezi příjmové pětiny zachycuje jen část rozdílů uvnitř země. Moc odborů závisí na svobodě sdružování a podmínkách na trhu práce. Při hlasování může součet těchto tlaků změnit hodnocení návrhu nejvýše o šest bodů. Výsledek stále závisí na programu, koalici a disciplíně poslanců.

Dlouhodobý vliv úzké skupiny vlastníků vyžaduje slabý dohled i přístup k rozhodování. Hodnocení se objeví po dvanácti měsících vysokého vlivu. Veřejná kontrola, konkurence a vyšetřování jej mohou snížit. Jde o průběžný ukazatel, který může provázet různé ústavní formy i úrovně politických práv.

## Územní pravomoci a ratifikace

Územní uspořádání se může měnit v obou směrech mezi unitárním státem, přenesenou samosprávou, federací a konfederací. Jde o pravomoci uvnitř jedné mezinárodní hranice. Sjednocení států a odtržení mají vlastní územní řízení. Jediný správní celek se sám nefederalizuje.

- O návrhu rozhoduje trvalý rozsah místních kompetencí a poptávka voličů vyjádřená podporou stran. V jednom kole lze změnit uspořádání jen o jeden stupeň.
- Samostatná změna vyžaduje provedený zákon o regionálních pravomocích a dvě třetiny obsazených mandátů. Po ratifikaci se upraví podíl veřejných služeb pod místní správou. Zůstává mandát vlády, volební období, právní ochrana skupin, nástupnictví i pravidla neutrality.
- U nové ústavy hlasují přítomné politické bloky s ohledem na program. Při všeobecném hlasování se počítá účast a podpora podle regionů. Platí zákonné kvórum a váhy regionů. Změna federálního nebo konfederálního uspořádání vyžaduje většinu hlasů i územních celků.
- Svolaná konference delegátů může jednat o ústavě i při přerušení voleb. Zasedání samo neznamená obnovu výkonné moci. Při vojenské správě, okupaci, převaze konkurenční správy nebo po uzavřené konvenci nelze opožděně svolat původní konferenci.

## Složení sněmovny a účast

Způsob hlasování, uzavírací klauzule, obnova křesel a povinnost účasti vycházejí z ústavního profilu. Mohou se změnit s novou ústavou. Pokud volební povinnost platí jen v určitém regionu, zvýší se příslušná místní základna účasti. Veřejná podpora, vzdělání, důvěra, dostupnost voleb a rozložení obyvatel dál mění konečnou účast.

Členové nestranických komor hlasují jednotlivě. U regionálního rozdělení křesel se sčítají mandáty v rámci hospodářských regionů, bez dodatečných míst při změně hranic. Vyžaduje-li zákon další čtení po delegacích, má každá delegace jeden hlas. Obě čtení mohou proběhnout během jediného měsíčního období. Výsledek souhlasu panovníka se vyhodnotí jednou.

U nepřímé volby výkonné hlavy státu se kontroluje, zda volby obnovily i mandáty, ze kterých lze vybírat. Částečná obměna okresních křesel sama neukončuje funkční období. Po dosažení limitu po sobě jdoucích období musí komora vybrat nového držitele. Při rovnosti hlasů se nové kolo koná při dalším projednání.

## Mimořádné pravomoci

Vyhlášení vyžaduje doloženou invazi, ozbrojenou vzpouru s územním ziskem, vážnou potravinovou krizi nebo souběh dlouhé stávky a ztráty kontroly nad bezpečnostními složkami. Samotné nepříznivé průzkumy veřejného mínění nestačí. Když se krizová situace zlepší, mimořádný stav končí i před uplynutím lhůty. Při změně režimu se původní pověření ruší.

Ve výchozím nastavení trvá pověření dva či tři měsíce a lze je dvakrát prodloužit. Jde o modelové lhůty měnitelné v ústavním profilu. Při prodloužení rozhodují podle zřízení mandáty stran, členové kolektivní vlády či panovnická moc. Po zamítnutí nelze nepřetržitý krizový stav každý měsíc vyhlásit znovu pod stejnou záminkou. Při slabém dohledu může exekutiva obejít limit jednou. Takový postup oslabí veřejnou důvěru a občanská práva, zvýší pravděpodobnost ústavní žaloby a může ho ukončit obnovený soudní dohled.

Po dobu účinnosti se část faktického rozhodování přesune k exekutivě. V humanitární a válečné krizi vzroste požadavek na výdaje na pomoc. Skutečné čerpání je omezené stejným rozpočtem, úvěrovou dostupností a schopností státu služby dodat. Datum skončení už do výdajů nepatří. Zkreslené informace mohou zpozdit zjištění místního nedostatku jídla i přípravu rozhodnutí. Spory institucí mohou o měsíc prodloužit jednání o zákonech. Projednání naléhavé pomoci má přednost, pravidla hlasování zůstávají v platnosti.

## Stávky a omezení výroby

Nespokojenost, schopnost organizovat protest a účast na stávce se posuzují odděleně. Zásahy bezpečnostních složek a dohled mohou narušit organizaci demonstrací, hospodářská tíseň tím nezmizí. Míru zapojení pracovníků ovlivňují síla odborů, svoboda sdružování a podíl neformální práce. Podíl neodpracovaného času se projeví v činnosti firem i ve službách. Největší dopad má stávka během prvních měsíců. Při prodlužování klesá její účinek i pravděpodobnost dalšího pokračování. Úspěšné rozehnání shromáždění může stávku ukončit. Po návratu do práce je před novou celostátní akcí potřeba čas na přípravu. Parametry rozsahu, projevu na výkonu a ekonomického tlaku na návrat do zaměstnání jsou modelové.

## Vrchní velení a válečný stav

Každá z 200 výchozích ústav World 2000 má `commandLaw`. Na začátku hry je aktivních 198 samostatných správ. O rozhodnutí se vždy žádá podle platné ústavy. Po změně režimu se původní článek podle kódu země nedohledává. Vojenská vláda používá rozhodování vojenské rady. Ústavy bez podrobného profilu, včetně starších uložených her, používají obecnou proceduru daného zřízení a články o prezidentském velení.

- `commander` označuje vrchní velení, `control` politické řízení. `wartimeCommander` může při povoleném válečném stavu převzít velení. V Německu tak na místo ministra obrany nastoupí kancléř. Operace provádí štáb.
- `declaration` upravuje vyhlášení války a rozhodnutí o válečném stavu při napadení. `mobilization` samostatně upravuje povolání záloh. `actor` označuje vydávající orgán, `vote` určuje další nutný souhlas. Je-li rozhodujícím orgánem sám parlament, proběhne jediné hlasování. `Unavailable` nepřiděluje zemi samostatnou pravomoc. Nepředpokládáme tím automatický vstup země, která zajišťuje ochranu.
- `Executive` rozhoduje bez dalšího hlasování, `Cabinet` potřebuje souhlas vlády a `Council` kolegia. `Assembly` znamená jednu rozhodující komoru, `Upper` horní komoru, `Both` obě odděleně a `Joint` společné hlasování. Dvě třetiny se zaokrouhlují nahoru. Německý stav obrany vyžaduje ve hře dvě třetiny v dolní komoře a většinu v horní. Na Filipínách musí dvě třetiny získat každá komora, v Thajsku se počítají dohromady. Volební účast, kvóra a hlasování jednotlivých delegací aproximujeme obsazenými mandáty.
- Před prvním rozdělením křesel horní komory se použije poměr hlasů dolní komory. Pokud ústava nemá počet senátorů pro volby, `upperSeats` dodává velikost komory pouze pro vojenská hlasování. Nezavádí další volby. Není-li znám počet členů bezpečnostní rady, rozhoduje modelovaná podpora bez vymyšleného součtu hlasů.
- Volená hlava státu v parlamentní republice a prezident s vrchním velením v duální exekutivě mohou mít samostatné hráčské křeslo. Předkládání návrhů a spolupodpis se odvozují od konkrétního úkonu. V českém modelu prezident povolává zálohy na návrh vlády. Válečný stav schvalují obě komory. Články `defensiveWarOnly` a `territorialDefence` omezují útočnou válku, druhý i zahraniční operace. Platí také pro přípravu války, eskalaci diplomatické krize a připojení k útočníkovi.
- Napadená země se brání okamžitě. `emergencyDays` u daného úkonu připouští dočasné oprávnění s následným hlasováním. Vypršení se kontroluje denně. Po zániku souhlasu nelze dál povolávat zálohy na jeho základě. Souhlas s válkou nenahrazuje souhlas s nasazením v zahraničí.

### Podklady a hranice modelu

[Evidence po zemích](../data/research/military-law-2000.tsv) odkazuje na [Comparative Constitutions Project](https://comparativeconstitutionsproject.org/download-data/), Elkins a Ginsburg, *Characteristics of National Constitutions*, verze 5.0, řez 1999. Sloupce s články odpovídají COMCHIEF, WAR a WARAP. Prázdné pole znamená chybějící odkaz. Ze 191 přiřazených záznamů má 155 přímé kódování, 28 přenos z jiného znění a 8 je bez kódování. Devět dalších území je mimo tento řez. Rok události a případný zdrojový rok patří k datům CCP. Doplňkové odkazy zahrnují i pozdější konsolidace, zdroje k územní správě a historickému složení komor. Články jsou vodítko k ověření, při převratech či rozkladu vlády zohledňujeme i skutečný stav institucí.

CCP samostatně nekóduje povolání záloh. Sloupec `callup_basis` rozlišuje 40 profilů s konkrétním ustanovením o mobilizaci nebo povolání (`provision`), 130 odvozených z pravomocí a praxe exekutivy (`model`) a 30 bez samostatného běžného povolání (`unavailable`). Poslední skupina zahrnuje i státy bez stálé armády, kde by v krajním případě mohl vzniknout mimořádný sbor. Politické řízení, konzultace zastoupené souhlasem kabinetu, podpisy a pravidelné přezkumy jsou herní zjednodušení.

- Při napadení má Ukrajina pro potvrzení mobilizace dva dny, Bělorusko tři a Rumunsko pět. Jednodenní přezkum v Albánii, Brazílii, Estonsku, Japonsku a Litvě zastupuje neprodlené projednání nebo příští zasedání. V Japonsku jde o obranný rozkaz. V JAR následuje do sedmi dnů souhlas s válečným stavem. V Zambii se podobná lhůta vztahuje na veřejnou nouzi, vyhlášení války se řídí jiným článkem.
- Švýcarská povinnost svolat parlament při nasazení přes 4 000 osob nebo nad tři týdny je převedena na dočasný strop 4 000 záložníků a kontrolu po 21 dnech. Funkci generála zastupuje náčelník štábu.
- V USA je početní limit částečného povolání podle 10 USC § 12302 převeden na nejvýše milion současně mobilizovaných bez schváleného válečného stavu. Model nerozlišuje všechny kategorie rezerv ani individuální délku služby. Kongres rozhoduje o vyhlášení války odděleně od časově omezeného zahraničního nasazení.

## Zahraniční nasazení a průběžná kontrola

Ústavní souhlas se vztahuje ke konkrétní zemi, konfliktu a rozhodnutí o nasazení. Domácí obrana napadeného státu nečeká na hlasování. Výprava do ciziny a vojenská pomoc spojenci podléhají režimu exekutivy, předchozímu souhlasu parlamentu, následné ratifikaci nebo rozhodnutí kolegia. Omezení na územní obranu platí i při pozvání do koalice. Závazek vůči spojenci může stále vést k jiné formě pomoci. Zahraniční operaci může zablokovat i rozpad institucí, úřednická vláda s omezeným mandátem či neobsazená funkce. Mínění −100 spouští krizi s konzultací a vyšší politickou podporou případného zásahu. Potřebná ústavní procedura zůstává v platnosti.

Příslušné komory hlasují zvlášť. Vychází se z obsazených křesel v každé komoře, programu stran, vztahu ke kabinetu a hlavě státu, dohod o důvěře, podpory veřejnosti a únavy z války. Pokud na začátku hry chybí rozložení druhé komory, použije se do jeho vytvoření poměr hlasů v první komoře. Model většiny obsazených křesel a zaokrouhlení uvnitř stran jsou zjednodušení. Rada bez známého počtu členů používá míru podpory bez počtu hlasů. Válečné scénáře vyvolané explicitní deklarací pro zkoušky dostávají první dočasné pověření. Při další kontrole postupují podle stejných pravidel jako v běžné simulaci.

Obnova se posuzuje i mimo běžnou strategickou poradu, například po výměně kabinetu nebo po uplynutí ratifikační lhůty. Ztráta pověření omezuje nové zahraniční operace, vysílání posil a nálety, zachovává možnost návratu a obrany doma a vytváří tlak na dohodu. Pro ukončení války se nadále vyžaduje souhlas stran či kapitulace. Politická cena ztrát závisí na veřejné kontrole, přístupu k informacím, ohrožení státu a při dlouhém konfliktu i na vyčerpání vládnoucích elit. Zkreslené informace zvětšují chybu při posouzení šancí a průběhu operace oběma směry.

Profily zachycují výchozí podmínky roku 2000. Oddělené schvalování oběma komorami vychází mj. z čl. 39 české a čl. 78 italské ústavy. Čl. 102 ruské ústavy počítá pro nasazení v zahraničí s Radou federace. Americká procedura rozlišuje šedesátidenní lhůtu a další pravidelnou kontrolu. Britský a indický model připisují první rozhodnutí exekutivě. Japonské omezení odpovídá tehdejšímu výkladu čl. 9. Společný interval opakované kontroly, měsíční délka českého nouzového stavu a převod pravidel pro různé druhy konfliktu na jednu zahraniční misi jsou aproximace. Historické změny práva po zahájení hry se nepředepisují.

## Pozorování institucí

Na mapě lze odděleně zobrazit státní zřízení a politická práva. V detailu politiky má každá instituce vlastní řádek. Plná délka sloupce ukazuje skutečný vliv, značka představuje ústavní podíl. Každá z těchto dvou sad podílů dává před zaokrouhlením dohromady 100 %. Důvěra se vyhodnocuje zvlášť pro každou instituci. Pokud ještě neproběhlo měsíční hodnocení, zobrazuje se pouze dostupný údaj. Neobsazená křesla, křesla bez zařazení a podpora zvenčí se do vládního bloku nepřičítají.

Srovnání v politickém detailu načítá dvě země najednou přes `GET /api/worlds/{id}/institutions?first=CZE&second=FRA`. Odpověď vždy používá jednu revizi a větev světa. Při prohlížení minulosti bere oba sloupce ze stejné uložené uzávěrky podle parametru `date`. Srovnání nevyžaduje načtení druhého úplného detailu země. V přehledech jsou u politických funkcí pouze stranické příslušnosti, případně nestranický status.

## Vznik samostatného státu

Při rozdělení se souhlas s oddělením váží podle počtu oprávněných voličů a účasti v jednotlivých regionech. Nízká účast oslabuje vliv výsledku na počáteční podporu prozatímní vlády. Pokud hlasování neproběhlo, do rozhodování vstupuje místní podpora hnutí a spokojenost obyvatel. Samotné ovládnutí území hnutím není mandátem od voličů. Vliv počátečního souhlasu na dlouhodobý cíl podpory postupně zanikne za dva roky. Politika a výsledky vládnutí působí už od prvního měsíce.

Za počáteční spojence nové správy se z řad ozbrojených sil počítají jen skutečně převedení přeběhlíci. Převzatá výzbroj, nerozdělené rezervy a automatický podíl na zděděných jednotkách takovou podporu nezajišťují. Připojení armády současně dává důstojníkům větší politickou váhu. Koeficienty přenosu a délka odeznívání jsou parametry modelu.

## Vyslovení důvěry a výměna kabinetu

Pravidla jmenování a odvolání vlády se vyhodnocují odděleně. Záleží na počtu obsazených křesel, přítomných, hlasů pro a proti a na tom, zda je nutné hlasovat. Například v Česku musí být přítomna alespoň třetina poslanců. Zdržení se hlasování o důvěře nesnižuje počet přítomných. K vyslovení nedůvěry je třeba většina všech poslanců. Řecká úprava při hlasování o důvěře vyžaduje vedle většiny přítomných alespoň dvě pětiny všech poslanců. Ve Španělsku může po 48 hodinách uspět ve druhém kole kandidát s prostou většinou hlasů. Při konstruktivním hlasování o nedůvěře musí nástupce získat nadpoloviční většinu všech poslanců.

V zemích bez povinného hlasování při jmenování ověřuje vyjednávání, zda kabinet může v parlamentu obstát. Ve westminsterské tradici přichází zkouška podpory při projednání programu nebo rozpočtu. V jiných soustavách stačí, pokud se proti kabinetu nesejde většina. V žádném z těchto případů se do přehledu nedoplňují hlasy z neuskutečněného hlasování. Jestliže ústava požaduje formální souhlas, zobrazí se až při skutečném převzetí mandátu. Ztráta způsobilosti strany nebo změna zákonné podmínky během jednání může zabránit jmenování.

Pokud první většina nevznikne, může ústava nařídit několik pověření k sestavení vlády. Vláda v demisi pokračuje v běžné správě. Jednotlivé termíny a případné odmítnutí se ukládají do kalendáře. Předčasné volby mohou být povinné nebo záviset na rozhodnutí hlavy státu. Uplatní se i ochrana začátku či konce funkčního období a případná blízkost řádné volby. Mimořádná volba může podle pravidel zachovat původní termín řádné volby. Podrobnosti a zjednodušení uvádí [přehled ústavních lhůt](calibration/world-cabinets.md#neúspěšné-sestavování-vlády).

O vládě rozhoduje také dění uvnitř stran. Pokles podpory, skandál, únava, vnitřní opozice nebo opakované spory zvyšují šanci vyvolat souboj o vedení. Nový předseda automaticky nezíská premiérský úřad. Vyžaduje se odpovídající forma vlády, souhlas sněmovny podle platných pravidel a předání funkce. Menší koaliční strany mohou odejít i kvůli ztrátě voličů nebo snaze odlišit se před volbami. Při úvaze o předčasných volbách se porovnávají aktuální preference s podílem minulých hlasů. Rozdíl mezi mandáty a hlasy ve většinovém systému tak sám o sobě nevyvolá volby.

Počty hlasujících se odvozují z velikosti klubů, vztahů, programů, dohod a individuální podpory nezařazených. Přepočet jednání na dny, odhad absence, volební motivace a společné datum jmenování a dokončené investitury jsou zjednodušení. Datum zahájení historicky doloženého kabinetu se při plánování nepoužívá. Přehledy skutečných voleb a vlád slouží k [nezávislé kontrole výsledků](calibration/world-cabinets.md).

## Kluby a regionální volební mapy

V souboru `assemblies-2000.json` zůstává u každé sněmovny výsledek posledních voleb. Pokud se před zahájením scénáře změnily kluby, pole `caucuses` určuje skutečně zasedající skupiny a vládu k uvedenému dni. Tak lze oddělit rozpad volební aliance od pozdější soutěže jejích členů. Po načtení uložené hry se znovu nerozdělují již převedená křesla.

V `political-baselines.json` jsou volitelné počáteční váhy pro kandidáty, kteří nevystupovali pod svou současnou značkou v předchozích volbách. Pole `landscape.campaign` vstupuje jen do založení stran. Může rozdělit celou podporu nebo vyhradit podíl pro nový subjekt, bez změny výsledku minulého hlasování. Další vývoj vychází z preferencí a politické soutěže. Pokles podpory, spory a zánik stran dál ovlivňují i regionální základny a společné nominace.

Volební mapa `map` náleží sněmovně. Může určit velikost obvodů s otevřenými listinami, bloky nezávislé poměrné části, vyrovnávací mandáty se samostatnými delegacemi nebo společné nominace. Použití vyžaduje slučitelný volební zákon a úplnost mapy. Při změně počtu křesel nebo území dostávají hlas i nové regiony podle obecného přepočtu. Pakt pro jednomandátové obvody nepřevádí hlasy pro poměrnou část. Oblasti a velikosti obvodů jsou agregované na hranice modelu. Parametry přenosu hlasů, síly místních organizací a doby poklesu historické podpory jsou aproximace.

Při odchodu samostatného obvodu zaniká právě jeho delegace. Její křesla se odečtou z aktuálního složení sněmovny při rozdělení státu. Původní výsledky hlasování zůstávají v historii. Zbývající samostatné obvody dál volí podle svého statutu. Ve všeobecném hlasování bez odevzdaných hlasů se soutěžená místa ponechají neobsazená. Odevzdané hlasy pro jinou část voleb se počítají zvlášť.

## Převzetí moci silou

Řádné vystřídání vedoucí skupiny kvůli věku nebo zdraví se samo o sobě nepočítá jako převrat. I při vítězství ozbrojené frakce je pro takovou klasifikaci nutné rozlišit vynucený střet s dosavadním vedením. Samostatná palácová výměna v politbyru se dál sleduje zvlášť.

`MilitaryIntervention` odděluje podnět k pokusu od pravděpodobnosti jeho úspěchu. Vliv nedávné změny moci slábne postupně. Úřadující junta a vlastní dřívější převrat se překrývají, proto se nepočítají jako dva nezávislé vlivy. Povstalci mohou stáhnout část ochotných jednotek na svou stranu. Při pokusu rozhoduje také připravenost, soudržnost důstojníků a loajalita bezpečnostních složek včetně jejich schopnosti plán včas odhalit.

Polohy oddílů se kontrolují až při pokusu. Započtou se přítomné pozemní síly u vlastních sídel státní moci. Oddíly v přesunu, na misi, v nuceném odpočinku nebo vyřazené z činnosti místní posádku neposilují. Únava její účinnost snižuje. Při neznámé poloze sídla se nepřidává místní výhoda ani postih.

Podpora vrchního velení a síť nespokojených důstojníků mají při rozhodování samostatnou úlohu. Obě větve sdílejí celkové měsíční riziko. Jeden náhodný los určí, jestli dojde k pokusu a která skupina jej povede. Při stejné celkové pravděpodobnosti určí složení skupin pouze původ pokusu. Za měsíc lze započítat jediný pokus. Vítězná nebo právě poražená skupina nemůže vzápětí zopakovat svoji operaci. Během konsolidace mohou zasáhnout její soupeři. Soudržné velení napomáhá koordinaci vedení a současně omezuje podporu jeho odpůrců. Potlačení malé frakce oslabí ambice důstojníků méně než porážka vrchního velení.

Uložená hra rozliší původ posledního pokusu. Záznamy před začátkem hry a starší uložení bez tohoto údaje nesou neurčený původ. Při vyhodnocení se sledují zvlášť zásahy velení, ozbrojených frakcí a bezpečnostní služby. Srovnávací řada potvrzuje souhrnnou četnost a úspěšnost. Rozdělení mezi tyto tři skupiny a účinek soudržnosti zůstávají modelovými předpoklady.
