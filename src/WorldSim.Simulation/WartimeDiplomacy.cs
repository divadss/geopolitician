using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class WartimeDiplomacy
{
    internal static double Compatibility(EquipmentEstimate? donor, EquipmentEstimate? recipient, bool allied, bool parts = false)
    {
        if (donor == null || recipient == null) return allied ? .72 : .5;
        var gap = Math.Abs(donor.TechBaseline - recipient.TechBaseline) / 100d;
        var a = CampaignCapacityModel.Requirements(donor);
        var b = CampaignCapacityModel.Requirements(recipient);
        var overlap = a.Total > 0 && b.Total > 0 ? a.Scale(1 / a.Total).Limit(b.Scale(1 / b.Total)).Total : 0;
        // Common logistics standards are proxied by alliance and equipment composition.
        return WarProduction.Unit((allied ? .68 : .43) + .27 * overlap - gap * (parts ? .42 : .16));
    }

    // Each donor can launch at most one new mission per month. Review the
    // exposed, undersupplied forces first instead of using scenario order.
    internal static double Need(DisputeState war, string id, WarReadiness? stores, int parallel)
    {
        var shortage = stores == null ? 0 : 1 - Math.Min(Math.Min(stores.FuelCoverage, stores.PartsCoverage),
            Math.Min(stores.RifleCoverage, stores.ShellCoverage));
        var home = war.Battles.Any(b => b.ClosedOn == null && !b.Suspended && b.CeasefireUntil == null && b.Administrator == id);
        return (home ? 24 : 0) + (war.Initiator != id ? 12 : 0) + 35 * Math.Clamp(shortage, 0, 1)
            + Math.Min(18, 6 * Math.Max(0, parallel - 1));
    }

    internal static SecurityState Advance(Scenario scenario, SecurityState state, DisputeState[] wars,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events, ConflictConnections? topology = null,
        IReadOnlyDictionary<string, CountryState>? governments = null)
    {
        var old = state.WarRelations ?? new([], [], []);
        if (date.Day != 1 && !old.Missions.Any(m => m.Release <= date || !m.Delivered && m.Arrival <= date ||
            wars.Any(w => w.Opposes(m.Recipient, m.Donor, date))) &&
            !state.Disputes.Any(w => w.PeaceOn == date.AddDays(-1))) return state;
        var forces = state.Defense.ToDictionary(f => f.CountryId);
        // Official missions include ammunition and instruction. A constitutional
        // neutrality waiver is checked at shipment and again before handover.
        HashSet<string>? barred = null;
        if (governments != null)
        {
            barred = [];
            foreach (var c in scenario.Countries)
                if (!governments.TryGetValue(c.Id, out var current) || current.Institutions?.HasState == false ||
                    !CollectiveDefense.CanCommit(current, c.Charter?.Neutrality ?? NeutralityRule.None))
                    barred.Add(c.Id);
        }
        HeavyRounds Plan(string id) => CampaignCapacityModel.Requirements(scenario.Security!.EquipmentEstimates?.GetValueOrDefault(id));
        WarReadiness Book(string id) => forces[id].Sustainment ?? WarProduction.Start(forces[id], scenario.Security!, date);
        void Set(string id, WarReadiness b) => forces[id] = forces[id] with { Sustainment = b };
        var disputes = state.Disputes;
        var missions = ImmutableArray.CreateBuilder<SupportMission>();
        var incidents = old.Incidents.Where(i => date.DayNumber - i.On.DayNumber <= 180).ToList();
        var assurances = old.Assurances.Where(a => a.Until >= date).ToList();
        foreach (var m in old.Missions)
        {
            var book = Book(m.Recipient);
            var opposed = wars.Any(w => w.Opposes(m.Recipient, m.Donor, date));
            var active = !opposed && (m.Delivered || barred?.Contains(m.Donor) != true) &&
                wars.Any(w => (w.ActiveWarId ?? w.Id) == m.War && w.Involves(m.Recipient, date) &&
                    (m.Delivered || WarStrategyCalendar.Mandate(w.Chronicle?.Strategy, m.Recipient, true)?.Limits?.Directive?.Aid != "domestic"));
            if (m.Release <= date || !active)
            {
                if (opposed)
                    events.Add(new($"{date:yyyyMMdd}/mission-recalled/{m.War}/{m.Donor}/{m.Recipient}", "mission_recalled",
                        date, m.Donor, null, "Military mission recalled", "The governments are now on opposing sides.",
                        null, PartnerCountryId: m.Recipient));
                var donor = Book(m.Donor);
                if (!m.Delivered) donor = AmmunitionLedger.Receive(donor, Plan(m.Donor), m.Cargo, m.Shells);
                Set(m.Donor, donor with
                {
                    PersonnelAbroad = Math.Max(0, donor.PersonnelAbroad - m.Volunteers),
                    ReserveKits = donor.ReserveKits + (m.Delivered ? 0 : m.Kits)
                });
                Set(m.Recipient, book with
                {
                    Volunteers = Math.Max(0, book.Volunteers - (m.Delivered ? m.Volunteers : 0)),
                    InTraining = Math.Max(0, book.InTraining - m.Trainees),
                    Training = WarProduction.Unit(book.Training + (m.Release <= date && m.Delivered ?
                        3d * m.Trainees / Math.Max(1, forces[m.Recipient].ActivePersonnel ?? 0) : 0))
                });
                continue;
            }
            if (m.Delivered || m.Arrival > date) { missions.Add(m); continue; }
            var usable = (int)(m.Kits * m.Compatibility);
            var parts = m.PartsCompatibility ?? m.Compatibility;
            var cargo = m.Cargo.Scale(m.Compatibility) with { Spares = m.Cargo.Spares * parts, Fuel = m.Cargo.Fuel };
            var credited = AmmunitionLedger.Receive(book, Plan(m.Recipient), cargo, m.Shells.Scale(m.Compatibility));
            var balance = credited.Stock;
            var share = (balance.SmallArms + balance.Shells - book.Stock.SmallArms - book.Stock.Shells) /
                Math.Max(1, balance.SmallArms + balance.Shells);
            var capacity = credited.Capacity ?? new();
            Set(m.Recipient, credited with
            {
                Capacity = capacity with { AidShare = WarProduction.Unit(capacity.AidShare + share * (1 - capacity.AidShare)) },
                ReserveKits = book.ReserveKits + (m.DefenceOnly ? 0 : usable),
                RestrictedKits = book.RestrictedKits + (m.DefenceOnly ? usable : 0),
                Volunteers = book.Volunteers + m.Volunteers
            });
            missions.Add(m with { Delivered = true });
            // The delivery ledger can expire before peace. Retain the actual defensive donors.
            for (int i = 0; i < disputes.Length; i++)
            {
                var war = disputes[i];
                if ((war.ActiveWarId ?? war.Id) != m.War || war.Responsibility is not { } r ||
                    r.Defender != m.Recipient || !m.DefenceOnly || r.Suppliers?.Contains(m.Donor) == true) continue;
                disputes = disputes.SetItem(i, war with { Responsibility = r with { Suppliers = (r.Suppliers ?? []).Add(m.Donor) } });
            }
            events.Add(new($"{date:yyyyMMdd}/arms/{m.War}/{m.Donor}/{m.Recipient}", "arms_delivery", date,
                m.Recipient, null, m.Proxy ? "Foreign sponsorship" : "Military aid arrived",
                m.DefenceOnly ? "Defensive equipment and training" : "Equipment and supplies", null, PartnerCountryId: m.Donor));
        }
        foreach (var war in state.Disputes.Where(w => w.PeaceOn == date.AddDays(-1) && w.DomesticOpposition == null))
        {
            var client = war.Initiator == war.SideA ? war.SideB : war.SideA;
            var rival = client == war.SideB ? war.SideA : war.SideB;
            foreach (var id in (war.Partners ?? []).Where(p => p.Ally == client && p.LeftOn == null).Select(p => p.CountryId)
                .Concat(war.Chronicle?.Agreement?.Guarantors ?? [])
                .Concat(old.Missions.Where(m => m.War == (war.ActiveWarId ?? war.Id) &&
                    m.Recipient == client && m.Delivered).Select(m => m.Donor)).Distinct())
            {
                if (id == client || id == rival || barred?.Contains(id) == true || !forces.TryGetValue(id, out var sponsor) ||
                    sponsor.Readiness < 40 || sponsor.Governance?.CanAuthorize == false ||
                    wars.Any(w => w.Opposes(id, client, date))) continue;
                assurances.RemoveAll(a => a.Sponsor == id && a.Protected == client && a.Against == rival);
                assurances.Add(new(id, client, rival, date, date.AddYears(5), sponsor.Readiness / 100));
                events.Add(new($"{date:yyyyMMdd}/guarantee/{war.Id}/{id}", "peace_guarantee", date, client, null,
                    "Postwar security assurance", "Five-year commitment", null, PartnerCountryId: id));
            }
        }
        if (date.Day == 1 && wars.Length > 0)
        {
            topology ??= new(scenario);
            var controllers = ArmyFormations.Controllers(state);
            string? Owner(string region) => controllers.GetValueOrDefault(region) ?? topology.Home(region);
            var pairs = BilateralDiplomacy.IndexDisputes(state.Disputes,
                scenario.Security!.Disputes.Where(d => d.Modeled).Select(d => d.Id).ToHashSet(StringComparer.Ordinal));
            double Ties(string a, string b) => BilateralDiplomacy.Score(a, b,
                BilateralDiplomacy.Opening(scenario.Security, a, b),
                pairs.GetValueOrDefault(BilateralDiplomacy.Key(a, b)), state.DiplomaticRelations).FromFirst;
            bool Allied(string a, string b) => (state.DefensePacts ?? []).Any(p => p.DissolvedOn == null &&
                p.Since <= date && p.Members.Contains(a) && p.Members.Contains(b));
            var cooperating = wars.Where(w => w.Initiator != null && w.Chronicle?.Operation?.Partner != null)
                .SelectMany(w => CampaignViability.Partners(w, w.Initiator!).Select(id => (w.Initiator, id)))
                .ToLookup(x => x.Initiator!, x => x.id);
            // Build current land adjacency once for the monthly donor search.
            var neighbors = new Dictionary<string, HashSet<string>>();
            foreach (var country in scenario.Countries)
                foreach (var region in country.Regions)
                {
                    if (Owner(region.Id) is not { } home) continue;
                    foreach (var border in topology.Neighbors(region.Id))
                        if (Owner(border) is { } next && home != next)
                        {
                            if (!neighbors.TryGetValue(home, out var set)) neighbors[home] = set = [];
                            set.Add(next);
                        }
                }
            bool Adjacent(string a, string b) => neighbors.GetValueOrDefault(a)?.Contains(b) == true;
            var calls = new List<(DisputeState War, string Recipient, double Priority)>();
            var campaigns = wars.Where(w => w.DomesticOpposition == null && !WarStrategyCalendar.Paused(w) &&
                !CeasefireNegotiations.General(w, state.CeasefireOffers, date)).ToArray();
            var load = campaigns.SelectMany(w => w.Members().Select(p => p.CountryId).Append(w.SideA).Append(w.SideB))
                .CountBy(id => id).ToDictionary();
            foreach (var w in campaigns)
            {
                var key = w.ActiveWarId ?? w.Id;
                foreach (var b in w.Battles.Where(b => b.ClosedOn == null && b.OpenedOn <= date &&
                    b.Line is { Intensity: > .45 } && !b.Suspended && !(b.CeasefireUntil > date)))
                {
                    var seen = new HashSet<string>();
                    foreach (var region in topology.Neighbors(b.RegionId))
                    {
                        var neutral = Owner(region);
                        if (neutral == null || w.Involves(neutral, date) || !forces.ContainsKey(neutral) || !seen.Add(neutral)) continue;
                        if (RandomEventCalendar.Sample(scenario.EventSeed, date, key, "spill/" + neutral + b.RegionId) >= .04 * b.Line!.Intensity) continue;
                        var actor = w.Initiator ?? w.SideA;
                        incidents.Add(new(neutral, actor, date, 1)
                        {
                            War = new(w.Id, w.WarSince!.Value),
                            Region = region,
                            Across = b.RegionId
                        });
                        events.Add(new($"{date:yyyyMMdd}/spill/{w.Id}/{neutral}/{b.Id}", "border_incident", date, neutral,
                            region, "Border incident", "Fighting spilled across a neutral border", null, PartnerCountryId: actor));
                    }
                }
                foreach (var id in new[] { w.SideA, w.SideB })
                    if (forces.TryGetValue(id, out var f))
                        calls.Add((w, id, Need(w, id, f.Sustainment, load.GetValueOrDefault(id))));
            }
            foreach (var (w, recipient, _) in calls.OrderByDescending(c => c.Priority)
                .ThenBy(c => c.War.Id, StringComparer.Ordinal).ThenBy(c => c.Recipient, StringComparer.Ordinal))
            {
                var key = w.ActiveWarId ?? w.Id;
                if (WarStrategyCalendar.Mandate(w.Chronicle?.Strategy, recipient, true)?.Limits?.Directive?.Aid == "domestic") continue;
                var opponent = recipient == w.SideA ? w.SideB : w.SideA;
                var response = w.Responsibility;
                var defensive = response?.Defender == recipient && response.Severity >= .5;
                var survival = defensive && CampaignAims.Existential(response!.Goal);
                var aggressor = response?.Attacker == recipient && response.Severity >= .5;
                var client = Book(recipient);
                if (forces[recipient].ActivePersonnel is not > 0 || client.InTraining > .035 * forces[recipient].ActivePersonnel) continue;
                var candidates = forces.Values.Where(f => !w.Involves(f.CountryId) && f.ActivePersonnel > 10000 &&
                    barred?.Contains(f.CountryId) != true &&
                    f.Readiness >= 40 && f.Governance?.CanAuthorize != false && f.ApprovedMonthlyBudget > 0 &&
                    !wars.Any(x => x.Opposes(f.CountryId, recipient, date)) && !missions.Any(m => m.Donor == f.CountryId &&
                        (m.War == key || m.Recipient == opponent || m.Departure == date ||
                            wars.Any(other => other.Opposes(m.Recipient, recipient, date)))))
                    .Select(f => (Force: f, Ally: Allied(f.CountryId, recipient) || cooperating[f.CountryId].Contains(recipient), Ties: Ties(f.CountryId, recipient),
                        Rival: Ties(f.CountryId, opponent)))
                    .Where(x => !Allied(x.Force.CountryId, opponent) &&
                        (!aggressor || !response!.Coalition.Contains(x.Force.CountryId) && x.Ties >= 45 &&
                            x.Rival <= -40 && x.Force.CountryId != response.Defender) &&
                        (x.Ally && x.Ties >= 0 || defensive && response!.Coalition.Contains(x.Force.CountryId) &&
                            (x.Ties >= (survival ? 15 : 30) || x.Ties >= 0 && Adjacent(x.Force.CountryId, recipient)) &&
                            x.Ties + 20 >= x.Rival ||
                            x.Ties >= 42 && x.Rival < -15 || x.Rival <= -65 && x.Ties >= 10))
                    .OrderByDescending(x => (x.Ally ? 40 : 0) + x.Ties - x.Rival + x.Force.Readiness * .25 +
                        (defensive ? Adjacent(x.Force.CountryId, recipient) ? 48 :
                            Adjacent(x.Force.CountryId, opponent) ? 20 : 0 : 0))
                    .ThenBy(x => x.Force.CountryId, StringComparer.Ordinal).Take(2).ToArray();
                foreach (var c in candidates)
                {
                    var id = c.Force.CountryId;
                    var donor = Book(id);
                    if (donor.Alert >= 2 && !cooperating[id].Contains(recipient) || donor.ReserveKits < 100 || donor.Stock.SmallArms < .35 * donor.Target.SmallArms) continue;
                    var proxy = !c.Ally && c.Rival <= -40;
                    if (RandomEventCalendar.Sample(scenario.EventSeed, date, key, "sponsor/" + id + recipient) >
                        (survival ? .78 : proxy ? .57 : c.Ally ? .66 : defensive ? .48 : .23) * (1 - .16 * client.Alert)) continue;
                    var adjacent = Adjacent(id, recipient);
                    var strain = Math.Clamp(.22 * load.GetValueOrDefault(id) + .36 * donor.TransportLoad +
                        .18 * missions.Count(m => m.Donor == id && !m.Delivered), 0, .90);
                    var route = (adjacent ? 5 : 20 + (int)(16 * (1 - donor.FuelCoverage))) + (int)(21 * strain);
                    var share = (proxy ? .025 : .015) * (1 - strain);
                    var kits = Math.Min((int)(donor.ReserveKits * .08), (int)(forces[recipient].ActivePersonnel!.Value * .025));
                    var (balance, cargo, shells) = AmmunitionLedger.Pledge(donor,
                        AmmunitionLedger.Reserved(forces[id].DeploymentSupply), Plan(id),
                        donor.Stock.Scale(share).Limit(client.Target.Scale(.09)));
                    var volunteers = proxy ? Math.Min(kits / 10, Math.Max(0, (c.Force.Reserves ?? 0) / 150 - donor.PersonnelAbroad)) : 0;
                    var trainees = Math.Min(kits / 5, Math.Max(0, (forces[recipient].ActivePersonnel ?? 0) / 60 - client.InTraining));
                    if (kits <= 0) continue;
                    Set(id, balance with
                    {
                        ReserveKits = donor.ReserveKits - kits,
                        PersonnelAbroad = donor.PersonnelAbroad + volunteers
                    });
                    client = client with { InTraining = client.InTraining + trainees };
                    Set(recipient, client);
                    missions.Add(new(key, id, recipient, date, date.AddDays(route), date.AddDays(route + 90),
                        cargo, kits, volunteers, trainees, Compatibility(scenario.Security!.EquipmentEstimates?.GetValueOrDefault(id),
                            scenario.Security.EquipmentEstimates?.GetValueOrDefault(recipient), c.Ally), !proxy, proxy)
                    {
                        Shells = shells,
                        PartsCompatibility = Compatibility(scenario.Security.EquipmentEstimates?.GetValueOrDefault(id),
                            scenario.Security.EquipmentEstimates?.GetValueOrDefault(recipient), c.Ally, parts: true)
                    });
                }
            }
        }
        return state with
        {
            Defense = [.. state.Defense.Select(f => forces[f.CountryId])],
            Disputes = disputes,
            WarRelations = new(missions.ToImmutable(), [.. assurances], [.. incidents])
        };
    }
}
