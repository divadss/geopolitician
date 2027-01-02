using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class ConflictEvolution(Scenario scenario, Func<DateOnly, CalibrationParameters>? tuning = null)
{
    private readonly CampaignLedger ledger = new(scenario);
    internal const int QuietPeriod = 90;

    private readonly IReadOnlyDictionary<string, string> owners = ArmyFormations.RegionOwners(scenario);
    private readonly HashSet<string> _sea = (scenario.Security?.FormationNetwork?.SeaRegions ?? [])
        .Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _currencies = scenario.Countries.ToDictionary(c => c.Id, c => c.CurrencyId);
    private readonly Dictionary<string, double> _quotes = scenario.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
    // Do not count wars that were already underway at the start of the scenario.
    private readonly HashSet<string> _ongoing = scenario.Security!.Disputes.Where(d => d.OngoingAtOpening || d.WarSince != null)
        .Select(d => d.Id).ToHashSet(StringComparer.Ordinal);
    private double Draw(string key, DateOnly date, string purpose) => RandomEventCalendar.Sample(scenario.EventSeed, date, key, purpose);

    public static bool Approved(ConflictHistory h) => h.Rounds >= 2 && h.ConsentA >= 55 && h.ConsentB >= 55 &&
        h.Factions.All(f => f.Support < 15 || f.Consent >= 40) &&
        h.Strategy is not { Accepted: false };

    public DisputeState Negotiate(DisputeState d, DateOnly date, CountryState a, CountryState b)
    {
        if (d.Chronicle is not { } h || d.PeaceOn != null || d.WarSince == null) return d;
        if (d.Initiator != null && (h.FirstContact != null || h.Operation?.Talks != null || h.Strategy?.Accepted == true) && h.Strategy is { } council)
            return WarStrategyCalendar.Votes(d, h, council, a, b);
        var domestic = d.DomesticOpposition;
        var factions = h.Factions;
        var pressure = d.Politics?.RegionalStrain ?? 0;
        var support = domestic?.PublicSupport ?? b.GovernmentSupport;
        if (domestic != null)
        {
            support = Math.Clamp(.88 * support + .12 * (100 - a.GovernmentSupport + pressure * .3) +
                6 * (Draw(d.Id, date, "local support") - .5), 5, 95);
            if (factions.IsEmpty) factions = [new(domestic.Name, support, 30)];
            if (factions.Length < 3 && h.Days > 90 && support >= 36 && Draw(d.Id, date, "split") < .075)
                factions = factions.Add(new(factions.Length == 1 ? "Regional assembly" : "Civic coalition", support * .3, 18));
            var total = factions.Sum(f => f.Support);
            factions = [..factions.Select(f=>f with { Support=f.Support*support/total,
                Consent=Math.Clamp(f.Consent+(h.QuietDays>15?6:1)+10*(Draw(d.Id,date,f.Name)-.5),0,100) })];
            domestic = domestic with { PublicSupport = support };
        }
        var mediation = Math.Min(8, d.Politics?.Responses.Sum(r => r.Mediation) ?? 0) + (d.MediationOfferedOn == null ? 0 : 3);
        var fatigue = Math.Min(6, h.Days / 60d);
        var remote = d.Campaign != null;
        var round = remote || h.QuietDays > 0 || h.Days >= 30;
        var deadlock = Draw(d.Id, d.WarSince.Value, "constitutional dispute") < .12;
        var resistance = h.Grievance * .07 + (deadlock ? Math.Max(0, 13 - h.Rounds * .18) : 0);
        // Distant delegations still meet during contact. A sustained deadlock gradually loses support.
        var momentum = remote ? Math.Min(6, h.Rounds * .13) - (h.FirstContact != null ? 2 : 0) : 0;
        if (d.Campaign?.Theatre is { } theatre && h.FirstContact != null)
        {
            // Escalation costs negotiating support. Exhaustion and a loss of sea access restore it.
            var fronts = d.Battles.Count(x => x.ClosedOn == null && x.CeasefireUntil == null && !x.Suspended);
            var coalition = Math.Min(3, d.Members().Count() / 4d);
            var friction = 3 + coalition + Math.Min(4, fronts * 2) + Math.Min(3, h.Days / 50d);
            momentum = Math.Min(9, h.Rounds * .26) + Math.Abs(theatre.SeaBalance) * 2 -
                friction * Math.Clamp(1 - h.QuietDays / 30d, 0, 1);
        }
        // A local ceasefire gives negotiators time. It does not erase the dispute
        // while both sides retain combat-ready formations on the same line.
        if (WarEffort.InheritedFront(d))
        {
            var contested = d.Battles.Where(b => b.ClosedOn == null && b.Line is { Unopposed: false })
                .Select(b => 1 - Math.Abs(b.Score) / 100).DefaultIfEmpty().Max();
            momentum -= contested * (1 - Math.Clamp(h.QuietDays / 120d, 0, 1)) *
                (3 + 9 * WarEffort.Pressure(d)) * Math.Clamp(1 - h.FrontDays / 720d, .1, 1);
        }
        double Vote(double prior, double publicSupport, string party) => Math.Clamp(prior +
            (round ? CalibrationParameters.AtClose(tuning, date, scenario.Start).PeaceMomentum + momentum + mediation * .45 + fatigue + (.5 - publicSupport / 100) * 5 + (h.QuietDays > 30 ? 4 : 0) - resistance : 0)
            + 12 * (Draw(d.Id, date, party) - .5), 0, 100);
        var consentA = Vote(h.ConsentA, a.GovernmentSupport, "delegation-a");
        var consentB = Vote(h.ConsentB, support, "delegation-b");
        if (remote)
        {
            double Review(double consent, string? goal) => Math.Clamp(consent + (goal switch
            {
                CivilTransition.Stabilize => 12,
                "Seek a settlement" => 8,
                CivilTransition.Limited when h.Days >= 15 => 5,
                _ => 0
            }), 0, 100);
            consentA = Review(consentA, d.Politics?.GoalA);
            consentB = Review(consentB, d.Politics?.GoalB);
        }
        var terms = domestic == null ? CampaignEconomy.Terms(d, h, a, b) : null;
        if (round && terms != null)
        {
            consentA = Math.Clamp(consentA + terms.SideA.Acceptance, 0, 100);
            consentB = Math.Clamp(consentB + terms.SideB.Acceptance, 0, 100);
        }
        var grievance = Math.Clamp(h.Grievance * .98 + (h.QuietDays == 0 ? 1 : -1) + .04 * pressure, 0, 100);
        return d with
        {
            Terms = terms,
            DomesticOpposition = domestic,
            Chronicle = h with
            {
                ConsentA = consentA,
                ConsentB = consentB,
                Grievance = grievance,
                Rounds = h.Rounds + (round ? 1 : 0),
                Factions = factions
            }
        };
    }

    // Sector overlap establishes a maritime encounter only. It confers no
    // territorial control and is not evidence of fighting or casualties.
    private bool MeetAtSea(DisputeState d, Dictionary<string, DefenseState> forces)
    {
        if (d.PeaceOn != null || !d.Battles.IsEmpty || d.DomesticOpposition != null || _sea.Count == 0 ||
            forces.GetValueOrDefault(d.SideA)?.Composition is not { } a ||
            forces.GetValueOrDefault(d.SideB)?.Composition is not { } b) return false;

        var sectors = a.Presence.Where(p => p.Branch == MilitaryBranch.Navy && p.Personnel > 0 && _sea.Contains(p.RegionId))
            .Select(p => p.RegionId).ToHashSet(StringComparer.Ordinal);
        return sectors.Count > 0 && b.Presence.Any(p =>
            p.Branch == MilitaryBranch.Navy && p.Personnel > 0 && sectors.Contains(p.RegionId));
    }

    internal static ContactKind Contact(bool ground, OverseasCampaign? previous, OverseasCampaign? current,
        ContactKind strikes)
    {
        var result = ground ? strikes | ContactKind.Ground : strikes;
        if (current is not { Engaged.IsEmpty: false }) return result;
        if (current.Id != previous?.Id) previous = null;
        if (current.MaritimeDays > (previous?.MaritimeDays ?? 0)) result |= ContactKind.Naval;
        if (current.AirDays > (previous?.AirDays ?? 0)) result |= ContactKind.Air;
        if (current.LandingDays > (previous?.LandingDays ?? 0) ||
            current.ExpeditionGroundDays > (previous?.ExpeditionGroundDays ?? 0)) result |= ContactKind.Ground;
        return result;
    }

    public SecurityState Record(SecurityState before, SecurityState after, DateOnly date, ImmutableArray<WorldEvent>.Builder events,
        ImmutableArray<CurrencyState> currencies = default, List<ServiceChange>? changes = null)
    {
        // A quiet day counts even when no other conflict in the world generated an update.
        if (after.BattleUpdates.IsDefaultOrEmpty &&
            !after.Disputes.Any(d => d.WarSince != null && (d.PeaceOn == null || d.PeaceOn == date))) return after;
        var updates = after.BattleUpdates.IsDefault ? [] : after.BattleUpdates.ToDictionary(x => x.BattleId);
        var forces = after.Defense.ToDictionary(f => f.CountryId);
        var quotes = currencies.IsDefault ? _quotes : currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        var openingWars = before.Disputes.ToDictionary(w => w.Id);
        var charges = ConflictCharges.Allocate(before, after, date, updates, forces, id => quotes[_currencies[id]], changes, owners);
        var disputes = after.Disputes.ToBuilder();
        foreach (var (index, d) in after.Disputes.Index())
        {
            if (d.WarSince is null || d.PeaceOn != null && d.PeaceOn != date) continue;
            var old = d.Chronicle ?? new(null, null, "Mobilization", 0, 0, 0, 0, 24, 24, 35, [], []);
            var operations = d.Battles.Where(b => updates.ContainsKey(b.Id)).Select(b => updates[b.Id]).Where(b => b.Calculation != null).ToArray();
            // Logistics and occupation continue on days without direct ground
            // contact. Older scenarios without field reports use the calculation.
            var days = operations.Where(day => day.Date == date && (day.Line?.FoughtOn(date) ?? true)).ToArray();
            var overseas = d.Campaign?.Engaged ?? [];
            var strikes = charges[d.Id].Bombarded;
            var previous = d.Campaign == null ? null : openingWars.GetValueOrDefault(d.Id)?.Campaign;
            var actions = Contact(days.Length > 0, previous, d.Campaign, charges[d.Id].Strikes);
            var active = actions != ContactKind.None;
            var first = active && old.FirstContact == null;
            var quiet = active ? 0 : old.QuietDays + 1;
            var general = CeasefireNegotiations.General(d, after.CeasefireOffers, date);
            var ceased = !active && (general || CeasefireNegotiations.CoversFronts(d));
            var totalDays = old.Days + (active ? 1 : 0);
            var intensity = days.Length > 0 ? (int)days.Max(day => day.Intensity ?? BattleIntensity.Low) : active ? 1 : 0;
            var offshore = (actions & ContactKind.Naval) != 0;
            var escorts = days.Length > 0 && ConflictRecoveryCalendar.IslandScreen(d, date, id => forces[id]) != null;
            var atSea = offshore || escorts || !general && MeetAtSea(d, forces);
            if (atSea && !offshore && old.LastSeaContact != date.AddDays(-1))
                events.Add(new($"{date:yyyyMMdd}/sea-contact-{d.Id}", "maritime_encounter", date, d.SideA, null,
                    "Maritime encounter", escorts ? "Opposing convoys are supplying the island." :
                        "Both countries have a presence in the same sea sector.", null, PartnerCountryId: d.SideB));
            var expired = d.Decision == SecuritySimulation.ExpiredMandate;
            var phase = expired ? SecuritySimulation.ExpiredMandate : d.PeaceOn != null ? (totalDays == 0 ? "Diplomatic resolution" : "Settlement") :
                old.Strategy?.FrozenSince != null ? "Frozen" :
                !overseas.IsEmpty && days.Length == 0 ? "Overseas engagement" :
                strikes && days.Length == 0 ? ((actions & ContactKind.Missile) != 0 ? "Missile engagement" : "Air engagement") :
                atSea ? "Maritime encounter" :
                d.Battles.IsEmpty && old.FirstContact == null ? (old.Rounds > 0 ? "Peace talks" : "Diplomatic standoff") :
                quiet >= 180 && old.FirstContact != null ? "Frozen" :
                ceased ? "Ceasefire" : !active ? (old.FirstContact == null ? "Mobilization" : "Interrupted") :
                totalDays <= 7 ? "Incident" : days.All(day => day.Status == "Stalemate") ? "Stalemate" :
                intensity >= 3 || days.Length > 1 ? "Escalation" : intensity == 1 ? "Limited conflict" : "Open conflict";
            var entry = charges[d.Id];
            var cost = entry.Cost;
            var series = old.Timeline;
            var month = new DateOnly(date.Year, date.Month, 1);
            if (series.IsEmpty || series[^1].Date != month) series = series.Add(new(month, 0, 0, 0, phase, 0));
            var point = series[^1];
            series = series.SetItem(series.Length - 1, new(month, point.Days + (active ? 1 : 0), point.FrontDays + days.Length,
                point.Intensity + intensity, phase, point.CostUsd + cost));
            var agreement = old.Agreement;
            if (d.PeaceOn == date && !expired)
            {
                var autonomy = d.DomesticOpposition != null && totalDays > 0 && old.ConsentB > 50;
                var observer = totalDays > 0 && (d.MediationOfferedOn != null || old.Grievance > 40);
                var score = d.Battles.Where(b => b.LocalParties == null).Select(b => b.Score).DefaultIfEmpty().Average();
                var payer = d.DomesticOpposition == null && Math.Abs(score) > 25 ? (score > 0 ? d.SideB : d.SideA) : null;
                var damages = payer == null ? 0 : old.CostUsd * .12;
                if (d.Terms is { } reviewed && totalDays > 0)
                {
                    payer = reviewed.Payer;
                    damages = reviewed.ReparationsUsd;
                    observer = reviewed.Observers;
                }
                if (d.Surrender is { SignedOn: not null } surrender)
                {
                    payer = surrender.Country;
                    damages = old.CostUsd * (surrender.Kind == "Unconditional surrender" ? .16 : .08);
                    observer = true;
                }
                if (Microstates.Invaded(d))
                {
                    observer = true;
                    payer = null;
                    damages = 0;
                }
                agreement = new(d.Surrender?.SignedOn != null ? d.Surrender.Kind : totalDays == 0 ? "De-escalation" : autonomy ? "Regional autonomy" : payer != null ? "Reconstruction payments" :
                    d.Campaign?.Theatre != null && observer ? "Monitored ceasefire" : "Mutual recognition",
                    autonomy, observer, Math.Clamp(100 - old.Grievance * .65, 0, 100), payer, damages);
                var supervised = observer && d.Initiator is {} sponsorId &&
                    WarStrategyCalendar.Mandate(old.Strategy, sponsorId)?.Limits?.Directive?.Settlement == "supervised";
                if ((WarAccountability.Severe(d) || supervised) && totalDays > 0 && !expired && !Microstates.Invaded(d))
                {
                    var defendant = d.Responsibility?.Defender ?? (d.Initiator == d.SideA ? d.SideB : d.SideA);
                    var backing = d.Responsibility?.Suppliers ?? [];
                    var candidates = supervised ? backing.Concat(d.Members().Where(p => p.Ally == defendant)
                        .Select(p => p.CountryId)).Distinct() : backing;
                    var witnesses = candidates.Where(id =>
                        forces.TryGetValue(id, out var sponsor) && sponsor.Readiness >= 40 &&
                        sponsor.Governance?.CanAuthorize != false && !after.AtWar(id, defendant, date))
                        .OrderByDescending(id => forces[id].Readiness).ThenBy(id => id, StringComparer.Ordinal).Take(3).ToImmutableArray();
                    var buffer = d.Battles.Where(b => b.ActiveDays >= 30 && b.Administrator == defendant &&
                            b.LocalParties == null && Math.Abs(b.Score) < 100 &&
                            after.Occupations?.Any(o => o.RegionId == b.RegionId) != true)
                        .Select(b => b.RegionId).Distinct().ToImmutableArray();
                    agreement = agreement with
                    {
                        Guarantors = witnesses.IsEmpty ? null : witnesses,
                        BufferRegions = observer && !buffer.IsEmpty ? buffer : null,
                        DemilitarizedUntil = observer && !buffer.IsEmpty ? date.AddMonths(6) : null
                    };
                }
            }
            if (first && !overseas.IsEmpty)
                events.Add(new($"{date:yyyyMMdd}/remote/{d.Id}", "overseas_contact", date, d.SideA, null,
                    "First overseas engagement", d.Name, null, PartnerCountryId: d.SideB));
            if (first && !(_ongoing.Contains(d.Id) && d.WarSince <= scenario.Start && d.EarlierWars is not { Length: > 0 }))
            {
                // A failed mandate without contact is not a previous war.
                var renewed = _ongoing.Contains(d.Id) || d.EarlierWars?.Any(e => e.Chronicle?.FirstContact != null ||
                    e.Battles.Any(b => b.ActiveDays > 0)) == true;
                var actor = d.Initiator ?? d.SideA;
                events.Add(new($"{date:yyyyMMdd}/contact-{d.Id}", renewed ? "war_renewed" : "war_opened", date,
                    actor, days.FirstOrDefault()?.RegionId, renewed ? "Fighting resumes" : "First armed contact",
                    $"{d.Name} · {actions}", null, PartnerCountryId: d.DomesticOpposition != null ? null :
                        actor == d.SideA ? d.SideB : d.SideA));
            }
            var openingWar = openingWars.GetValueOrDefault(d.Id);
            var report = old with
            {
                FirstContact = first ? date : old.FirstContact,
                OpeningActions = first ? actions : old.OpeningActions,
                LastContact = active ? date : old.LastContact,
                FrontMonths = FrontReports.Update(old.FrontMonths, month, operations, changes),
                Strategy = old.Strategy is not { } strategy ? null : strategy with
                {
                    Members = [.. strategy.Members.Select(m => m.Left != null || !entry.Participants.Contains(m.Country) &&
                        !entry.Residents.ContainsKey(m.Country) && entry.Ground?.Contains(m.Country) != true
                        ? m : m with
                        {
                            GroundDays = GroundCampaign.Record(m, entry.Ground, openingWar, d, date),
                            Killed = m.Killed + entry.Deaths.GetValueOrDefault(m.Country),
                            NavyDeaths = m.NavyDeaths + entry.NavyDeaths.GetValueOrDefault(m.Country),
                            AirDeaths = m.AirDeaths + entry.AirDeaths.GetValueOrDefault(m.Country),
                            TransportDeaths = m.TransportDeaths + entry.TransportDeaths.GetValueOrDefault(m.Country),
                            OccupationDeaths = m.OccupationDeaths + entry.OccupationDeaths.GetValueOrDefault(m.Country),
                            MarchDeaths = m.MarchDeaths + entry.MarchDeaths.GetValueOrDefault(m.Country),
                            NonCombatDeaths = m.NonCombatDeaths + entry.NonCombatDeaths.GetValueOrDefault(m.Country),
                            BaseDeaths = m.BaseDeaths + entry.BaseDeaths.GetValueOrDefault(m.Country),
                            ShipsSunk = m.ShipsSunk + entry.Sunk.GetValueOrDefault(m.Country),
                            ShipsDamaged = m.ShipsDamaged + entry.Damaged.GetValueOrDefault(m.Country),
                            AircraftLost = m.AircraftLost + entry.Aircraft.GetValueOrDefault(m.Country),
                            Wounded = m.Wounded + entry.Wounds.GetValueOrDefault(m.Country),
                            CivilDeaths = m.CivilDeaths + entry.Residents.GetValueOrDefault(m.Country),
                            CostUsd = m.CostUsd + entry.Expenses.GetValueOrDefault(m.Country)
                        })]
                },
                Phase = phase,
                Days = totalDays,
                FrontDays = old.FrontDays + days.Length,
                Intensity = intensity,
                Timeline = series,
                ServiceDeaths = old.ServiceDeaths + entry.ServiceDeaths,
                CivilDeaths = old.CivilDeaths + entry.CivilDeaths,
                Injured = old.Injured + entry.Injured,
                Displaced = old.Displaced + entry.Displaced,
                Participants = [.. (old.Participants ?? []).Union(entry.Participants).Order(StringComparer.Ordinal)],
                CostUsd = old.CostUsd + cost,
                Agreement = agreement,
                Operation = old.Operation is not { } op ? null : active
                    ? op with { LastProgress = date, IdleDays = 0, Phase = "Combat", Obstacle = null, Talks = null, StandDown = null, Posture = "Mobilize" }
                    : d.PeaceOn != null ? op with { Phase = "Ended" }
                    : op.Phase == "Combat" ? op with { Phase = "Interrupted" } : op,
                QuietDays = quiet,
                SeaContactDays = old.SeaContactDays + (atSea ? 1 : 0),
                LastSeaContact = atSea ? date : old.LastSeaContact,
                Pauses = old.Pauses + (phase == "Ceasefire" && old.Phase != phase ? 1 : 0),
                Resumptions = old.Resumptions + (active && !first && old.QuietDays > 0 ? 1 : 0)
            };
            disputes[index] = d with
            {
                Chronicle = ledger.Record(d, report, openingWars.GetValueOrDefault(d.Id)?.Chronicle, after, forces, date),
                Terms = agreement != null && d.Terms is { } proposal ? proposal with
                {
                    Observers = agreement.Observers,
                    Payer = agreement.Payer,
                    ReparationsUsd = agreement.ReparationsUsd
                } : d.Terms
            };
        }
        return after with { Disputes = disputes.ToImmutable() };
    }
}
