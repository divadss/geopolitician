using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Sparse bilateral ledger. Opening values are scenario estimates, never a schedule of crises.
internal static class CivilRelations
{
    private sealed record Pair(string A, string B, double Tension, bool Recognized = true, bool Treaty = false, double InitialContact = .06);
    private static readonly Pair[] Opening =
    [
        new("ISR","PSX",.89,false,InitialContact:.51), new("ISR","JOR",.18,true,true), new("ISR","EGY",.20,true,true),
        new("ISR","LBN",.64,false), new("ISR","SYR",.66,false), new("ISR","USA",0),
        new("IND","PAK",.64), new("IND","CHN",.29), new("ARM","AZE",.68,false),
        new("CHN","TWN",.59,false), new("KOR","PRK",.63,false), new("CYP","TUR",.58,false),
        new("GRC","TUR",.32), new("SRB","KOS",.69,false), new("MAR","SAH",.66,false),
        new("ESP","GBR",.10), new("IRL","GBR",.17,true,true), new("USA","TWN",.06,false)
    ];
    private static readonly Dictionary<string, Pair> Pairs = Opening.ToDictionary(p => BilateralDiplomacy.Key(p.A, p.B));
    private static readonly ILookup<string, string> Partners = Opening.SelectMany(p =>
        new[] { (p.A, p.B), (p.B, p.A) }).ToLookup(p => p.Item1, p => p.Item2);

    // An empty register for a newly separated country means nobody has
    // recognised it yet. An ordinary continuing state may have no register.
    private static bool HasRegister(PoliticalStatus status) => !status.Sovereign || !status.Recognition.IsEmpty ||
        !status.UnitedNations && status.Predecessor is { } parent && parent != status.Id;

    internal static bool Recognizes(CountryState observer, string subject, PoliticalStatus? status)
    {
        if (status is { Lost: true }) return false;
        // A specific recognition record takes precedence. Ordinary established
        // countries need no entry in the ledger of changes to statehood.
        if (status != null && HasRegister(status))
            return status.Recognition.Contains(observer.Id);
        return Link(observer, subject)?.Recognized ??
            Pairs.GetValueOrDefault(BilateralDiplomacy.Key(observer.Id, subject))?.Recognized ?? true;
    }

    internal static bool Closed(string a, string b) =>
        Pairs.GetValueOrDefault(BilateralDiplomacy.Key(a, b)) is { Recognized: false, InitialContact: < .3, Tension: > .6 };

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CivicEconomy, Dictionary<string, CivilRelation>>
        PartnerIndex = new();

    internal static CivilRelation? Link(CountryState country, string partner)
    {
        if (country.Society?.Civic is not { } civic) return null;
        if (civic.Relations.Length < 8)
        {
            foreach (var link in civic.Relations)
                if (link.Partner == partner) return link;
            return null;
        }
        return PartnerIndex.GetValue(civic, static value =>
        {
            var byPartner = new Dictionary<string, CivilRelation>(value.Relations.Length, StringComparer.Ordinal);
            foreach (var link in value.Relations) byPartner.TryAdd(link.Partner, link);
            return byPartner;
        }).GetValueOrDefault(partner);
    }

    internal static double Autonomy(string id) => id switch
    {
        "PSX" => .48,
        "KOS" or "SAH" => .57,
        "TWN" => .95,
        _ => 1
    };

    internal static double Access(CountryState a, string b) =>
        Link(a, b)?.Border ?? (Closed(a.Id, b) ? 0 : 1);

