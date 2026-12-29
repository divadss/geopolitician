using System.Collections.Immutable;
using System.Text.Json.Serialization;
using WorldSim.Core;

namespace WorldSim.Simulation;

[JsonConverter(typeof(JsonStringEnumConverter<Power>))]
public enum Power { Excluded, Propose, Consent, Negotiate, Decide }

public sealed record ExecutivePowers(Power Taxes, Power Budget, Power Cabinet, Power Treaty, Power War,
    Power Constitution, Power Succession);

public sealed record FoundingRoute(string Id, string Name, int Percent, int Risk, string Summary, string Requirement,
    string Effect, string Opening, string Crisis, string Proclamation)
{
    public int InitialCapital { get; init; } = 30;
    public bool Seizure => Id is "coup" or "uprising" or "officers" or "emergency" or "congress" or "movement";
    public int Premium(int price) => StatePrices.Round(price * Percent / 100d);
    public bool Consensual => Id is "treaty" or "buyout" or "federation" or "decolonization" or "peace" or "mediation";
}

public sealed record GovernmentForm(string Id, string Name, string Role, ExecutiveModel Executive, HeadSelection Head,
    double Competition, double Liberties, double Checks, int HeadPower, string Crown, string Authority,
    string Limit, string Mandate, ExecutivePowers Powers)
{
    public double Distance(GovernmentForm current)
    {
        var difference = .4 * Math.Abs(Competition - current.Competition) + .224 * Math.Abs(Liberties - current.Liberties) +
            .176 * Math.Abs(Checks - current.Checks) + .2 * Math.Abs(HeadPower - current.HeadPower);
        var succession = Crown == current.Crown ? 0 : Crown.Length > 0 && current.Crown.Length > 0 ? .06 : .12;
        return difference + (100 - difference) * succession;
    }

    public int Premium(int price, GovernmentForm current) => this == current ? 0 :
        Math.Max(25, StatePrices.Round(.006 * price * Distance(current)));
}

public static partial class FoundingCatalog
{
    // Do not change the tariff in an outstanding confirmation. A changed
    // policy, parent or constitutional settlement requires a new quote.
    public const int Version = 3;

    public static DateOnly EffectiveOn(DateOnly confirmation)
    {
        if (confirmation.DayNumber > DateOnly.MaxValue.DayNumber - 8)
            throw new InvalidOperationException("V této hře už nezbývá čas na založení státu.");
        var first = confirmation.AddDays(8);
        var second = new DateOnly(first.Year, first.Month, 2);
        if (first <= second) return second;
        if (second is { Year: 9999, Month: 12 })
            throw new InvalidOperationException("V této hře už nezbývá čas na založení státu.");
        return second.AddMonths(1);
    }

    public static GovernmentForm Current(CountryDefinition country, InstitutionState institutions)
    {
        var rules = institutions.Government?.Charter ?? country.Charter ??
            throw new InvalidOperationException("Chybí ústavní uspořádání původní země.");
        return Describe(rules, institutions, RegimeState.Classification(country, institutions));
    }

    // Public profiles outlive the founding mandate. A deposed founder does
    // not determine the form of government in effect at a later checkpoint.
    public static GovernmentForm? GoverningForm(InstitutionState? institutions) =>
        institutions is { HasState: true, Government: { Charter: { } rules } current }
            ? Describe(rules, institutions, current.Level) : null;

