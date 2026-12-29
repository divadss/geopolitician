using System.Collections.Immutable;

namespace WorldSim.Simulation;

public static partial class FoundingCatalog
{
    // A route can supply a mandate for several institutions. This list is
    // independent of local eligibility (votes, garrisons, treaties, etc.).
    // The appointment describes who receives power under the chosen charter.
    internal sealed record Transition(string Appointment, ImmutableArray<string> Routes);

    private static readonly Dictionary<string, Transition> Transitions = new(StringComparer.Ordinal)
    {
        ["parliament"] = new(
            "Sněmovna pověří sestavením vlády premiéra. Kabinet bude potřebovat její důvěru.",
            ["vote", "unilateral", "treaty", "federation", "buyout", "decolonization", "mediation", "guarantee", "peace", "collapse", "convention", "civicStrike"]),
        ["president"] = new(
            "Výkonná moc připadne prezidentovi. O dalším mandátu rozhodnou voliči přímo.",
            ["vote", "unilateral", "treaty", "federation", "buyout", "decolonization", "mediation", "guarantee", "peace", "uprising", "convention", "civicStrike"]),
        ["dual"] = new(
            "Prezident se o výkonnou moc podělí s premiérem odpovědným sněmovně.",
            ["vote", "unilateral", "treaty", "federation", "decolonization", "mediation", "peace", "convention", "civicStrike"]),
        ["assembly"] = new(
            "Prezidenta s výkonnými pravomocemi bude volit sněmovna.",
            ["vote", "unilateral", "treaty", "federation", "buyout", "decolonization", "mediation", "peace", "convention", "civicStrike"]),
        ["directory"] = new(
            "Vládu převezme kolektivní rada. Její předseda má při rozhodování jeden hlas.",
            ["vote", "unilateral", "treaty", "federation", "mediation", "peace", "collapse", "convention", "civicStrike"]),
        ["parliamentCrown"] = new(
            "Panovník přijme ústavní omezení. O složení vlády rozhodne většina ve sněmovně.",
            ["vote", "treaty", "federation", "buyout", "decolonization", "mediation", "peace", "convention", "royalCharter"]),
        ["dualCrown"] = new(
            "Panovník povede vládu. Na přijímání zákonů se bude podílet také sněmovna.",
            ["treaty", "buyout", "decolonization", "guarantee", "royalCharter", "dynasty"]),
        ["absolute"] = new(
            "Panovník získá nejvyšší výkonnou i zákonodárnou pravomoc. Korunu zdědí jeho nástupce.",
            ["guarantee", "dynasty", "fealty"]),
        ["elective"] = new(
            "O držiteli koruny rozhodne sbor volitelů. Po uvolnění trůnu se volba zopakuje.",
            ["treaty", "decolonization", "mediation", "convention", "electors"]),
        ["councilCrown"] = new(
            "Vládnoucí rod svěří výběr panovníka rodové radě. Ta rozhodne i o nástupnictví.",
            ["guarantee", "decolonization", "dynasty", "fealty"]),
        ["rotating"] = new(
            "Členské monarchie se budou střídat v čele federace. Společný kabinet povede premiér.",
            ["treaty", "crownUnion", "federalDiet"]),
        ["electoral"] = new(
            "Vládní hnutí zajistí prezidentovi převahu v úřadech. Opozice bude soutěžit v nerovných podmínkách.",
            ["unilateral", "guarantee", "emergency", "movement"]),
        ["party"] = new(
            "Jediná strana získá výsadní postavení. O jejím vedení bude rozhodovat sjezd.",
            ["uprising", "collapse", "movement", "congress"]),
        ["junta"] = new(
            "Velitelé vytvoří vojenskou radu. Její předseda bude pro zásadní rozhodnutí potřebovat souhlas ostatních členů.",
            ["coup", "uprising", "collapse", "officers", "militaryMandate"]),
        ["personal"] = new(
            "Výkonná i zákonodárná moc se soustředí v rukou jediného vůdce bez pevného konce mandátu.",
            ["coup", "uprising", "collapse", "emergency", "movement"]),
        ["clerics"] = new(
            "Nejvyšší pravomoc získá duchovní rada, která zvolí svého předsedu a bude přezkoumávat zákony.",
            ["uprising", "collapse", "synod", "communities"]),
    };

