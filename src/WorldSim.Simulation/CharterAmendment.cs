using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CharterAmendment
{
    internal static (double Market, double Redistribution) Economy(string choice) => choice switch
    {
        "market" => (89, 28),
        "social" => (70, 76),
        "state" => (34, 50),
        "planned" => (10, 85),
        _ => (55, 50)
    };

    internal static ImmutableArray<string> Options(CountryState country, DateOnly on)
    {
        string[] amendments = ["regional", "proportional", "market", "social", "planned"];
        return [.. amendments.Where(id => Available(country, id, on))];
    }

    internal static bool Available(CountryState country, string option, DateOnly on)
    {
        if (country.Institutions is not { Government: { } government } state) return false;
        var axes = state.Laws.Axes;
        switch (option)
        {
            case "regional":
                return axes.Decentralization < 76 || government.Charter?.Structure == StateStructure.Unitary;
            case "proportional":
                if (!government.PermitsElections(country) ||
                    (government.NewConstitution ? government.Elections == null : country.ElectionCycle == null)) return false;
                var current = state.Statutes?.Ballot ?? government.Elections?.Ballot;
                var system = country.Politics?.System;
                // A vote must change the rules, never retroactively rerun the election.
                return current?.EffectiveFrom > on || (current?.Method ?? system?.Method) != "Sainte-Laguë" ||
                    (current?.Threshold ?? system?.Threshold) != 2 || current?.Districts > 0 || current?.Allocation != null;
            case "market" or "social" or "planned":
                var (market, transfer) = Economy(option);
                return axes.MarketCoordination != market || axes.Redistribution != transfer;
            default:
                return false;
        }
    }

    // Only the affected articles change. Keep the existing assembly, electoral
    // calendar, unrelated laws and actual institutional practice intact.
    internal static CountryState Enact(CountryState country, ConstitutionalRules rules, string option, DateOnly date)
    {
        var state = country.Institutions!;
        var government = state.Government! with { LastConvention = date };
        var laws = state.Laws;
        var statutes = state.Statutes;
        var life = country.Politics;
        if (option == "proportional")
        {
            static ElectoralAct Proportional(ElectoralAct act) => act with
            {
                Method = "Sainte-Laguë",
                Threshold = 2,
                Districts = 0,
                Allocation = null
            };
            // Ordinary elections are governed by the statute. A newly
            // constituted state additionally keeps a charter settlement.
            var elections = government.Elections;
            var basis = statutes?.Ballot ?? elections?.Ballot ?? life?.System.Act ?? new();
            var act = Proportional(basis) with { EffectiveFrom = date };
            statutes = (statutes ?? new()) with
            {
                Ballot = act,
                PendingBallot = statutes?.PendingBallot is { } pending ? Proportional(pending) : null
            };
            if (elections != null)
                government = government with { Elections = elections with { Ballot = Proportional(elections.Ballot) with { EffectiveFrom = date } } };
            if (life != null) life = life with { System = PoliticalBallots.Apply(life.System, act, date) };
        }
        else if (option == "regional")
        {
            government = government with { Charter = rules };
            laws = laws with { Axes = laws.Axes with { Decentralization = Math.Max(76, laws.Axes.Decentralization) } };
        }
        else
        {
            var (market, transfer) = Economy(option);
            laws = laws with { Axes = laws.Axes with { MarketCoordination = market, Redistribution = transfer } };
        }
        return country with
        {
            Institutions = state with { Government = government, Laws = laws, Statutes = statutes },
            Politics = life
        };
    }
}