    internal static ImmutableArray<CivilRelation> Close(Scenario scenario, WorldState world, CountryState c,
        IReadOnlyDictionary<string, int> index, ImmutableArray<WorldEvent>.Builder events, HashSet<string>? tradePartners)
    {
        var old = c.Society?.Civic;
        var active = (world.Security?.Disputes ?? []).Where(d => d.DomesticOpposition == null &&
            (d.SideA == c.Id || d.SideB == c.Id)).ToLookup(d => d.SideA == c.Id ? d.SideB : d.SideA);
        var opponents = (world.Security?.Disputes ?? []).Where(d => d.DomesticOpposition == null && d.Involves(c.Id))
            .SelectMany(d => d.Members().Select(m => m.CountryId).Append(d.SideA).Append(d.SideB).Where(id => d.Opposes(c.Id, id)))
            .ToHashSet(StringComparer.Ordinal);
        var partners = Partners[c.Id].Concat(active.Select(g => g.Key)).Concat(opponents)
            .Concat(tradePartners ?? Enumerable.Empty<string>())
            .Concat((old?.Relations ?? []).Where(r => r.Dispute > .02 || r.Accord || r.Breaches > 0 || r.DeliveryMonths != 0).Select(r => r.Partner))
            .Concat(c.EconomyReport!.Suppliers.OrderByDescending(x => x.DeliveredUsd).ThenBy(x => x.Supplier, StringComparer.Ordinal).Take(6).Select(x => x.Supplier))
            .Where(x => x != c.Id && index.ContainsKey(x)).Distinct().Order(StringComparer.Ordinal);
        var result = ImmutableArray.CreateBuilder<CivilRelation>();
        foreach (var id in partners)
        {
            var other = world.Countries[index[id]];
            var seed = Pairs.GetValueOrDefault(BilateralDiplomacy.Key(c.Id, id));
            var before = Link(c, id);
            var opinion = AccessModel.Affinity(scenario, world, c.Id, id) / 100;
            var mutual = Math.Min(opinion, AccessModel.Affinity(scenario, world, id, c.Id) / 100);
            var war = opponents.Contains(id);
            var calm = war || mutual < -.35 ? 0 : (before?.QuietMonths ?? 0) + 1;
            var dispute = before?.Dispute ?? seed?.Tension ?? 0;
            var peace = before?.Accord ?? seed?.Treaty ?? false;
            var breach = peace && (war || mutual < -.8);
            var mediation = war ? 0 : Math.Clamp((before?.Mediation ?? 0) * .96 +
                (dispute > .25 && mutual > -.7 ? .023 : 0) + (active[id].Any(d => d.MediationOfferedOn != null) ? .035 : 0), 0, 1);
            var recognized = before?.Recognized ?? seed?.Recognized ?? true;
            var contact = Math.Clamp((before?.Contact ?? (recognized ? .85 : seed?.InitialContact ?? .06)) +
                (war ? -.35 : .012 * mutual + .005 * mediation + (peace ? .004 : 0)), 0, 1);
            if (calm >= 24 && mutual > .3 && contact > .55) recognized = true;
            if (world.PlayerStates != null && world.Constitution?.Order is { } governments)
            {
                if (world.PlayerStates.Protected(id) && governments.Status(id) is { } foreign && HasRegister(foreign))
                    recognized = !foreign.Lost && foreign.Recognition.Contains(c.Id);
                else if (world.PlayerStates.Protected(c.Id) && governments.Status(c.Id) is { } domestic && HasRegister(domestic))
                    recognized = !domestic.Lost && domestic.Recognition.Contains(id);
            }
            var signed = !peace && !war && recognized && (active[id].Any(d => d.PeaceOn != null) && calm >= 6 ||
                dispute > .1 && calm > 36 && contact > .75 && mutual > .18);
            peace = !breach && (peace || signed);
            dispute = Math.Clamp(dispute + (war ? .12 : breach ? .25 : .008 * Math.Max(0, -mutual - .25) -
                (peace ? .007 : .0015 * mediation + .001 * Math.Max(0, mutual))), 0, 1);
            var trade = c.EconomyReport.Suppliers.Any(s => s.Supplier == id && s.DeliveredUsd > 0);
            var preference = recognized && trade && tradePartners?.Contains(id) == true;
            var commerce = Math.Clamp((before?.Commerce ?? .5) * .93 + .07 *
                (war ? 0 : .25 + (trade ? .45 : 0) + .25 * contact + (preference ? .05 : 0)), 0, 1);
            var pressure = Math.Max(old?.Risk ?? 0, other.Society?.Civic?.Risk ?? 0);
            var desired = war || !recognized && contact < .3 && dispute > .6 ? 0 :
                Math.Clamp(1 - dispute * pressure * 1.65 - (breach ? .4 : 0) - .2 * Math.Max(0, -mutual), .02, 1);
            var border = desired == 0 ? 0 : .68 * (before?.Border ?? desired) + .32 * desired;
            result.Add(new(id, recognized, contact, commerce, dispute, border, peace,
                (before?.Breaches ?? 0) + (breach ? 1 : 0), mediation, calm)
            {
                DeliveryMonths = (((before?.DeliveryMonths ?? 0) << 1) & 0xfff) | (trade ? 1 : 0)
            });
            if (signed || breach || before?.Recognized == false && recognized)
                events.Add(new($"{world.Date:yyyyMMdd}/accord/{c.Id}/{id}", "civil_accord", world.Date, c.Id, null,
                    breach ? "Porušení mírové dohody" : signed ? "Mírová dohoda" : "Diplomatické uznání",
                    $"{c.Id} a {id} mění podmínky přeshraničního styku.", null, PartnerCountryId: id));
        }
        return result.ToImmutable();
    }
}
