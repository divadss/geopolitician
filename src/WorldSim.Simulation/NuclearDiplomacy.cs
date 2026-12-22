using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class NuclearDiplomacy(Scenario scenario, SecurityDefinition rules)
{
    private readonly Dictionary<string, CountryDefinition> _countries = scenario.Countries.ToDictionary(item => item.Id);
    private readonly HashSet<string> _participants = (scenario.History?.NuclearPolicies ?? new Dictionary<string, NuclearPolicy>())
        .Where(item => item.Value.PublicStatus is "Declared nuclear-weapon state" or "Publicly demonstrated nuclear capability")
        .Select(item => item.Key).Concat((rules.NuclearReserves ?? []).Select(item => item.CountryId)).ToHashSet(StringComparer.Ordinal);

    public double Expense(DefenseState force, NuclearPosition position)
    {
        if (position.Posture == "No government") return 0;
        var operating = force.Composition?.Services.Sum(service => service.Operations ?? 0) ?? 0;
        var remaining = Math.Max(0, operating - (force.Travel?.LastMonth.Total ?? 0) -
            (force.DeploymentSupply?.LastMonthSpending ?? 0));
        var share = _participants.Contains(force.CountryId) ? .08 : 0;
        if (position.Posture == "Seek agreements") share += .002;
        share += Math.Min(.002, position.Treaties.Count(Binding) * .0003);
        return Math.Min(remaining, operating * share);
    }

    // A small part of an already settled policy allocation can fund emergency civilian care.
    // The donor entry is a breakdown of the original expense, never a second treasury charge.
    public static SecurityState DeliverRelief(SecurityState state, Scenario scenario, WorldState previous,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (state.NuclearAffairs is not { Emergencies.Length: > 0 } affairs ||
            state.CivilianCasualties is not { Length: > 0 } casualties) return state;
        var rates = previous.Currencies.ToDictionary(item => item.Id, item => item.UnitsPerDollar);
        var hosts = affairs.Emergencies.Select(item => item.CountryId).ToHashSet();
        var donors = scenario.Countries.Where(country => !hosts.Contains(country.Id) &&
            affairs.Countries[country.Id].Posture is "Seek agreements" or "Diplomatic engagement")
            .Select(country => (country.Id, Funds: affairs.Countries[country.Id].PolicySpending * .1 / rates[country.CurrencyId]))
            .Where(item => item.Funds > 0).ToArray();
        const double unitCost = .001; // Fictional estimate in millions of USD per completed treatment.
        var total = donors.Sum(item => item.Funds);
        var remaining = Math.Floor(total / unitCost);
        long treated = 0;
        var emergencies = affairs.Emergencies.ToBuilder();
        for (var index = 0; index < emergencies.Count; index++)
        {
            var emergency = emergencies[index];
            var queue = casualties.FirstOrDefault(row => row.RegionId == emergency.RegionId);
            if (queue is null || queue.AwaitingCare == 0) continue;
            var count = (long)Math.Min(remaining, Math.Min(queue.AwaitingCare, Math.Ceiling(40 * emergency.Burden)));
            if (count == 0) continue;
            remaining -= count;
            treated += count;
            casualties = casualties.Replace(queue, queue with
            {
                AwaitingCare = queue.AwaitingCare - count,
                LastMonthTreated = queue.LastMonthTreated + count
            });
            emergencies[index] = emergency with { LastMonthReliefTreatments = count };
            events.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}-emergency_relief-{emergency.RegionId}"),
                "emergency_relief", date, emergency.CountryId, emergency.RegionId, "International medical relief delivered",
                FormattableString.Invariant($"International assistance funded {count:N0} treatments."), emergency.CauseId));
        }
        if (treated == 0) return state;
        var policies = affairs.Countries.ToBuilder();
        foreach (var donor in donors)
            policies[donor.Id] = policies[donor.Id] with
            { ReliefContribution = policies[donor.Id].PolicySpending * .1 * (treated * unitCost / total) };
        return state with
        {
            CivilianCasualties = casualties,
            NuclearAffairs = affairs with
            { Countries = policies.ToImmutable(), Emergencies = emergencies.ToImmutable() }
        };
    }

    public static (double A, double B) Restraint(NuclearAffairs? affairs, DisputeState dispute, EscalationReview? review)
    {
        if (affairs?.SettledMonth is null || dispute.DomesticOpposition is not null ||
            !affairs.Countries.TryGetValue(dispute.SideA, out var a) || !affairs.Countries.TryGetValue(dispute.SideB, out var b))
            return default;
        var consultations = affairs.Crises.Any(item => item.DisputeId == dispute.Id && item.ResolvedOn is null);
        var agreements = a.Treaties.Count(left => Binding(left) && b.Treaties.Any(right => left.Id == right.Id && Binding(right)));
        return (Cost(a, b, review?.ViewedByA), Cost(b, a, review?.ViewedByB));

        double Cost(NuclearPosition observer, NuclearPosition partner, EscalationAssessment? assessment)
        {
            var backing = Math.Max(0, 30 * partner.AssuranceConfidence - (assessment?.PoliticalCost ?? 0));
            if (backing == 0 && !(assessment?.PoliticalCost > 0) && !consultations) return 0;
            return backing + Math.Min(6, agreements * 2) + (consultations ? 10 : 0) +
                (observer.Posture == "Seek agreements" ? 5 : 0) + observer.Concern * .05;
        }
    }

    private static bool Binding(TreatyParticipation treaty) => treaty.Status.StartsWith("Party ·", StringComparison.Ordinal) ||
        treaty.Status is "In force" or "Acceded" or "Ratified";

    public NuclearAffairs Open()
    {
        var countries = ImmutableDictionary.CreateBuilder<string, NuclearPosition>(StringComparer.Ordinal);
        foreach (var country in scenario.Countries)
        {
            var id = country.Id;
            var posture = _participants.Contains(id) ? "Maintain commitments" : "Diplomatic engagement";
            var agreements = ImmutableArray.CreateBuilder<TreatyParticipation>();
            if (scenario.History is { } history)
            {
                if (history.NuclearPolicies.TryGetValue(id, out var policy))
                    agreements.Add(new("npt", "Non-Proliferation Treaty", policy.NptStatus));
                if (history.Ctbt is { } ctbt)
                    agreements.Add(new("ctbt", "Comprehensive Nuclear-Test-Ban Treaty",
                        ctbt.Parties.GetValueOrDefault(id)?.Status ?? "No deposit recorded"));
                foreach (var zone in history.NuclearFreeZones?.Zones ?? [])
                    if (zone.Parties.TryGetValue(id, out var participation))
                        agreements.Add(new(zone.Id, zone.Name, participation.Status));
            }
            var axes = country.Institutions?.Practice.Axes;
            var support = 35 + (axes?.InternationalOpenness ?? 50) * .28 + (axes?.CivilLiberties ?? 50) * .15;
            countries.Add(id, new(id, posture, _participants.Contains(id) ? 25 : 12, support, 0, 0, false,
                agreements.ToImmutable(), 0));
        }
        return new(countries.ToImmutable(), [], []);
    }

    // One world-wide news draw, regardless of the number of simultaneous wars.
    // The frequency is a game assumption, not a forecast.
    internal const double MonthlyReportChance = .0001;

    private NuclearCrisisReport? Report(SecurityState state, NuclearAffairs old, DateOnly date,
        IReadOnlyDictionary<string, CountryState> governments)
    {
        if (scenario.Id != "world-2000" || !scenario.GlobalCalibration) return null;

        // Use the last settled domestic indicators of the same participant.
        bool InCrisis(string id) => _participants.Contains(id) &&
            governments.TryGetValue(id, out var country) && country.Institutions?.HasState == true &&
            country.Politics?.Power is { CrisisMonths: >= 3, Stability: < 25 } &&
            (country.EconomyReport?.AnnualGrowth <= -.10 ||
             country.Budget is { PaymentArrears: > 0, BorrowingLimit: 0 } ||
             country.Safety?.SenseOfSafety < 25 && country.GovernmentSupport < 25);

        var eligible = state.Disputes.Where(d => d.DomesticOpposition == null && d.SideA != d.SideB &&
            d.WarSince < date && d.PeaceOn == null && (InCrisis(d.SideA) || InCrisis(d.SideB)) &&
            old.Reports?.Any(r => !r.DiplomaticAlert && r.DisputeId == d.Id && r.WarSince == d.WarSince) != true)
            .OrderBy(d => d.Id, StringComparer.Ordinal).ToArray();
        if (eligible.Length == 0) return null;
        var key = string.Join("|", eligible.Select(d => FormattableString.Invariant($"{d.Id}/{d.WarSince:yyyyMMdd}")));
        var draw = RandomEventCalendar.Sample(scenario.EventSeed, date, "humanitarian-news", key);
        if (draw >= MonthlyReportChance) return null;
        var episode = eligible[(int)(draw / MonthlyReportChance * eligible.Length)];
        return new(FormattableString.Invariant($"{date:yyyyMMdd}/nuclear_crisis_report/{episode.Id}"),
            episode.Id, episode.WarSince!.Value, date, episode.SideA, episode.SideB);
    }

    // A fictional political outcome, evaluated once per interstate war episode.
    private IEnumerable<NuclearCrisisReport> SurvivalReports(SecurityState state, NuclearAffairs old, DateOnly date,
        IReadOnlyDictionary<string, CountryState> governments)
    {
        if (scenario is not { Id: "world-2000", GlobalCalibration: true } ||
            state.Occupations is not { Length: > 0 } occupations) yield break;

        var claims = occupations.Where(o => o.Since < date && o.CessionOn == null && _participants.Contains(o.Sovereign))
            .ToLookup(o => (o.DisputeId, o.WarId));
        if (claims.Count == 0) yield break;
        var sovereigns = (state.Administration ?? []).Where(a => a.Sovereign != null && a.EffectiveOn < date)
            .ToDictionary(a => a.RegionId, a => a.Sovereign);
        foreach (var d in state.Disputes.OrderBy(d => d.Id, StringComparer.Ordinal))
        {
            if (d.WarSince is not { } since || since >= date || d.PeaceOn != null ||
                d.DomesticOpposition != null || d.SideA == d.SideB ||
                old.Reports?.Any(r => r.DisputeId == d.Id && r.WarSince == since && r.UsedBy != null) == true) continue;

            var threats = claims[(d.Id, d.ActiveWarId ?? d.Id)].Where(o => o.Since >= since &&
                (o.Sovereign == d.SideA && o.Controller == d.SideB || o.Sovereign == d.SideB && o.Controller == d.SideA))
                .GroupBy(o => o.Sovereign).OrderBy(g => g.Key, StringComparer.Ordinal);
            var threatened = threats.FirstOrDefault(AtRisk);
            if (threatened != null)
                yield return new(FormattableString.Invariant($"{date:yyyyMMdd}/nuclear_use/{d.Id}"),
                    d.Id, since, date, d.SideA, d.SideB, UsedBy: threatened.Key);
        }

        bool AtRisk(IGrouping<string, RegionalOccupation> group)
        {
            if (!governments.TryGetValue(group.Key, out var country) || country.Institutions?.HasState != true) return false;
            // Opening weights keep displacement from hiding a loss of territorial control.
            var occupied = group.Select(o => o.RegionId).ToHashSet(StringComparer.Ordinal);
            long total = 0, lost = 0;
            foreach (var nation in scenario.Countries)
                foreach (var region in nation.Regions)
                {
                    if ((sovereigns.GetValueOrDefault(region.Id) ?? nation.Id) != country.Id) continue;
                    total += region.Population;
                    if (occupied.Contains(region.Id)) lost += region.Population;
                }
            return lost > 0 && (lost * 2 >= total || CivicContinuity.AuthorityAtRisk(country));
        }
    }

    public NuclearAffairs Close(SecurityState state, IReadOnlyDictionary<string, CountryState> governments,
        DateOnly month, ImmutableArray<WorldEvent>.Builder events)
    {
        var old = state.NuclearAffairs ?? Open();
        if (old.SettledMonth >= month) return old;
        var date = month.AddMonths(1);
        var emergencies = old.Emergencies.Select(item => item.On >= month ? item : item with { Burden = item.Burden * .96, LastMonthReliefTreatments = 0 })
            .Where(item => item.Burden >= .01).ToImmutableArray();
        CivilEmergency? current = null;
        if (scenario.GlobalCalibration && old.Crises.Any(c => c.ResolvedOn == null))
        {
            // An emergency requires documented civilian hardship during an open diplomatic crisis.
            // Diplomacy alone never creates casualties or an incident.
            var unresolved = old.Crises.Where(c => c.ResolvedOn == null).Select(c => c.DisputeId).ToHashSet();
            var affected = state.Disputes.Where(d => unresolved.Contains(d.Id) && d.PeaceOn == null)
                .SelectMany(d => d.Battles).Select(b => b.RegionId).ToHashSet();
            foreach (var ledger in state.CivilianCasualties ?? [])
            {
                if (!affected.Contains(ledger.RegionId) || ledger.AwaitingCare < 100 ||
                    emergencies.Any(e => e.RegionId == ledger.RegionId)) continue;
                var region = ledger.RegionId;
                var owner = scenario.Countries.FirstOrDefault(c => c.Regions.Any(r => r.Id == region));
                if (owner == null) continue;
                var population = owner.Regions.First(r => r.Id == region).Population;
                var burden = Math.Min(1, ledger.AwaitingCare * 1000d / Math.Max(1L, population));
                if (burden < .1) continue;
                var cause = $"{date:yyyyMMdd}/civil_emergency/{region}";
                events.Add(new(cause, "civil_emergency", date, owner.Id, region, "Civilian health emergency",
                    FormattableString.Invariant($"{ledger.AwaitingCare:N0} people are awaiting treatment during the crisis."),
                    old.Crises.First(c => c.ResolvedOn == null &&
                        state.Disputes.Any(d => d.Id == c.DisputeId && d.Battles.Any(b => b.RegionId == region))).EventId));
                var emergency = new CivilEmergency(region, owner.Id, cause, date, burden);
                emergencies = emergencies.Add(emergency);
                if (current == null || current.Burden < burden) current = emergency;
            }
        }
        var fresh = current ?? emergencies.FirstOrDefault(item => item.On >= month && item.On < date &&
            !item.CauseId.Contains("/civil_emergency/", StringComparison.Ordinal));
        var crises = old.Crises.ToDictionary(item => item.DisputeId);
        var news = SurvivalReports(state, old, date, governments).ToList();
        if (news.Count == 0 && Report(state, old, date, governments) is { } bulletin) news.Add(bulletin);
        // Only a confirmed use can trigger a single response. Never react to a warning
        // or recursively react to the response. Both reports use the same crisis settlement.
        foreach (var first in news.Where(r => r.UsedBy != null).ToArray())
        {
            var id = first.CountryA == first.UsedBy ? first.CountryB : first.CountryA;
            if (!_participants.Contains(id) || !governments.TryGetValue(id, out var country) ||
                country.Institutions?.HasState != true || state.Defense.FirstOrDefault(f => f.CountryId == id)
                    is not { Composition: { } roster } force || force.Governance?.CanAuthorize == false ||
                !ArmyFormations.For(roster).Any(g => g.Branch == MilitaryBranch.Navy && g.Personnel > 0)) continue;
            var capability = NavalCapabilities.Read(rules, force, date);
            if (Roll(first.DisputeId, "sea response", date) < capability.SecondStrike * .55)
                news.Add(first with { UsedBy = id, EventId = first.EventId + "/response" });
        }
        var reports = old.Reports;
        foreach (var item in news)
        {
            reports = (reports ?? []).Add(item);
            var prior = crises.GetValueOrDefault(item.DisputeId);
            var confirmed = item.UsedBy != null;
            var actor = item.UsedBy ?? item.CountryA;
            events.Add(new(item.EventId, confirmed ? "nuclear_use" : "nuclear_crisis_report", date, actor, null,
                confirmed ? "Nuclear use confirmed" : "Nuclear bombing reported",
                item.EventId.EndsWith("/response", StringComparison.Ordinal) ? "A sea-based nuclear response was confirmed." :
                confirmed ? "Foreign occupation threatened the state's survival. Emergency international talks begin." :
                    "Emergency consultations begin. Medical services face extra demand in both countries.",
                prior is { ResolvedOn: null } ? prior.EventId : null,
                PartnerCountryId: actor == item.CountryA ? item.CountryB : item.CountryA));
            crises[item.DisputeId] = new(item.DisputeId, item.EventId, date, "Emergency international session");
        }
        // Simultaneous emergencies share a single global market shock.
        var report = news.FirstOrDefault();
        // An international bulletin concerns diplomacy and civilian anxiety only.
        // It never asserts a launch, invents a physical incident or creates casualties.
        NuclearCrisisReport? alert = null;
        if (scenario.GlobalCalibration && report == null)
        {
            foreach (var episode in state.Disputes.OrderBy(d => d.Id, StringComparer.Ordinal))
            {
                if (episode.WarSince is not { } since || since >= date || episode.PeaceOn != null ||
                    episode.DomesticOpposition != null ||
                    crises.GetValueOrDefault(episode.Id) is not { ResolvedOn: null } crisis ||
                    reports?.Any(r => r.DisputeId == episode.Id && r.WarSince == since) == true ||
                    RandomEventCalendar.Sample(scenario.EventSeed, date, "diplomatic-bulletin", episode.Id) >= .01) continue;
                var id = $"{date:yyyyMMdd}/strategic_crisis_report/{episode.Id}";
                alert = new(id, episode.Id, since, date, episode.SideA, episode.SideB, true);
                reports = (reports ?? []).Add(alert);
                events.Add(new(id, "strategic_crisis_report", date, episode.SideA, null,
                    "Intercontinental missile crisis", "Diplomatic consultations continue. No launch has been confirmed.",
                    crisis.EventId, PartnerCountryId: episode.SideB));
                break;
            }
        }
        var pressures = new Dictionary<string, double>();
        var providers = new Dictionary<string, double>();
        foreach (var guarantee in rules.Guarantees ?? [])
            if (guarantee.Since <= date && !(guarantee.Until <= date))
                Backing(guarantee.Provider, guarantee.Recipient, guarantee.Credibility);
        foreach (var agreement in DefensePact.Current(scenario.History, state))
        {
            if (agreement.Since > date) continue;
            foreach (var provider in agreement.Providers.Where(_participants.Contains))
                foreach (var recipient in agreement.Recipients)
                    Backing(provider, recipient, DefensePact.Covers(agreement)
                        ? (state.DefensePacts?.FirstOrDefault(p => p.Id == agreement.Source)?.Credibility ?? 75) / 100 : .45);
        }
        foreach (var dispute in state.Disputes)
        {
            if (dispute.DomesticOpposition is not null) continue;
            var a = dispute.SideA;
            var b = dispute.SideB;
            var relevant = _participants.Contains(a) || _participants.Contains(b) || providers.ContainsKey(a) || providers.ContainsKey(b);
            var prior = crises.GetValueOrDefault(dispute.Id);
            if (!relevant && prior is null) continue;
            var incident = fresh is not null && state.StrategicHistory?.Any(r => r.EventId == fresh.CauseId &&
                r.Incident.DisputeId == dispute.Id) == true;
            var risk = dispute.Escalation is { Length: > 0 } reviews
                ? Math.Max(reviews[^1].ViewedByA.Risk, reviews[^1].ViewedByB.Risk) : 0;
            var tension = dispute.PeaceOn is not null ? 0 : Math.Max(risk, -Math.Min(dispute.AttitudeA, dispute.AttitudeB));
            if (prior is { ResolvedOn: null } ongoing)
            {
                var age = date.DayNumber - ongoing.OpenedOn.DayNumber;
                if (alert?.DisputeId != dispute.Id && (dispute.PeaceOn is not null || age >= 180 || age >= 60 && (tension < 40 ||
                    old.Countries[a].Posture == "Seek agreements" && old.Countries[b].Posture == "Seek agreements")))
                {
                    crises[dispute.Id] = ongoing with { ResolvedOn = date };
                    Publish("crisis_closed", dispute.Id, a, "Emergency consultations conclude", dispute.Name, ongoing.EventId);
                }
            }
            else if (incident || relevant && tension >= 48 && (prior?.ResolvedOn is not { } last || date.DayNumber - last.DayNumber >= 365)
                && Roll(dispute.Id, "crisis", date) < (tension - 40) / 1200)
            {
                var response = incident ? "Emergency international session" : Roll(dispute.Id, "response", date) < .5
                    ? "Mediation after a diplomatic dispute" : "Talks over a treaty compliance allegation";
                var cause = Publish("crisis_opened", dispute.Id, a, response, dispute.Name, incident ? fresh!.CauseId : null);
                crises[dispute.Id] = new(dispute.Id, cause, date, response);
            }
            var pressure = crises.GetValueOrDefault(dispute.Id) is { ResolvedOn: null } ? 85 : tension * .55;
            pressures[a] = Math.Max(pressure, pressures.GetValueOrDefault(a));
            pressures[b] = Math.Max(pressure, pressures.GetValueOrDefault(b));
        }

        var active = crises.Values.FirstOrDefault(item => item.ResolvedOn is null);
        var emergencyPressure = report != null ? .18 : current != null ? .018 + .012 * current.Burden : fresh != null ? .18 : 0;
        var shock = Math.Max(old.MarketShock * .72, Math.Max(emergencyPressure, alert != null ? .03 : active is not null ? .018 : 0));
        if (shock < .001) shock = 0;
        var marketCause = report?.EventId ?? fresh?.CauseId ?? alert?.EventId ?? (shock > .018 ? old.MarketCause : active?.EventId ?? old.MarketCause);
        if (report != null || fresh != null)
            Publish("economic_shock", report?.DisputeId ?? fresh!.RegionId, report?.UsedBy ?? report?.CountryA ?? fresh!.CountryId,
                "International trade and credit contract",
                "The humanitarian emergency disrupted cross-border deliveries, credit and travel.", report?.EventId ?? fresh!.CauseId);

        var positions = old.Countries.ToBuilder();
        foreach (var (id, definition) in _countries)
        {
            var previous = old.Countries[id] with { ReliefContribution = 0, PolicySpending = 0 };
            var government = governments[id];
            if (government.Institutions?.HasState == false)
            {
                positions[id] = previous with
                {
                    Posture = "No government",
                    ApprovalChange = 0,
                    Demonstrations = false,
                    AssuranceConfidence = 0,
                    PolicySpending = 0
                };
                continue;
            }
            var axes = government.Institutions?.Practice.Axes;
            var liberty = axes?.CivilLiberties ?? 50;
            var openness = axes?.InternationalOpenness ?? 50;
            var platform = PartyPlatform.ForGovernment(definition, government, date)?.SocialProgress ?? axes?.SocialProgress ?? 50;
            var burden = emergencies.Where(item => item.CountryId == id).Sum(item => item.Burden);
            if (news.Count > 0 && news.Any(item => item.Concerns(id))) burden += 1;
            var foreignAlert = state.Defense.Where(f => f.Sustainment?.Alert > 0 &&
                state.Disputes.Any(w => w.Opposes(id, f.CountryId))).Select(f => f.Sustainment!.Alert).DefaultIfEmpty().Max();
            var concern = Blend(previous.Concern, 10 + 7 * foreignAlert + pressures.GetValueOrDefault(id) + 60 * burden + shock * 200, .38);
            var support = Blend(previous.DisarmamentSupport, 23 + openness * .22 + liberty * .18 + concern * .5 + platform * .17, .2);
            var elected = old.SettledMonth is not null && previous.GovernmentTerm != government.GovernmentTerm;
            var mandate = Math.Min(5, previous.Treaties.Count(Binding)) + support * .5 + platform * .2 + openness * .2 + government.GovernmentSupport * .1;
            var posture = previous.Posture;
            if (previous.LastDecision is null || previous.Posture == "No government" || elected || month.Month is 3 or 6 or 9 or 12 || concern > 60)
                posture = government.Assembly?.Caretaker == true ? "Maintain commitments"
                    : concern > 55 || mandate >= 57 ? "Seek agreements"
                    : mandate < 38 ? "Review commitments" : "Diplomatic engagement";
            var protest = concern >= 43 && support >= 53 && Roll(id, "demonstrations", date) < .15 + liberty / 150;
            var approval = Math.Clamp((posture == "Seek agreements" ? .012 : -.025) * Math.Max(0, concern - 25)
                - (protest ? 1.8 : 0) - burden, -5, .6);
            if (protest && !previous.Demonstrations)
                Publish("demonstration", id, id, "Public demonstrations for disarmament",
                    "Rising concern prompted peaceful rallies and reduced government support.", marketCause);
            var treaties = previous.Treaties;
            if (government.Assembly?.Caretaker != true && (month.Month == 12 || elected) &&
                scenario.History?.NuclearPolicies.GetValueOrDefault(id)?.PublicStatus != "No separate public policy")
                treaties = ReviewTreaties(previous, posture, mandate, date, events);
            positions[id] = previous with
            {
                Concern = concern,
                DisarmamentSupport = support,
                Posture = posture,
                ApprovalChange = approval,
                Demonstrations = protest,
                Treaties = treaties,
                GovernmentTerm = government.GovernmentTerm,
                AssuranceConfidence = providers.GetValueOrDefault(id),
                LastDecision = posture != previous.Posture || previous.LastDecision is null || elected ? date : previous.LastDecision
            };
        }
        if (month.Month % 6 == 0) ReviewAccords(positions, governments, state, date, events);
        return new(positions.ToImmutable(), [.. crises.Values], emergencies, month, shock, shock > 0 ? marketCause : null, reports);

        void Backing(string provider, string recipient, double weight)
        {
            if (provider == recipient || !governments.TryGetValue(provider, out var authority) ||
                authority.Institutions?.HasState == false) return;
            var confidence = weight * (.5 + authority.GovernmentSupport / 200) *
                (old.Countries[provider].Posture == "Review commitments" ? .65 : 1);
            providers[recipient] = Math.Max(confidence, providers.GetValueOrDefault(recipient));
        }

        string Publish(string type, string key, string country, string title, string detail, string? cause)
        {
            var id = FormattableString.Invariant($"{date:yyyy-MM-dd}-nuclear_{type}-{key}");
            events.Add(new(id, "nuclear_" + type, date, country, null, title, detail, cause));
            return id;
        }
    }

    // A modeled reciprocal agreement needs a decision from both governments.
    private void ReviewAccords(ImmutableDictionary<string, NuclearPosition>.Builder positions,
        IReadOnlyDictionary<string, CountryState> governments, SecurityState state, DateOnly date,
        ImmutableArray<WorldEvent>.Builder events)
    {
        var parties = _participants.Where(positions.ContainsKey).Order(StringComparer.Ordinal).ToArray();
        for (var i = 0; i < parties.Length; i++)
            foreach (var b in parties.Skip(i + 1))
            {
                var a = parties[i];
                var key = BilateralDiplomacy.Key(a, b);
                var id = "accord-" + key;
                var prior = positions[a].Treaties.FirstOrDefault(item => item.Id == id);
                var war = state.Disputes.Any(item => item.WarSince is not null && item.PeaceOn is null &&
                    (item.SideA == a && item.SideB == b || item.SideA == b && item.SideB == a));
                bool Ready(string country) => governments[country].Institutions?.HasState != false &&
                    governments[country].Assembly?.Caretaker != true && positions[country].Posture != "Review commitments";
                var willing = Ready(a) && Ready(b) && !war && (positions[a].Posture == "Seek agreements" ||
                    positions[b].Posture == "Seek agreements");
                var status = prior?.Status switch
                {
                    "In force" when war || (!Ready(a) || !Ready(b)) && Roll(id, "withdraw", date) < .1 => "Withdrawn",
                    "Negotiations" when !willing => "Suspended",
                    "Negotiations" when willing && Roll(id, "ratify", date) < .5 => "In force",
                    null or "Suspended" or "Withdrawn" when willing && Roll(id, "consult", date) < .055 => "Negotiations",
                    _ => null
                };
                if (status is null) continue;
                var treaty = new TreatyParticipation(id, $"Arms limitation · {_countries[a].Name} and {_countries[b].Name}", status, date);
                foreach (var party in new[] { a, b })
                {
                    var policy = positions[party];
                    positions[party] = policy with { Treaties = policy.Treaties.RemoveAll(entry => entry.Id == id).Add(treaty) };
                }
                events.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}-{id}"), "nuclear_accord", date, a, null,
                    treaty.Name, $"Bilateral agreement · {status} (simulated decision).", null));
            }
    }

    private ImmutableArray<TreatyParticipation> ReviewTreaties(NuclearPosition position, string posture, double mandate,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        var treaties = position.Treaties;
        var id = position.CountryId;
        foreach (var treaty in treaties)
        {
            if (treaty.Id.StartsWith("accord-", StringComparison.Ordinal)) continue;
            if (treaty.ChangedOn is { } last && date.DayNumber - last.DayNumber < 365) continue;
            var status = treaty.Status;
            var chance = Roll(id, treaty.Id, date);
            if (posture == "Seek agreements" && chance < .10)
                status = treaty.Status switch
                {
                    "Outside the treaty" when !_participants.Contains(id) => "Acceded",
                    "Signed" when treaty.Id == "ctbt" => "Ratified",
                    "Signed" or "Ratified" when treaty.Id != "ctbt" => "In force",
                    "No deposit recorded" or "Withdrawn" when treaty.Id != "npt" => "Signed",
                    "Withdrawn" when !_participants.Contains(id) => "Acceded",
                    _ => status
                };
            else if (posture == "Review commitments" && mandate < 32 && chance < .035 &&
                (status.StartsWith("Party ·", StringComparison.Ordinal) || status is "Acceded" or "In force" or "Ratified"))
                status = "Withdrawn";
            if (status == treaty.Status) continue;
            events.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}-treaty-{id}-{treaty.Id}"),
                "nuclear_treaty_changed", date, id, null, "Government changes a treaty commitment",
                $"{treaty.Name} · {status} (simulated decision).", null));
            return treaties.Replace(treaty, treaty with { Status = status, ChangedOn = date });
        }
        return treaties;
    }

    private double Roll(string key, string category, DateOnly date)
    {
        var seed = unchecked((uint)(scenario.EventSeed ^ date.DayNumber));
        foreach (var ch in category + "/" + key) seed = unchecked((seed ^ ch) * 16777619u);
        seed ^= seed >> 16;
        seed = unchecked(seed * 0x7feb352du);
        return (seed ^ seed >> 15) / 4294967296d;
    }

    private static double Blend(double previous, double target, double speed) =>
        Math.Clamp(previous + (Math.Clamp(target, 0, 100) - previous) * speed, 0, 100);
}