    internal static Transition ForGovernment(string form) => Transitions[form];

    // These are initiatives organised by the founding campaign itself.
    // They imply neither a favourable public ballot, central consent nor
    // the defection of a garrison. Each government has at least two.
    private static ImmutableArray<FoundingRoute> LocalInitiatives() =>
    [
        new("convention", "Ústavodárné shromáždění", 17, 2,
            "Delegáti dohodnou pravidla přechodné vlády.",
            "Místní spolky a zastupitelé vyšlou delegáty, kteří sestaví prozatímní správu. Dohoda zavazuje účastníky sněmu.",
            "Široká účast posílí postavení první vlády. Sněm nemá souhlas původního státu, takže hranice i tranzit zůstanou předmětem jednání.",
            "Zástupci obcí, profesních sdružení a občanských spolků svolali ústavodárný sněm.",
            "Menší obce podmínily účast zveřejněním zápisů. Po dohodě se vrátily k jednání o listině.",
            "Delegáti přijali zakládací listinu a předali prozatímním úřadům správu nezávislé země.") { InitialCapital = 36 },
        new("civicStrike", "Občanská stávka", 7, 3,
            "Stávkové výbory prosadí změnu správy.",
            "Občanské výbory spojí požadavek na obnovení práce se vznikem odpovědné místní vlády.",
            "Výbory předají úřady civilní vládě. Rychlé odtržení zhorší její vyjednávací pozici vůči původnímu státu.",
            "Odbory a místní spolky vyhlásily stávku a ustavily společný občanský výbor.",
            "Zaměstnanci nemocnic a dopravy vymohli výjimky pro základní služby. Výbor se zavázal předat úřady civilní správě.",
            "Výbor ukončil stávku a předal řízení nezávislé země prozatímní civilní vládě.") { InitialCapital = 28 },
        new("royalCharter", "Ústavní pakt s korunou", 28, 1,
            "Sněm nabídne korunu za respektování ústavy.",
            "Místní delegáti nabídnou trůn zakládajícímu rodu pod podmínkou zachování pravomocí sněmu.",
            "Písemná dohoda posílí přijetí nové dynastie. Podíl panovníka na vládě určí listina, uznání hranic se bude vyjednávat zvlášť.",
            "Místní delegáti navrhli svěřit korunu rodu ochotnému přijmout psanou ústavu.",
            "Zástupci rodu po sporu o pravomoci sněmu přistoupili na přesné rozdělení moci v listině.",
            "Po složení přísahy na ústavu sněm prohlásil zemi za nezávislou monarchii.") { InitialCapital = 39 },
        new("dynasty", "Založení dynastie", 18, 2,
            "Místní předáci svěří korunu jednomu rodu.",
            "Zástupci vlivných rodin vyberou zakládající rod a uzavřou dohodu o předávání koruny.",
            "Dohoda pomůže při ustavení dvora. Vyloučené skupiny mohou zpochybnit nárok rodu i postavení vlády.",
            "Místní předáci se sešli nad návrhem, aby zemi zastupoval jediný panovnický rod.",
            "Dvě větve zakládajícího rodu zpochybnily pořadí nástupnictví. Přijaly společná pravidla zakládací listiny.",
            "Předáci prohlásili zemi za nezávislé království a svěřili korunu zakládajícímu rodu.") { InitialCapital = 33 },
        new("fealty", "Přísaha věrnosti", 8, 3,
            "Správci se podřídí novému panovnickému dvoru.",
            "Skupina místních správců vypoví poslušnost původní vládě a zaváže se k věrnosti panovnickému rodu.",
            "Panovnický dvůr převezme úřady s úzkou základnou podpory. Původní vláda může reagovat na porušení služební přísahy.",
            "Část místních správců odmítla obnovit přísahu původní vládě a obrátila se na stoupence nového dvora.",
            "Spor o platnost starých pověření ukončila přísaha správců panovnickému rodu.",
            "Správci odevzdali zemské pečeti novému dvoru a vyhlásili nezávislost monarchie.") { InitialCapital = 24 },
        new("electors", "Kolegium volitelů", 7, 3,
            "Sbor volitelů vybere prvního panovníka.",
            "Zástupci obcí a sdružení ustaví kolegium s právem volby panovníka při každém uvolnění trůnu.",
            "První volbou získá koruna mandát kolegia. Ostatní skupiny mohou napadnout výběr volitelů a původní stát trvá na svém nároku.",
            "Zástupci obcí a sdružení ustavili kolegium pro volbu prvního panovníka.",
            "Při sporu o hlasovací práva kolegium odmítlo přiznat kterémukoli rodu dědičný nárok na trůn.",
            "Po zvolení panovníka vyhlásilo kolegium nezávislost země a potvrdilo volební řád pro další nástupnictví.") { InitialCapital = 27 },
        new("crownUnion", "Dohoda panovnických domů", 21, 2,
            "Zúčastněné rody sjednají střídání koruny.",
            "Vyžaduje souhlas partnerské monarchie s federací a střídáním panovníků.",
            "Dohoda rodů usnadní předání koruny. Vztahy s původním státem zůstanou otevřené.",
            "Zástupci panovnických domů otevřeli jednání o společné koruně.",
            "Po sporu o první funkční období přijaly zúčastněné rody závazné pořadí při předávání koruny.",
            "Zástupci rodů vyhlásili vznik nezávislé monarchie a potvrdili její účast na společné koruně.") { InitialCapital = 35 },
        new("federalDiet", "Společný zemský sněm", 11, 3,
            "Delegáti členských zemí ustaví federální vládu.",
            "S účastí ve federaci musí souhlasit druhá monarchie. Delegáti členů dohodnou rozdělení pravomocí.",
            "Sněm propůjčí kabinetu mandát obou zemí. Převzetí úřadů bez dohody s původní vládou zvyšuje riziko zásahu.",
            "Zemští delegáti svolali společný sněm nad návrhem federace monarchií.",
            "Menší delegace si vyžádala záruku, že žádný ze členů neobsadí trvale společný trůn.",
            "Sněm vyhlásil nezávislost země a přijal společná pravidla federace se střídáním koruny.") { InitialCapital = 30 },
        new("emergency", "Mimořádné pravomoci", 9, 4,
            "Krizový výbor soustředí moc v rukou předsedy.",
            "Místní výbor svěří předsedovi řízení všech úřadů. O rozsahu těchto pravomocí rozhodne úzký okruh jeho stoupenců.",
            "Vláda získá kontrolu nad úřady s nízkou počáteční důvěrou. Proti jejímu postupu se může postavit opozice i původní stát.",
            "Po sporu o pravomoci úřadů ustavili místní správci krizový výbor.",
            "Předseda výboru si vyžádal mimořádné pravomoci. Odpůrci návrhu na protest odešli.",
            "Předseda převzal úřady od krizového výboru a vyhlásil samostatnost země.") { InitialCapital = 22 },
        new("movement", "Převzetí moci hnutím", 19, 2,
            "Hnutí za nezávislost obsadí klíčové úřady.",
            "Vedení hnutí sestaví vlastní správu a podřídí jí místní úřady. Dalším politickým skupinám odmítne účast v přechodné vládě.",
            "Hnutí má vlastní síť organizátorů, ale jen omezený mandát. Původní vláda může zpochybnit převzetí úřadů.",
            "Hnutí za nezávislost vytvořilo vedle dosavadních úřadů vlastní správní výbory.",
            "Vedení hnutí odmítlo společnou přechodnou vládu a začalo jmenovat vlastní správce.",
            "Výbory předaly klíčové úřady vedení hnutí, které vyhlásilo nezávislost.") { InitialCapital = 28 },
        new("congress", "Slučovací sjezd", 9, 4,
            "Místní organizace vytvoří jedinou vládní stranu.",
            "Vedoucí skupiny hnutí za nezávislost se sloučí na společném sjezdu a svěří řízení země ústřednímu výboru.",
            "Výbor se může opřít o stranický aparát. Vyloučení konkurence ztíží uznání státu a oslabí přijetí vlády.",
            "Místní organizace svolaly společný sjezd k vytvoření jednotné politické strany.",
            "Po sporu o zastoupení frakcí odmítl sjezd samostatné kandidátky ostatních uskupení.",
            "Sjezd vyhlásil nezávislost a předal řízení země ústřednímu výboru nové strany.") { InitialCapital = 24 },
        new("officers", "Vzbouřený důstojnický sbor", 8, 4,
            "Důstojníci z regionu ustaví vlastní velení.",
            "Důstojníci pocházející z regionu vypoví poslušnost ústřednímu velení a vytvoří samostatnou radu.",
            "Rada převezme vládu s úzkou podporou a vysokým rizikem zásahu. Odchod důstojníků sám o sobě nezajistí přechod dalších jednotek.",
            "Skupina důstojníků z regionu odmítla další podřízenost ústřednímu velení.",
            "Členové důstojnického výboru si rozdělili odpovědnost za správu a požadovali odstoupení civilního vedení.",
            "Důstojnický sbor vyhlásil nezávislost a vlády se ujala vojenská rada.") { InitialCapital = 21 },
        new("militaryMandate", "Předání moci důstojníkům", 18, 2,
            "Civilní výbor přizve důstojníky k řízení země.",
            "Místní výbor odstoupí ve prospěch rady důstojníků pověřené převzetím úřadů.",
            "Předání správy zajistí radě část civilní podpory. Armáda se rozdělí v běžném poměru a místní jednotky nepřejdou automaticky na stranu rady.",
            "Při sporu o složení civilní vlády navrhl místní výbor předat řízení země skupině důstojníků.",
            "Důstojníci podmínili převzetí odpovědnosti přímou kontrolou ministerstev. Výbor přijal jejich požadavek.",
            "Civilní výbor po vyhlášení nezávislosti odstoupil a předal své pravomoci vojenské radě.") { InitialCapital = 30 },
        new("synod", "Sněm duchovních", 8, 3,
            "Duchovní autority se ujmou státní správy.",
            "Duchovní autority ustaví sněm, který rozhodne o spojení veřejné moci a státního náboženství.",
            "Rada se opře o vlastní instituce. Vyloučení světských skupin z vedení oslabí počáteční přijetí vlády.",
            "Představitelé náboženských obcí svolali sněm o budoucím uspořádání země.",
            "Delegáti odmítli rozdělit nejvyšší pravomoci mezi světskou a duchovní radu.",
            "Sněm vyhlásil nezávislost a pověřil duchovní radu dohledem nad úřady.") { InitialCapital = 25 },
        new("communities", "Pakt náboženských obcí", 18, 2,
            "Místní obce pověří duchovní radu dohledem nad vládou.",
            "Síť náboženských obcí se dohodne s místními správci na ústavní roli duchovní rady a státního náboženství.",
            "Spolupráce s místní správou usnadní předání úřadů. Ochrana obyvatel jiného vyznání zůstane předmětem sporu.",
            "Náboženské obce a místní správci zahájili jednání o společné správě služeb.",
            "Po námitkách světských spolků se delegáti shodli, že budou dál spolupracovat se stávajícími úředníky.",
            "Zástupci obcí vyhlásili samostatnost a svěřili nejvyšší dohled duchovní radě.") { InitialCapital = 33 },
    ];
}
