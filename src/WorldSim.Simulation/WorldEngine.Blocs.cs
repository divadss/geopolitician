using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // Keep historical rosters intact. Regional economic treaties have a separate living membership.
    internal ImmutableArray<EconomicBloc> ReviewBlocs(WorldState previous, WorldState world, ImmutableArray<WorldEvent>.Builder events)
    {
        if (previous.Blocs is { } current && world.Date.Month != 1) return current.All(b => OrganizationPolicy.Active(b.Id)) ? current : [.. current.Where(b => OrganizationPolicy.Active(b.Id))];
        var states = world.Countries.ToDictionary(c => c.Id);
        var result = ImmutableArray.CreateBuilder<EconomicBloc>();
        foreach (var treaty in _scenario.History?.Organizations ?? [])
        {
            if (treaty.Id is not ("EU" or "EFTA" or "MERCOSUR" or "ASEAN" or "GCC")) continue;
            if (treaty.Id == "EU" && world.Europe is { } europe)
            {
                result.Add(europe.Bloc());
                continue;
            }
            var old = previous.Blocs?.FirstOrDefault(b => b.Id == treaty.Id) ??
                new EconomicBloc(treaty.Id, [.. treaty.Members.Where(states.ContainsKey)], [], 70, 0, null);
            if (old.Dissolved != null || world.Date.Month != 1 || world.Date == _scenario.Start)
            {
                result.Add(old);
                continue;
            }
            var strains = old.Members.Select(id =>
            {
                var country = states[id];
                var broken = country.Society?.Relations.Where(r => old.Members.Contains(r.Partner)).Sum(r => r.Breaches) ?? 0;
                var disputes = country.EconomyReport?.Customs?.Disputes.Count(t =>
                    old.Members.Contains(t.Respondent) && old.Members.Contains(t.Initiator)) ?? 0;
                var opposition = 1 - (country.Institutions?.Practice.Axes.InternationalOpenness ?? 50) / 100;
                var stress = country.EconomyReport?.Funding?.Stress ?? 0;
                var strain = .32 * opposition + .19 * stress + .14 * (1 - (country.Progress?.Reputation ?? 50) / 100)
                    + .18 * Math.Min(2, broken) + .25 * Math.Min(2, disputes);
                return (Id: id, Value: Math.Clamp(strain, 0, 1));
            }).ToArray();
            if (strains.Length == 0) continue;
            var cohesion = .7 * old.Cohesion + .3 * (100 - 100 * strains.Average(s => s.Value));
            var years = cohesion < 42 ? old.FractureYears + 1 : 0;
            var leaving = strains.Where(s => s.Value > .56 && RandomEventCalendar.Sample(_scenario.EventSeed, world.Date,
                "withdraw-" + treaty.Id, s.Id) < (s.Value - .56) * (1 - cohesion / 100)).Select(s => s.Id).ToArray();
            var members = old.Members.Except(leaving).ToImmutableArray();
            var dissolved = members.Length < 3 || years >= 3 || members.Length * 2 < treaty.Members.Length;
            foreach (var id in leaving) Publish(id, "Member withdraws", "The government left after sustained policy disagreements.");
            if (dissolved) Publish(old.Members[0], "Economic bloc dissolved", "Membership or cohesion fell below the level needed to continue.");
            result.Add(new(treaty.Id, dissolved ? [] : members,
                [.. old.Former, .. (dissolved ? old.Members : leaving.AsEnumerable())], cohesion, years, dissolved ? world.Date : null));

            void Publish(string id, string title, string reason) =>
                events.Add(new($"{world.Date:yyyyMMdd}/bloc/{treaty.Id}/{id}/{title}", "bloc_change", world.Date, id, null,
                    title, treaty.Id + " · " + reason, null));
        }
        return result.ToImmutable();
    }
}
