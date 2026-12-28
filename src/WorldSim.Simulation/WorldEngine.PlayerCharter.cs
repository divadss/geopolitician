using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private static CountryState EnactCharter(CountryState country, PlayerState state, DateOnly on)
    {
        var charter = state.Charter;
        var rules = state.SignedRules!;
        var rights = rules.Rights!;
        var previous = country.Institutions!;
        var interim = previous.Government!;
        var axes = previous.Laws.Axes with
        {
            Competition = rights.Competition,
            CivilLiberties = rights.Liberties,
            ExecutiveChecks = rights.Checks,
            CivilianControl = state.Form == "junta" ? 14 : Math.Clamp(25 + .8 * rights.Checks, 18, 94),
            DirectParticipation = charter.Ballots switch { "binding" => 80, "consultative" => 40, _ => 5 },
            Decentralization = charter.Autonomy switch { "central" => 16, "regional" => 76, _ => 44 },
            Secularity = charter.Religion == "established" ? 24 : 79,
            InternationalOpenness = charter.Alignment switch { "integration" => 84, "neutral" => 55, _ => 67 },
            MarketCoordination = charter.Economy switch
            {
                "market" => 89,
                "social" => 70,
                "state" => 34,
                "planned" => 10,
                _ => 55
            },
            Redistribution = charter.Economy switch
            {
                "market" => 28,
                "social" => 76,
                "planned" => 85,
                _ => 50
            }
        };
        var classIndex = RegimeState.Index(axes);
        var level = classIndex switch
        {
            >= 75 => RegimeState.Liberal,
            >= 50 => RegimeState.Electoral,
            >= 25 => RegimeState.Restricted,
            _ => RegimeState.Closed
        };
        var authority = state.Form switch
        {
            "junta" => RegimeState.Junta,
            "party" => "Single-party state",
            "personal" => "Personalist rule",
            "clerics" => "Theocracy",
            "absolute" => "Absolute monarchy",
            _ when rules.Crown != null => "Constitutional monarchy",
            _ => level
        };
        var parliament = charter.Chambers > 0 && state.Form is not ("party" or "absolute" or "personal" or "junta" or "clerics" or "councilCrown");
        var size = Math.Clamp((int)Math.Round(Math.Cbrt(country.Development!.Observation.Population)), 15, 500);
        var elections = !parliament ? null : new ElectionSettlement(charter.Years, charter.Years, charter.Terms,
            new("D’Hondt", size, 3, Upper: charter.Chambers == 2 ? Math.Clamp(size / 3, 5, 30) : 0));
        var laws = previous.Laws with { Axes = axes };
        // Proclamation changes public law immediately. It does not transfer
        // ownership of a private plant or create an administrative apparatus.
        var practice = previous.Practice with
        {
            Axes = axes with
            {
                MarketCoordination = previous.Practice.Axes.MarketCoordination,
                Redistribution = previous.Practice.Axes.Redistribution
            }
        };
        var government = interim with
        {
            Charter = rules,
            Crown = rules.Crown == null ? null : CrownCalendar.Opening(rules.Crown, on),
            Level = level,
            Authority = authority,
            Form = rules.Form,
            System = rules.System,
            Since = on,
            Elections = elections,
            UnlimitedTerms = charter.Terms == 0,
            PartyTerms = parliament ? 0 : 1,
            NewConstitution = true,
            LastConvention = on,
            Cooldown = 6,
            History = [.. interim.History, new(on, "Constitution adopted", level, rules.Form, authority)]
        };
        var statutes = (previous.Statutes ?? new()) with
        {
            Referenda = charter.Ballots == "binding",
            Council = rules.Executive is ExecutiveModel.Council or ExecutiveModel.Directory,
            Rotation = state.Form == "rotating",
            RoyalInitiative = rules.Executive == ExecutiveModel.Royal,
            Ballot = elections?.Ballot,
            Proposal = null,
            PendingBallot = null,
            Introduced = null
        };
        return country with
        {
            Institutions = previous with { Laws = laws, Practice = practice, Government = government, Statutes = statutes },
            NextElection = parliament && on <= DateOnly.MaxValue.AddMonths(-6) ? on.AddMonths(6) : DateOnly.MaxValue,
            ElectionCycle = elections != null ? new(on, charter.Years) : null,
            NationalOffice = new(null, on, authority)
        };
    }
}
