using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Server;

internal static class DiplomaticViews
{
    // Use the requester’s file for both signatories. Never fall back to another
    // country's file when an observation, mandate or delivery is missing.
    private static IEnumerable<object> Agenda(WorldState world, string country, bool confidential)
    {
        foreach (var owner in world.Countries)
        {
            foreach (var file in owner.Society?.Office?.Agenda ?? [])
            {
                if (owner.Id != country && file.Partner != country || file.Opened > world.Date ||
                    file.Updated > world.Date || file.Confidential != confidential) continue;
                var terms = file.Terms;
                if (terms?.SignedOn > world.Date || terms?.SettledOn > world.Date || terms?.PreviousOffer?.On > world.Date ||
                    terms?.DisclosedOn > world.Date || terms?.ReviewedOn > world.Date || terms?.AmendedOn > world.Date) continue;
                yield return new
                {
                    Partner = country == owner.Id ? file.Partner : owner.Id,
                    Requested = country == owner.Id,
                    file.Topic,
                    file.Stage,
                    file.Offer,
                    file.Round,
                    file.Opened,
                    file.Updated,
                    file.Reason,
                    file.EventId,
                    file.Terms
                };
            }
        }
    }

    private static IEnumerable<DiplomaticMemory> Visible(Society society, DateOnly date)
    {
        foreach (var memory in society.Relations)
        {
            if (memory.LastContact > date) continue;
            if (memory.Experiences is not { } items || items.All(e => !e.Confidential && e.On <= date))
            {
                yield return memory;
                continue;
            }
            var shown = items.Where(e => !e.Confidential && e.On <= date).ToArray();
            if (shown.Length == 0) continue;
            yield return memory with
            {
                Experiences = [.. shown],
                LastContact = shown.Max(e => e.On),
                Trust = Math.Clamp((memory.Baseline ?? 50) + shown.Sum(e => e.Effect(date)), 0, 100)
            };
        }
    }

    internal static IEnumerable<object> Summary(Society society, DateOnly date) =>
        Visible(society, date).Select(m => new { m.Partner, m.Trust, m.Honoured, m.Breaches, m.LastContact });

    private static object Contact(DiplomaticMemory memory, DateOnly date) => new
    {
        memory.Partner,
        memory.Trust,
        memory.Honoured,
        memory.Breaches,
        memory.LastContact,
        Experiences = (memory.Experiences ?? []).Where(e => e.On <= date).Select(e => new
        {
            e.On,
            e.Kind,
            e.Topic,
            e.Confidential,
            e.EventId,
            Effect = Math.Round(e.Effect(date), 2)
        })
    };

    internal static object? Office(WorldState world, string id)
    {
        var society = world.Countries.FirstOrDefault(c => c.Id == id)?.Society;
        if (society?.Office is not { } office || society.Published > world.Date) return null;
        return new
        {
            society.Published,
            office.Reliability,
            office.Honoured,
            office.Reneged,
            ReviewedOn = office.ReviewedOn <= world.Date ? office.ReviewedOn : null,
            Guarantees = Guarantees(world, id),
            Agenda = Agenda(world, id, false),
            Contacts = Visible(society, world.Date).Select(m => Contact(m, world.Date))
        };
    }

    private static IEnumerable<object> Guarantees(WorldState world, string id)
    {
        foreach (var pledge in world.Security?.WarRelations?.Assurances ?? [])
        {
            if (pledge.Sponsor != id && pledge.Protected != id || pledge.From > world.Date ||
                pledge.Until < world.Date) continue;
            var sponsor = world.Countries.FirstOrDefault(c => c.Id == pledge.Sponsor);
            var client = world.Countries.FirstOrDefault(c => c.Id == pledge.Protected);
            if (sponsor?.Institutions?.HasState != true || client?.Institutions?.HasState != true) continue;
            // Estimate only the public record. A private disagreement cannot
            // be reverse-engineered from the public guarantee score.
            var standing = sponsor.Society is { } society && society.Published <= world.Date
                ? society.Office?.Reliability ?? 50 : 50;
            var trust = client.Society is { } host && host.Published <= world.Date
                ? Visible(host, world.Date).FirstOrDefault(m => m.Partner == pledge.Sponsor)?.Trust ?? 50 : 50;
            yield return new
            {
                pledge.Sponsor,
                pledge.Protected,
                pledge.Against,
                pledge.From,
                pledge.Until,
                pledge.Credibility,
                PublicCredibility = ForeignOffice.Guarantee(pledge.Credibility, standing, trust)
            };
        }
    }

    internal static object Perspective(RunState run, CountryState government)
    {
        var world = run.World;
        var date = world.Date;
        var id = government.Id;
        var service = world.PlayerStates?.Protected(id) == true ? null :
            world.Security?.Intelligence?.FirstOrDefault(s => s.CountryId == id);
        var active = government.Institutions?.HasState != false && service is { Quality: > 0 } && service.ReviewedOn <= date;
        var reports = active ? service!.Assessments ?? [] : [];
        return new
        {
            date,
            run.BranchId,
            world.Revision,
            CountryId = id,
            Quality = active ? service!.Quality : 0,
            ReviewedOn = active ? service!.ReviewedOn : (DateOnly?)null,
            Assessments = reports.Where(r => r.Subject != id && r.ConfidenceAt(date) > 0 &&
                !(r.SharedOn > date)).Select(r => new
                {
                    r.Subject,
                    r.On,
                    Confidence = r.ConfidenceAt(date),
                    Margin = Math.Round(r.Margin(date), 3),
                    r.Personnel,
                    r.Readiness,
                    r.Stability,
                    r.Signal,
                    r.SharedBy,
                    r.Conflicting,
                    r.AlternatePersonnel,
                    r.AlternateReadiness,
                    r.AlternateStability
                }),
            // Only the two participants see an undisclosed file. An issuer
            // knows its own bluff, its counterpart sees only its assessment.
            Confidential = Agenda(world, id, true),
            Initiatives = (government.Society?.Office?.Agenda ?? [])
                .Where(f => f.Opened <= date && f.Updated <= date && f.Review != null && !(f.Review.ObservedOn > f.Opened))
                .Select(f => new { f.Partner, f.Topic, f.Opened, f.Review }),
            Contacts = (government.Society?.Relations ?? []).Where(m => m.LastContact <= date &&
                m.Experiences?.Any(e => e.Confidential && e.On <= date) == true).Select(m => Contact(m, date)),
            Claims = (world.Security?.Disputes ?? []).Select(d => d.Politics?.Demand)
                .OfType<DiplomaticDemand>().Where(d => d.Issuer == id && d.Bluff && d.Status == "Pending")
                .Select(d => new { d.Target, d.Request })
        };
    }

    // This projection is requested explicitly when leaving the cabinet view.
    // It never rides along with a service's reports.
    internal static object Comparison(RunState run)
    {
        var world = run.World;
        var forces = (world.Security?.Defense ?? []).ToDictionary(d => d.CountryId);
        return new
        {
            world.Date,
            run.BranchId,
            world.Revision,
            Countries = world.Countries.Where(c => c.Institutions?.HasState != false).Select(c =>
            {
                var force = forces.GetValueOrDefault(c.Id);
                return new
                {
                    Subject = c.Id,
                    Personnel = force?.ActivePersonnel,
                    Readiness = force == null ? null : (int?)Math.Round(force.Readiness),
                    Stability = EconomicStability.Score(c)
                };
            })
        };
    }
}