    private static GovernmentForm Describe(ConstitutionalRules rules, InstitutionState institutions, string level)
    {
        var crown = rules.Crown switch
        {
            null => "",
            { Rotating: true } => "rotation",
            { Rule: SuccessionLaw.Elective } => "elective",
            { Rule: SuccessionLaw.FamilyCouncil } => "family",
            _ => "hereditary"
        };
        var id = rules.Executive switch
        {
            ExecutiveModel.Parliamentary when crown != "" => crown == "rotation" ? "rotating" : "parliamentCrown",
            _ when crown == "elective" => "elective",
            _ when crown == "family" => "councilCrown",
            _ when crown != "" => rules.HeadPower >= 85 ? "absolute" : "dualCrown",
            ExecutiveModel.Party => "party",
            ExecutiveModel.Council when rules.Head == HeadSelection.Officers => "junta",
            ExecutiveModel.Council when rules.Head == HeadSelection.ReligiousCouncil => "clerics",
            ExecutiveModel.Council or ExecutiveModel.Directory => "directory",
            ExecutiveModel.Dual => "dual",
            ExecutiveModel.AssemblyPresident => "assembly",
            ExecutiveModel.Presidential when level == RegimeState.Closed && rules.Head == HeadSelection.Appointment => "personal",
            ExecutiveModel.Presidential => level is RegimeState.Restricted or RegimeState.Closed ? "electoral" : "president",
            _ => "parliament"
        };
        var model = Forms.First(f => f.Id == id);
        var axes = institutions.Practice.Axes;
        return model with
        {
            Executive = rules.Executive,
            Head = rules.Head,
            HeadPower = rules.HeadPower,
            Crown = crown,
            Competition = axes.Competition,
            Liberties = axes.CivilLiberties,
            Checks = axes.ExecutiveChecks
        };
    }

