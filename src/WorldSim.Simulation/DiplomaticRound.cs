using System.Collections.Immutable;
using WorldSim.Core;
using Route = WorldSim.Simulation.DiplomaticFlows.Route;

namespace WorldSim.Simulation;

// Resolve each file once, with both delegations reading the same opening
// information. Apply the political effects only after all governments have met.
internal sealed partial class DiplomaticRound
{
    private readonly Scenario scenario;
    private readonly WorldState world;
    private readonly DateOnly date;
    private readonly CooperationClimate climate;
    private readonly ImmutableArray<WorldEvent>.Builder events;
    private readonly DiplomaticFlows flows;
    private readonly Dictionary<string, Desk> desks;
    private readonly ILookup<string, Route> candidates;
    private readonly Dictionary<string, string> chairs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CooperationForum> forums;
    private readonly HashSet<(string Buyer, string Supplier, string Topic)> open = [];
    private readonly HashSet<(string, string)> technology = [];
    private readonly Dictionary<(string Buyer, string Partner), double> opinion = [];

    internal sealed class Desk
    {
        internal readonly CountryState Country;
        internal readonly List<Negotiation> Agenda = [];
        internal readonly List<DiplomaticHistory.Entry> Notes = [];
        internal readonly string Cabinet, Regime;
        internal readonly bool CabinetChanged, RegimeChanged;
        internal readonly int Capacity;
        internal int Inbound;
        internal double Standing, Reliability;
        internal int Kept, Broken;

        internal Desk(CountryState country)
        {
            Country = country;
            var office = country.Society?.Office;
            var order = country.Institutions?.Government;
            // The first political accounts are published after the first
            // diplomatic close. Learning the cabinet's identity is not a coup.
            var term = country.GovernmentTerm.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Cabinet = country.Politics == null ? term :
                FormattableString.Invariant($"{term}/{country.Politics.Term}/{PoliticalMonth.IncumbentId(country)}");
            Regime = order == null ? "" : $"{order.Level}/{order.Form}/{order.System}/{order.Authority}";
            CabinetChanged = office != null && office.Cabinet != term && office.Cabinet != Cabinet;
            RegimeChanged = office is { Regime.Length: > 0 } && Regime.Length > 0 && Regime != office.Regime;
            // Small administrations can run two files concurrently. Extra
            // capacity scales with institutions, not the identity of the state.
            Capacity = 2 + (int)Math.Clamp((country.Society?.Administration ?? 50) / 34, 0, 2);
            Reliability = 50 + ((office?.Reliability ?? 50) - 50) * .994;
            Kept = office?.Honoured ?? 0;
            Broken = office?.Reneged ?? 0;
        }

        internal bool Available => Country is { Institutions.HasState: true, Development: not null, EconomyReport: not null };
        internal bool Changed => CabinetChanged || RegimeChanged;

        internal void Record(double value, bool? kept = null)
        {
            // Cap the political effect of simultaneous votes or related deliveries.
            Standing += value;
            // Rebuilding credibility is slow near the top. A large exporter
            // cannot erase a betrayal in a single busy month.
            var start = Country.Society?.Office?.Reliability ?? 50;
            Reliability += 1.5 * value * (value > 0 ? Math.Clamp((100 - start) / 50, 0, 1) : 1);
            if (kept == true) Kept++;
            if (kept == false) Broken++;
        }

        internal ForeignOffice Close(DateOnly date)
        {
            var old = Country.Society?.Office;
            var start = old?.Reliability ?? 50;
            var reliability = Math.Clamp(Reliability, Math.Max(0, start - 24), Math.Min(100, start + 12));
            return new([.. Agenda], Cabinet, Regime, Changed ? date : old?.ReviewedOn, reliability, Kept, Broken,
                Math.Clamp(Standing, -12, 6));
        }

        internal Negotiation? Summary()
        {
            // Never disclose a private proposal through journal or forum counts.
            var latest = Agenda.Where(n => !n.Confidential).OrderByDescending(n => n.Updated)
                .ThenByDescending(n => n.Stage == "In force").ThenByDescending(n => n.Round).FirstOrDefault();
            return latest == null ? null : latest with { Terms = null, Review = null };
        }
    }

    internal DiplomaticRound(Scenario scenario, WorldState world, CooperationClimate climate, DiplomaticFlows flows,
        ImmutableArray<CooperationForum> forums, ImmutableArray<WorldEvent>.Builder events)
    {
        this.scenario = scenario;
        this.world = world;
        this.climate = climate;
        this.flows = flows;
        this.events = events;
        this.forums = forums.ToDictionary(f => f.Focus);
        date = world.Date;
        desks = world.Countries.ToDictionary(c => c.Id, c => new Desk(c), StringComparer.Ordinal);
        candidates = flows.Candidates();
        foreach (var union in world.Constitution?.Federations ?? [])
            foreach (var member in union.Members) chairs[member] = union.Chair;
    }

