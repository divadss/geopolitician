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

    internal static SecurityState Advance(Scenario scenario, SecurityState state, DisputeState[] wars,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        var old = state.WarRelations ?? new([], [], []);
        if (date.Day != 1 && !old.Missions.Any(m => m.Release <= date || !m.Delivered && m.Arrival <= date) &&
            !state.Disputes.Any(w => w.PeaceOn == date.AddDays(-1))) return state;
        var forces = state.Defense.ToDictionary(f => f.CountryId);
        HeavyRounds Plan(string id) => CampaignCapacityModel.Requirements(scenario.Security!.EquipmentEstimates?.GetValueOrDefault(id));
        WarReadiness Book(string id) => forces[id].Sustainment ?? WarProduction.Start(forces[id], scenario.Security!, date);
        void Set(string id, WarReadiness b) => forces[id] = forces[id] with { Sustainment = b };
        var missions = ImmutableArray.CreateBuilder<SupportMission>();
        var incidents = old.Incidents.Where(i => date.DayNumber - i.On.DayNumber <= 180).ToList();
        var assurances = old.Assurances.Where(a => a.Until >= date).ToList();
        foreach (var m in old.Missions)
        {
            var book = Book(m.Recipient);
            var active = wars.Any(w => (w.ActiveWarId ?? w.Id) == m.War && w.Involves(m.Recipient) && !w.Opposes(m.Recipient, m.Donor));
            if (m.Release <= date || !active)
            {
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
            events.Add(new($"{date:yyyyMMdd}/arms/{m.War}/{m.Donor}/{m.Recipient}", "arms_delivery", date,
                m.Recipient, null, m.Proxy ? "Foreign sponsorship" : "Military aid arrived",
                m.DefenceOnly ? "Defensive equipment and training" : "Equipment and supplies", null, PartnerCountryId: m.Donor));
        }
        foreach (var war in state.Disputes.Where(w => w.PeaceOn == date.AddDays(-1) && w.DomesticOpposition == null))
        {
            var client = war.Initiator == war.SideA ? war.SideB : war.SideA;
            var rival = client == war.SideB ? war.SideA : war.SideB;
            foreach (var id in (war.Partners ?? []).Where(p => p.Ally == client && p.LeftOn == null).Select(p => p.CountryId)
                .Concat(old.Missions.Where(m => m.War == (war.ActiveWarId ?? war.Id) &&
                    m.Recipient == client && m.Delivered).Select(m => m.Donor)).Distinct())
            {
                if (id == client || id == rival || !forces.TryGetValue(id, out var sponsor) ||
                    sponsor.Readiness < 40 || sponsor.Governance?.CanAuthorize == false) continue;
                assurances.RemoveAll(a => a.Sponsor == id && a.Protected == client && a.Against == rival);
                assurances.Add(new(id, client, rival, date, date.AddYears(5), sponsor.Readiness / 100));
                events.Add(new($"{date:yyyyMMdd}/guarantee/{war.Id}/{id}", "peace_guarantee", date, client, null,
                    "Postwar security assurance", "Five-year commitment", null, PartnerCountryId: id));
            }
        }
        if (date.Day == 1 && wars.Length > 0)
        {
            var owners = ArmyFormations.RegionOwners(scenario);
            var borders = (scenario.Security?.FormationNetwork?.Links ?? []).Where(l => !l.FleetOnly && !l.SeaCrossing)
                .SelectMany(l => new[] { (l.From, l.To), (l.To, l.From) }).ToLookup(p => p.Item1, p => p.Item2);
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
            foreach (var w in wars.Where(w => w.DomesticOpposition == null && !WarStrategyCalendar.Paused(w)))
            {
                var key = w.ActiveWarId ?? w.Id;
                foreach (var b in w.Battles.Where(b => b.ClosedOn == null && b.Line is { Intensity: > .45 } && !b.Suspended))
                {
                    foreach (var neutral in borders[b.RegionId].Select(r => owners.GetValueOrDefault(r)).OfType<string>()
                        .Distinct().Where(id => !w.Involves(id) && forces.ContainsKey(id)))
                    {
                        if (RandomEventCalendar.Sample(scenario.EventSeed, date, key, "spill/" + neutral + b.RegionId) >= .04 * b.Line!.Intensity) continue;
                        var actor = w.Initiator ?? w.SideA;
                        var count = incidents.FirstOrDefault(x => x.Country == neutral && x.Belligerent == actor)?.Count ?? 0;
                        incidents.RemoveAll(x => x.Country == neutral && x.Belligerent == actor);
                        incidents.Add(new(neutral, actor, date, count + 1));
                        events.Add(new($"{date:yyyyMMdd}/spill/{w.Id}/{neutral}/{b.Id}", "border_incident", date, neutral,
                            null, "Border incident", "Fighting spilled across a neutral border", null, PartnerCountryId: actor));
                    }
                }
                foreach (var recipient in new[] { w.SideA, w.SideB })
                {
                    var opponent = recipient == w.SideA ? w.SideB : w.SideA;
                    var client = Book(recipient);
                    if (forces[recipient].ActivePersonnel is not > 0 || client.InTraining > .035 * forces[recipient].ActivePersonnel) continue;
                    var candidates = forces.Values.Where(f => !w.Involves(f.CountryId) && f.ActivePersonnel > 10000 &&
                        f.Readiness >= 40 && f.Governance?.CanAuthorize != false && f.ApprovedMonthlyBudget > 0 &&
                        !wars.Any(x => x.Opposes(f.CountryId, recipient)) && !missions.Any(m => m.Donor == f.CountryId &&
                            (m.War == key || m.Recipient == opponent || m.Departure == date)))
                        .Select(f => (Force: f, Ally: Allied(f.CountryId, recipient) || cooperating[f.CountryId].Contains(recipient), Ties: Ties(f.CountryId, recipient),
                            Rival: Ties(f.CountryId, opponent)))
                        .Where(x => !Allied(x.Force.CountryId, opponent) && (x.Ally && x.Ties >= 0 ||
                            x.Ties >= 42 && x.Rival < -15 || x.Rival <= -65 && x.Ties >= 10))
                        .OrderByDescending(x => (x.Ally ? 40 : 0) + x.Ties - x.Rival + x.Force.Readiness * .25)
                        .ThenBy(x => x.Force.CountryId, StringComparer.Ordinal).Take(2).ToArray();
                    foreach (var c in candidates)
                    {
                        var id = c.Force.CountryId;
                        var donor = Book(id);
                        if (donor.Alert >= 2 && !cooperating[id].Contains(recipient) || donor.ReserveKits < 100 || donor.Stock.SmallArms < .35 * donor.Target.SmallArms) continue;
                        var proxy = !c.Ally && c.Rival <= -40;
                        if (RandomEventCalendar.Sample(scenario.EventSeed, date, key, "sponsor/" + id + recipient) >
                            (proxy ? .57 : c.Ally ? .66 : .23) * (1 - .16 * client.Alert)) continue;
                        var adjacent = scenario.Countries.First(x => x.Id == id).Regions.Any(r =>
                            borders[r.Id].Any(n => owners.GetValueOrDefault(n) == recipient));
                        var route = adjacent ? 5 : 20 + (int)(16 * (1 - donor.FuelCoverage));
                        var share = proxy ? .025 : .015;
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
        }
        return state with
        {
            Defense = [.. state.Defense.Select(f => forces[f.CountryId])],
            WarRelations = new(missions.ToImmutable(), [.. assurances], [.. incidents])
        };
    }
}