    public static ImmutableArray<FoundingRoute> Routes { get; } =
    [
        new("vote", "Referendum", 0, 1,
            "Podpora voličů, nejisté uznání.",
            "V místním referendu podpořilo samostatnost alespoň 55 % hlasujících při účasti nejméně 50 % oprávněných voličů.",
            "Výsledek hlasování posílí důvěru v první vládu. Uznání hranic a další obchod s původním státem vyžadují zvláštní dohodu.",
            "Volební komise zveřejnila výsledky hlasování o samostatnosti.",
            "Po námitkách opozice komise znovu přepočítala hlasy v několika okrscích a potvrdila výsledek.",
            "Zástupci regionu vyhlásili samostatnost a požádali sousední země o uznání.") { InitialCapital = 45 },
        new("unilateral", "Jednostranné vyhlášení nezávislosti", 10, 3,
            "Vlastní správa bez souhlasu vlády.",
            "Regionální sněm schválil odtržení většinou všech členů a místní úřady přijaly jeho pokyny navzdory nesouhlasu ústřední vlády.",
            "Místní úřady převezmou výběr daní. Původní stát trvá na svém územním nároku a může omezit přeshraniční dopravu.",
            "Jednání o rozdělení daňových příjmů skončila odchodem vládní delegace.",
            "Ústřední vláda prohlásila usnesení o odtržení za neplatné, ale místní úřady se řídily pokyny sněmu.",
            "Sněm vyhlásil nezávislost a finanční úřady začaly odvádět daně do nové státní pokladny."),
        new("treaty", "Dohoda s vládou", 20, 0,
            "Uznané hranice a zajištěný tranzit.",
            "Obě strany schválily smlouvu o hranicích, rozdělení dluhu a vzájemném právu průjezdu.",
            "Původní stát uzná hranice a zachová průjezd pro zboží. Nová vláda převezme smluvený podíl dluhu a musí dodržet stejná pravidla tranzitu.",
            "Obě delegace předložily veřejnosti schválenou smlouvu o rozdělení státu.",
            "Spor o poslední splátku společného dluhu vyřešila kontrola účtů státní pokladny.",
            "V den účinnosti smlouvy předala původní vláda správu území a uznala nový stát."),
        new("federation", "Rozpad federace", 6, 1,
            "Vlastní úřady, konec společného rozpočtu.",
            "Region tvoří celý členský celek federace, jejíž členové už schválili zánik svazku a hranice nástupnických států.",
            "Nový stát využije stávající zemské úřady. Přijde o federální převody a musí zajistit služby dosud hrazené ze společného rozpočtu.",
            "Zástupci členských zemí zveřejnili harmonogram zániku federace.",
            "Po sporu o úhradu důchodů rozdělila společná komise seznam příjemců podle bydliště.",
            "Se zánikem federace převzaly zemské úřady pravomoci samostatného státu."),
        new("buyout", "Finanční vyrovnání", 25, 0,
            "Souhlas s odchodem za náhradu.",
            "Ústřední vláda přijala nabídku náhrady za převáděný majetek a region má ve veřejném rozpočtu prostředky na první splátku.",
            "Stát získá dohodnutý veřejný majetek i uznání hranic. První splátka sníží jeho hotovost a zbytek náhrady zatíží další rozpočty. Splátky se hradí ve státní měně.",
            "Vyjednavači dokončili soupis budov a zařízení, za které měl region zaplatit náhradu.",
            "Po námitce účetních odečetly obě strany ze sjednané ceny již uhrazené investice.",
            "Po přijetí první splátky původní vláda uznala nezávislost regionu a předala dohodnutý majetek."),
        new("decolonization", "Dekolonizace", 8, 1,
            "Předání správy závislého území.",
            "Region má status závislého území a jeho zastupitelstvo i spravující stát schválily ukončení závislosti.",
            "Místní správa převezme celní příjmy i zahraniční zastoupení. S odchodem vyslaných úředníků může chybět personál a dosavadní dotace skončí podle dohody.",
            "Spravující stát oznámil termín odchodu svých úředníků.",
            "Místní zastupitelstvo požádalo část odcházejících specialistů, aby ještě zaškolili své nástupce.",
            "Spravující stát ukončil svou správu a místní zástupci převzali odpovědnost za zahraniční vztahy nezávislé země."),
        new("mediation", "Mezinárodní mediace", 15, 1,
            "Neutrální dohled nad předáním.",
            "Obě strany přijaly návrh neutrálního prostředníka na osamostatnění regionu i mandát pozorovatelské mise.",
            "Pozorovatelé pomohou řešit hraniční incidenty. Po dobu mise musí obě strany umožnit kontroly a hlásit přesuny jednotek v dohodnutém pásmu.",
            "První pozorovatelé dorazili do regionu a převzali seznam míst určených ke kontrole.",
            "Když se obě strany přely o polohu hraničního přechodu, prostředník zajistil společné zaměření hranice.",
            "Představitelé obou stran podepsali předávací protokol a mise potvrdila vznik samostatného státu."),
        new("guarantee", "Záruka mocnosti", 35, 2,
            "Vnější ochrana za politické závazky.",
            "Třetí stát schválil obrannou záruku, má síly schopné dosáhnout regionu a místní správa přijala podmínky ochrany.",
            "Záruka může odradit původní stát od útoku. Dohoda zavazuje novou vládu ke konzultacím s garantem a případný střet může vtáhnout do války další země.",
            "Zahraniční vláda zveřejnila obrannou záruku pro vznikající stát.",
            "Ústřední vláda si předvolala velvyslance garanta a žádala stažení záruky.",
            "Po vyhlášení samostatnosti garant uznal nový stát a zahájil s ním bezpečnostní konzultace."),
        new("peace", "Mírová konference", 18, 2,
            "Samostatnost jako podmínka míru.",
            "V regionu platí příměří a všechny bojující strany podepsaly mírovou dohodu, která stanoví vznik samostatného státu a stažení vojsk.",
            "Nový stát získá uznání signatářů. Návrat uprchlíků a obnova služeb zatíží rozpočet, zatímco porušení příměří může obnovit boje.",
            "Účastníci mírové konference zveřejnili mapu dohodnutých hranic.",
            "Kvůli zpoždění odsunu jednotek svolala společná komise mimořádné jednání o bezpečném návratu civilistů.",
            "V den účinnosti mírové dohody převzal nový stát civilní správu území."),
        new("coup", "Vojenský převrat", 30, 4,
            "Část domácí posádky přejde na vaši stranu.",
            "V regionu slouží domácí pozemní posádka a alespoň jedna její přítomná jednotka je ochotná podpořit odtržení.",
            "K běžnému podílu na armádě se mohou přidat další místní jednotky se svou výzbrojí. Nová vláda musí platit jejich žold a čelí hrozbě vojenského zásahu.",
            "Spor o podřízenost místní posádky rozdělil její velení.",
            "Část jednotek odmítla rozkaz k odchodu z regionu a přihlásila se k místnímu vedení.",
            "Místní vedení vyhlásilo nezávislost a původní vláda požadovala návrat vojáků i výzbroje."),
        new("uprising", "Regionální povstání", 12, 4,
            "Místní odpor a nejednotné velení.",
            "Organizované povstání už ovládá správní centrum regionu a místní zastupitelé podpořili vznik samostatného státu.",
            "Část povstalců může vstoupit do bezpečnostních složek. Sjednocení velení a odzbrojení zbývajících skupin vyžádá čas i peníze a původní stát může obnovit boje.",
            "Místní zastupitelé zahájili s vedením povstání jednání o předání civilní správy.",
            "Některé povstalecké skupiny odmítly uznat společné velení a žádaly další jednání.",
            "Zástupci regionu vyhlásili samostatnost a zahájili registraci bojovníků ochotných vstoupit do státních služeb."),
        new("collapse", "Rozpad centrální moci", 4, 3,
            "Samostatnost při výpadku státní správy.",
            "Ústřední vláda v regionu nejméně dva měsíce nevyplatila mzdy zaměstnancům veřejných služeb a místní správa už převzala výběr daní.",
            "Region rozhoduje o místních příjmech, ale začíná s nedoplatky na mzdách a narušenými službami. Obnovená ústřední vláda může požadovat návrat území.",
            "Po dalším výpadku výplat se zástupci obcí sešli nad společným nouzovým rozpočtem.",
            "Zaměstnanci veřejných služeb pohrozili stávkou a místní správa jim předložila plán úhrady dlužných mezd.",
            "Obce pověřily dosavadní regionální správu řízením nového státu a převodem závazků do jeho rozpočtu."),
        .. LocalInitiatives()
    ];