    internal Desk For(string country) => desks[country];
    private string Chair(string id) => chairs.GetValueOrDefault(id, id);
    private double Draw(string key, string purpose) => RandomEventCalendar.Sample(scenario.EventSeed, date, key, purpose);

    internal void Resolve()
    {
        HearCouncils();
        ReviewCoalitions();
        foreach (var notice in world.Events)
            if (notice.Type is "claim_challenged" or "hybrid_exposed" && notice.PartnerCountryId is { } issuer &&
                desks.TryGetValue(issuer, out var responsible)) responsible.Record(-2);
        // Keep legacy files live. Their first measured instalment begins
        // after migration, with no invented delivery history.
        foreach (var desk in desks.Values)
        {
            var society = desk.Country.Society;
            var records = society?.Office?.Agenda ?? (society?.Talks is { } one ? [one] : ImmutableArray<Negotiation>.Empty);
            foreach (var item in records)
            {
                if (!item.Active)
                {
                    if (item.Updated.AddMonths(6) > date) desk.Agenda.Add(item);
                    continue;
                }
                if (!desks.TryGetValue(item.Partner, out var partner) || desk == partner) continue;
                var file = Advance(desk, partner, item);
                desk.Agenda.Add(file);
                if (file.Active) Register(desk, partner, file.Topic);
            }
        }

        // Stagger openings and rank applicants independently of iteration order.
        var requests = new List<(Desk Desk, Route Route, double Rank)>();
        foreach (var desk in desks.Values)
            if (Consider(desk) is { } request)
                requests.Add((desk, request.Route, request.Rank));
        foreach (var (desk, route, _) in requests.OrderByDescending(x => x.Rank)
            .ThenBy(x => x.Desk.Country.Id, StringComparer.Ordinal))
        {
            var partner = desks[route.Supplier];
            if (partner.Inbound >= partner.Capacity * 4 || Occupied(route)) continue;
            desk.Agenda.Add(Propose(desk, partner, route));
            Register(desk, partner, route.Topic);
        }
        foreach (var ((a, b), delta) in opinion)
        {
            var score = Score(a, b);
            climate.Update(a, b, score with { FromFirst = Math.Clamp(score.FromFirst + Math.Clamp(delta, -8, 4), -100, 100) });
        }
    }

    private void Register(Desk desk, Desk partner, string topic)
    {
        partner.Inbound++;
        open.Add((desk.Country.Id, partner.Country.Id, topic));
        if (topic == DiplomaticFlows.Technology)
            technology.Add((partner.Country.Id, desk.Country.Id));
    }

    private bool Occupied(Route route) => open.Contains((route.Buyer, route.Supplier, route.Topic)) ||
        route.Topic == DiplomaticFlows.Technology && technology.Contains((route.Buyer, route.Supplier));

    private BilateralScore Score(string a, string b) => climate.Score(a, b, BilateralDiplomacy.Opening(scenario.Security, a, b));

    private void Note(Desk desk, string partner, string kind, string topic, double points, int months, string? cause = null,
        DateOnly? on = null, bool confidential = false)
    {
        desk.Notes.Add(new(partner, new(kind, topic, on ?? date, points, months, cause, confidential)));
        if (confidential) return;
        var key = (desk.Country.Id, partner);
        opinion[key] = opinion.GetValueOrDefault(key) + points * .3;
    }

    private void HearCouncils()
    {
        var since = date.AddMonths(-1);
        foreach (var war in world.Security?.Disputes ?? [])
            foreach (var council in war.Councils ?? [])
            {
                if (!council.Activated || council.On <= since || council.On > date ||
                    !desks.TryGetValue(council.Defender, out var defender)) continue;
                foreach (var vote in council.Decisions)
                {
                    if (!desks.TryGetValue(vote.CountryId, out var member) || member == defender) continue;
                    if (vote.Decision == CollectiveDefense.Declined)
                    {
                        var unable = vote.Constrained;
                        Note(defender, vote.CountryId, unable ? "Ally constrained" : "Ally refused",
                            "Collective defense", unable ? -3 : -18, unable ? 12 : 96, on: vote.On);
                        member.Record(unable ? -1 : -9, unable ? null : false);
                    }
                    else if (vote.Decision == WarCoalition.Military)
                    {
                        // Joining the coalition already affects the bilateral account.
                        member.Record(4, true);
                    }
                }
            }
    }
}