    public static ImmutableArray<GovernmentForm> Forms { get; } =
    [
        new("parliament", "Parlamentní republika", "Premiér", ExecutiveModel.Parliamentary, HeadSelection.Parliament,
            86, 86, 86, 10, "", "Určujete program kabinetu a vyjednáváte podporu pro zákony.",
            "Vládu drží u moci důvěra sněmovny. Spory uvnitř koalice mohou zablokovat rozpočet.",
            "Většina poslanců může vládu odvolat. Po volbách můžete znovu jednat o koalici.",
            new(Power.Propose, Power.Propose, Power.Propose, Power.Negotiate, Power.Consent, Power.Propose, Power.Excluded)),
        new("president", "Prezidentská republika", "Prezident", ExecutiveModel.Presidential, HeadSelection.Popular,
            84, 83, 75, 75, "", "Jmenujete kabinet a řídíte exekutivu i obrannou politiku.",
            "Vlastní mandát nezaručuje podporu zákonodárců pro nový rozpočet.",
            "Voliči rozhodují v pevně stanoveném termínu. Odvolání během mandátu vyžaduje ústavní postup.",
            new(Power.Propose, Power.Consent, Power.Decide, Power.Negotiate, Power.Consent, Power.Propose, Power.Excluded)),
        new("dual", "Poloprezidentská republika", "Premiér", ExecutiveModel.Dual, HeadSelection.Popular,
            81, 80, 74, 50, "", "Vedete kabinet a domácí politiku. Prezident má vlastní volební mandát.",
            "Obranu a zahraniční vztahy sdílíte s prezidentem, který může pocházet z opozičního tábora.",
            "Potřebujete důvěru sněmovny. Prezident se podílí na jmenování příští vlády.",
            new(Power.Propose, Power.Consent, Power.Consent, Power.Negotiate, Power.Consent, Power.Propose, Power.Excluded)),
        new("assembly", "Republika s prezidentem voleným sněmem", "Výkonný prezident", ExecutiveModel.AssemblyPresident, HeadSelection.Parliament,
            74, 72, 65, 58, "", "Spojujete vedení vlády s úřadem hlavy státu. Sněm vám svěřil výkonnou moc.",
            "Poslanci mohou během mandátu zvolit jiného prezidenta.",
            "Nový sněm po volbách znovu vybírá prezidenta. Ztratíte-li většinu, ohrozíte oba úřady současně.",
            new(Power.Propose, Power.Consent, Power.Decide, Power.Negotiate, Power.Consent, Power.Propose, Power.Excluded)),
        new("directory", "Kolektivní republika", "Předseda výkonné rady", ExecutiveModel.Directory, HeadSelection.Collective,
            88, 90, 90, 12, "", "Svoláváte radu a předkládáte návrhy. Při hlasování máte jeden hlas.",
            "Ostatní členové vás mohou přehlasovat. Zásadní reformu mohou občané napadnout referendem.",
            "Předsednictví se střídá po roce. Po rotaci zůstáváte řadovým členem rady do konce vlastního mandátu.",
            new(Power.Propose, Power.Consent, Power.Excluded, Power.Negotiate, Power.Consent, Power.Propose, Power.Excluded)),
        new("parliamentCrown", "Parlamentní monarchie", "Premiér", ExecutiveModel.Parliamentary, HeadSelection.Hereditary,
            86, 88, 87, 6, "hereditary", "Vedete vládu opřenou o parlament. Dědičný panovník zastupuje stát při ceremoniích.",
            "Panovník jedná na doporučení kabinetu. O vašich zákonech rozhodují poslanci.",
            "O premiérovi rozhoduje většina ve sněmovně. Trůn přechází na dědice nezávisle na volbách.",
            new(Power.Propose, Power.Consent, Power.Propose, Power.Negotiate, Power.Consent, Power.Propose, Power.Excluded)),
        new("dualCrown", "Dualistická monarchie", "Vládnoucí panovník", ExecutiveModel.Royal, HeadSelection.Hereditary,
            54, 56, 48, 64, "hereditary", "Jmenujete premiéra, vedete diplomacii a můžete vetovat zákony.",
            "Se sněmem se dělíte o moc. Bez schválení nových příjmů může kabinet narazit na prázdnou pokladnu.",
            "Koruna se dědí. Ústavní krize může skončit omezením panovnických výsad nebo abdikací.",
            new(Power.Consent, Power.Consent, Power.Decide, Power.Decide, Power.Consent, Power.Consent, Power.Excluded)),
        new("absolute", "Absolutní monarchie", "Absolutní panovník", ExecutiveModel.Royal, HeadSelection.Hereditary,
            12, 16, 10, 96, "hereditary", "Vydáváte dekrety, vybíráte ministry a velíte armádě.",
            "Bez podpory dvora, správců a armády se i právně platný rozkaz může minout účinkem.",
            "Vládnete do abdikace, sesazení nebo smrti. Trůn přechází uvnitř dynastie, nikoli na účet hráče.",
            new(Power.Decide, Power.Decide, Power.Decide, Power.Decide, Power.Decide, Power.Decide, Power.Decide)),
        new("elective", "Volební monarchie", "Volený panovník", ExecutiveModel.Royal, HeadSelection.RoyalElection,
            32, 44, 41, 71, "elective", "Doživotní mandát získáte volbou kolegia. Jmenujete ministry a řídíte zahraniční politiku.",
            "Závazky přijaté při volbě chrání privilegia volitelů. Mohou odmítnout mimořádné výdaje.",
            "Po uvolnění trůnu vybírají volitelé nového panovníka. Potomek může kandidovat bez přednostního práva.",
            new(Power.Consent, Power.Consent, Power.Decide, Power.Decide, Power.Consent, Power.Consent, Power.Excluded)),
        new("councilCrown", "Dynastická monarchie s rodovou radou", "Panovník zvolený rodem", ExecutiveModel.Royal, HeadSelection.RoyalElection,
            18, 24, 29, 79, "family", "Řídíte vládu a vydáváte nařízení. O nástupnictví a nejvyšších funkcích spolurozhoduje rodová rada.",
            "Vlivné větve rodu mohou vetovat obsazení klíčových úřadů nebo podpořit soupeře.",
            "Rada vybírá vládce z členů dynastie a může vynutit předání moci.",
            new(Power.Decide, Power.Decide, Power.Consent, Power.Decide, Power.Consent, Power.Consent, Power.Propose)),
        new("rotating", "Federální monarchie s rotací koruny", "Federální premiér", ExecutiveModel.Parliamentary, HeadSelection.RoyalElection,
            69, 69, 67, 7, "rotation", "Vedete společnou vládu. Zemští panovníci se po pěti letech střídají v čele federace.",
            "Společné daně a změny dělby příjmů podléhají souhlasu zemí. Model vyžaduje více členských zemí.",
            "Váš mandát závisí na sněmovně. Samotné střídání koruny vládu neodvolává.",
            new(Power.Propose, Power.Consent, Power.Propose, Power.Negotiate, Power.Consent, Power.Consent, Power.Excluded)),
        new("electoral", "Volební autokracie", "Prezident", ExecutiveModel.Presidential, HeadSelection.Popular,
            39, 39, 39, 72, "", "Ovládáte kabinet a bezpečnostní politiku. S vládní stranou snáze prosadíte rozpočet.",
            "Rozkol elity může oslabit parlamentní většinu a opozice může využít volby.",
            "Volební kalendář trvá. Můžete ztratit podporu rozhodujících spojenců.",
            new(Power.Propose, Power.Decide, Power.Decide, Power.Negotiate, Power.Consent, Power.Consent, Power.Propose)),
        new("party", "Stát jedné strany", "Generální tajemník", ExecutiveModel.Party, HeadSelection.PartyCongress,
            13, 22, 24, 49, "", "Udáváte stranickou linii, sestavujete vedení a rozdělujete priority mezi resorty.",
            "Politbyro může odmítnout návrh nebo se spojit proti vám. Rozhodující jsou vztahy mezi frakcemi.",
            "Sjezd nebo ústřední výbor může vyměnit vedení strany i mimo běžný mandát.",
            new(Power.Consent, Power.Decide, Power.Propose, Power.Decide, Power.Consent, Power.Propose, Power.Propose)),
        new("junta", "Vojenská junta", "Předseda vojenské rady", ExecutiveModel.Council, HeadSelection.Officers,
            12, 15, 19, 64, "", "Řídíte štáb a předkládáte rozkazy vojenské radě. Máte přímý vliv na operační velení.",
            "Rozhodující hlasy drží i velitelé ostatních složek. Nesouhlas může vést k dalšímu převratu.",
            "Rada důstojníků vás může odvolat nebo rozhodnout o návratu k civilní vládě.",
            new(Power.Consent, Power.Decide, Power.Consent, Power.Negotiate, Power.Consent, Power.Consent, Power.Excluded)),
        new("personal", "Osobní diktatura", "Diktátor", ExecutiveModel.Presidential, HeadSelection.Appointment,
            16, 16, 16, 90, "", "Přímo určujete daně, investice, obsazení úřadů, diplomacii i vojenské cíle.",
            "Rozpočet, loajalita a schopnost úřadů omezují provedení rozkazů. Hrozí převrat.",
            "O mandátu se pravidelně nehlasuje. Vaše vláda končí sesazením, rezignací nebo smrtí.",
            new(Power.Decide, Power.Decide, Power.Decide, Power.Decide, Power.Decide, Power.Decide, Power.Decide)),
        new("clerics", "Teokracie s duchovní radou", "Předseda duchovní rady", ExecutiveModel.Council, HeadSelection.ReligiousCouncil,
            23, 25, 32, 63, "", "Vedete radu a dohlížíte na vládu. Můžete vrátit zákon k přezkoumání.",
            "Také vy podléháte závaznému výkladu rady. Zásadní změny musí schválit její členové.",
            "Mandát uděluje kolegium. Při ztrátě jeho důvěry může zvolit nového předsedu.",
            new(Power.Propose, Power.Consent, Power.Consent, Power.Negotiate, Power.Consent, Power.Consent, Power.Excluded))
    ];
}
