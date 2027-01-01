using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class ConflictRecoveryCalendar(Scenario scenario, SecurityDefinition definition, Func<DateOnly, CalibrationParameters>? tuning = null)
{
    private readonly RegionalServicePolicies _regional = new(scenario, definition);
    private static readonly uint StatusChannel = RandomEventCalendar.Hash("service-status");
    private static readonly uint DisabilityChannel = RandomEventCalendar.Hash("service-disability");
    private readonly Dictionary<string, int> _home = scenario.Countries.SelectMany((country, index) =>
        country.Regions.Select(region => (region.Id, index))).ToDictionary(item => item.Id, item => item.index);
    private readonly Dictionary<string, long> _population = scenario.Countries.SelectMany(country => country.Regions)
        .ToDictionary(item => item.Id, item => item.Population, StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<HistoricalYearCalibration>> _history = scenario.Countries
        .Where(country => country.Historical is { Count: > 0 }).SelectMany(country => country.Regions.Select(region => (region.Id, History: country.Historical!)))
        .ToDictionary(item => item.Id, item => item.History, StringComparer.Ordinal);

    // Only the newly disembarked share takes additional exposure in the
    // existing field ledger. Offshore losses are accounted for separately.
    internal static double LandingExposure(IEnumerable<ArmyFormation> groups, string battle, DateOnly date, int deployed)
    {
        double risk = 0;
        foreach (var g in groups)
            if (g.Mission?.Lift is { Arrived: true, Landing: { } landing } lift && lift.LandingBattle == battle &&
                date.DayNumber - landing.On.DayNumber is >= 0 and < 3)
                risk += g.Personnel * landing.Exposure * (1 - (date.DayNumber - landing.On.DayNumber) / 3d);
        return 1 + Math.Clamp(risk / Math.Max(1, deployed), 0, 1.5);
    }

    internal static double FieldFatalShare(double baseline, double aid, double collapse) =>
        Math.Clamp(baseline * (1.3 - .6 * aid + .35 * collapse), 0, 1);

    internal static double Exposure(FieldFront front, BattleParticipation member) =>
        Exposure(front, member, out _);

    internal static double Exposure(FieldFront front, BattleParticipation member, out double shelling, CampaignTuning? tuning = null)
    {
        shelling = 0;
        var self = front.Side(member.Side);
        var other = member.Side == ConflictSide.A ? front.Right : front.Left;
        if (other.Engaged == 0 || self.Engaged == 0 || front.Intensity <= 0 ||
            front.Sectors.IsEmpty || self.Committed <= 0) return 0;
        var hours = 0;
        var works = 0d;
        var momentum = 0d;
        foreach (var s in front.Sectors)
        {
            hours += s.Hours;
            works += member.Side == ConflictSide.A ? s.WorksA : s.WorksB;
            momentum += member.Side == ConflictSide.A ? s.Momentum : -s.Momentum;
        }
        works /= front.Sectors.Length;
        var indirectOnly = hours == 0;
        if (indirectOnly && (front.LimitedTheatre || other.Guns <= 0 || other.Ammunition < .25 ||
            other.Rest > 0 || other.Posture is not ("Prepared offensive" or "Push forward" or "Offensive preparation"))) return 0;
        var atRisk = self.Engaged * Math.Min(1, (member.DeployedPersonnel ?? self.Committed) / (double)self.Committed);
        Span<int> sectors = front.Sectors.Length <= 64 ? stackalloc int[front.Sectors.Length] : new int[front.Sectors.Length];
        var posted = FieldOperations.Posted(front, member, sectors);
        var opposition = Math.Clamp(Math.Sqrt(other.Engaged / (double)self.Engaged), .25, 2);
        var exposure = (.75 + .35 * other.Equipment + .3 * other.Air + .2 * other.Sea + .2 * other.Recon) *
            (1 + self.Fatigue * .45 + self.Stress * .3) * (1 - .5 * works) * (1 - .25 * self.Experience);
        exposure *= 1 - .24 * (self.Report?.Protection ?? 0);
        var pressure = FieldOperations.Collapse(front, member.Side);
        var intense = front.LimitedTheatre ? 0 : Math.Max(0, front.Intensity - .5) *
            Math.Min(1, self.Engaged / 3000d) * (1 + self.Stress + self.Fatigue);
        var posture = self.Posture switch
        {
            "Prepared offensive" => 1.24,
            "Push forward" or "Break out" => 1.14,
            "Entrench" => .92,
            "Conserve" or "Offensive preparation" => .8,
            _ => 1
        };
        var risk = front.LimitedTheatre ? front.Intensity * front.Intensity :
            FieldOperations.ContactRisk(front, member.Side, posted == null ? default : sectors) * (self.Rest > 0 ? .65 : posture);
        // The sustained-contact coefficient is calibrated separately from short
        // incidents and microstates. Scale smoothly with the smaller force.
        var scale = front.LimitedTheatre ? 0 : Math.Clamp((Math.Min(self.Engaged, other.Engaged) - 1000) / 9000d, 0, 1);
        // Repeated exposure builds over three weeks of actual contact. A break
        // resets the ramp, and lightly manned incidents retain the original rate.
        var sustained = Math.Clamp((front.ConsecutiveContactDays - 1) / 21d, 0, 1);
        var density = Math.Min(1, Math.Min(self.Engaged, other.Engaged) / 15000d);
        // Density affects the additional sustained exposure, not the opening
        // hazard a second time. At full scale the increment is at most .003.
        var increment = .003 * sustained * (.82 + .18 * density * Math.Clamp(front.Intensity, 0, 1));
        // Indirect fire can still reach reserves, while direct losses depend
        // on this contingent's own assignments and their hours of contact.
        var daily = (posted ?? atRisk) * (.003 + (.0018 + increment) * scale) * opposition * risk * exposure;
        if (front.LimitedTheatre) return daily * (1 + pressure * 1.5);
        var bombardment = Math.Min(1, other.Guns * 65d / Math.Max(1, self.Engaged)) *
            (other.Report is { } battery ? .75 * battery.Ammunition[2].Balance + .25 * battery.Ammunition[3].Balance : other.Ammunition)
            * (1 - .42 * (self.Report?.CounterBattery ?? 0));
        var stalled = self.Posture == "Prepared offensive" && (other.Engaged >= self.Engaged || momentum <= 0);
        var urban = front.Urban * front.Disputed;
        var support = Math.Min(self.SupportPersonnel, Math.Max(0, self.Committed - self.Engaged));
        var rear = Math.Max(0, self.Committed - self.Engaged - support);
        var indirectRisk = atRisk * (1 + (.14 * support + .025 * rear) / Math.Max(1, self.Engaged));
        var reliefGap = 1 - Math.Clamp((self.Report?.ReservePersonnel ?? 0) / Math.Max(1d, self.Engaged * .5), 0, 1);
        var attrition = indirectRisk * .00024 * bombardment * (1 - .55 * works) *
            (1 + sustained * reliefGap * self.Fatigue * .45);
        var multiplier = 1 + intense + pressure * 2 + urban + .45 * bombardment +
            .45 * Math.Max(0, other.Air - self.Air) + (stalled ? .85 : 0);
        var severity = (tuning ?? CampaignTuning.Default).Combat;
        shelling = attrition * multiplier * severity * (indirectOnly ? .35 * front.Intensity : 1);
        var share = atRisk / self.Engaged;
        shelling += CampaignModel.ConcentratedFire(other, self, front.BattleDay, front.Intensity,
            works, hours / (double)front.Sectors.Length) * share;
        // A shallow, opposed perimeter offers fewer covered routes for rotation.
        if (front.IslandFront && !indirectOnly)
            daily *= 1 + (1 - works) * (1 + Math.Max(0, 1 - self.Delivery));
        // Defiles channel dismounted troops and supporting vehicles into
        // zones covered by the same weapons on successive approaches.
        if (front.ConstrainedApproach && !indirectOnly && other.Rest == 0 && self.Routes <= 1)
        {
            var concentration = Math.Min(1, other.Guns / Math.Max(1, front.WidthKm)) *
                other.Ammunition * (1 - .5 * self.Equipment);
            var danger = 1 + 3 * Math.Clamp(concentration, 0, 1);
            daily *= danger;
            shelling *= danger;
        }
        return (indirectOnly ? 0 : daily * multiplier * severity) + shelling;
    }

    // Crew and march reports have their own physical limit. A fallback
    // service policy's placeholder daily quota cannot create prisoners.
    internal static int CapturedOnSurrender(int removed, int casualties, int surrendered) =>
        Math.Clamp(removed - casualties, 0, surrendered);

    // Losses affect the active strength available to subsequent engagements
    // immediately. Only the final branch totals need an immutable service plan.
    private sealed class CasualtyRoster(MilitaryCompositionState opening)
    {
        internal ImmutableArray<ArmyFormation>.Builder Units { get; } = ArmyFormations.For(opening).ToBuilder();
        private readonly Dictionary<MilitaryBranch, int> removed = [];
        internal int Unavailable { get; private set; }

        internal void Charge(MilitaryBranch branch, int count)
        {
            removed[branch] = checked(removed.GetValueOrDefault(branch) + count);
            Unavailable = checked(Unavailable + count);
        }

        internal DefenseState Close(DefenseState force, DateOnly date)
        {
            var composition = opening;
            foreach (var (branch, count) in removed)
                composition = ChangeServicePersonnel(composition, branch, -count);
            var revised = force with
            {
                ActivePersonnel = force.ActivePersonnel - Unavailable,
                Composition = ArmyFormations.Apply(composition, Units, date)
            };
            return MilitaryAccounting.AccountReserveLosses(force, revised);
        }
    }

    private readonly record struct FieldMember(BattleDay Update, BattleParticipation Member);
    private readonly record struct LossTarget(ServiceLossPolicy Rule, CrewClaim? Claim, FieldMember[] Members,
        string? SeparateBattle = null);

    // A formation can have a reserve in the same province as the fight.
    // Charge only the soldiers who appeared on that country's field report.
    // Older reports without a unit roster retain the regional allocation.
    private static Dictionary<string, int>? CommittedUnits(FieldMember[] members, out Dictionary<string, int>? contact,
        Dictionary<string, int>? trapped)
    {
        Dictionary<string, int>? present = null;
        contact = null;
        foreach (var (update, member) in members)
        {
            if (update.Line?.Side(member.Side).Report is not { Units.IsDefaultOrEmpty: false } report) continue;
            present ??= new(StringComparer.Ordinal);
            foreach (var unit in report.Units)
            {
                if (unit.Country != member.CountryId || unit.Present <= 0) continue;
                present[unit.Formation] = checked(present.GetValueOrDefault(unit.Formation) + unit.Present);
                if (unit.Position is not { } position) continue;
                contact ??= new(StringComparer.Ordinal);
                contact[unit.Formation] = checked(contact.GetValueOrDefault(unit.Formation) + position.InContact(update.Line.Sectors));
                if (trapped == null) continue;
                var force = update.Line.Side(member.Side);
                for (int i = 0; i < position.Strength.Length; i++)
                    if (Collapsing(force, member.Side, update.Line.Sectors[position.First + i]))
                        trapped[unit.Formation] = checked(trapped.GetValueOrDefault(unit.Formation) + position.Strength[i]);
            }
        }
        return present;
    }

    private IEnumerable<LossTarget> LossTargets(SecurityState state, List<CrewClaim> claims, Dictionary<string, int> roster)
    {
        static bool SeveralBattles(FieldMember[] members)
        {
            for (var i = 1; i < members.Length; i++)
                if (members[i].Update.BattleId != members[0].Update.BattleId) return true;
            return false;
        }
        var updates = state.BattleUpdates.IsDefault ? [] : state.BattleUpdates;
        var byForce = updates.Where(u => u.Calculation != null)
            .SelectMany(u => (u.Participation ?? []).Select(m => new FieldMember(u, m)))
            .ToLookup(x => (x.Update.RegionId, x.Member.CountryId));
        foreach (var rule in (definition.ServiceLosses ?? []).Concat(_regional.Additional(state, roster)))
        {
            var members = byForce[(rule.RegionId, rule.CountryId)].ToArray();
            if (members.Length == 0) continue;
            // The policy is regional, but equipment damage, encirclement and
            // captivity belong to the engagement that caused them. A fixed
            // daily allowance must still be charged only once per region.
            if (members.Length > 1 && scenario.Id == "world-2000" && rule.Branch == MilitaryBranch.Land &&
                rule.Recovery?.EstimatedFatalShare != null && SeveralBattles(members) &&
                members.Any(x => x.Update.Line != null))
            {
                foreach (var battle in members.GroupBy(x => x.Update.BattleId))
                    yield return new(rule, null, battle.ToArray(), battle.Key);
            }
            else yield return new(rule, null, members);
        }
        foreach (var claim in claims)
            yield return new(_regional.Fallback(claim.Country, "") with { Branch = claim.Branch }, claim, []);
    }

    public SecurityState CountServiceLosses(SecurityState state, DateOnly date, ImmutableArray<WorldEvent>.Builder events,
        MigrationState? migration, List<ServiceChange> changes, SecurityState previousDay, IReadOnlyList<RegionState>? regions = null, MaritimeMonth? shipping = null)
    {
        // Crew estimates from the field ledger must precede separate raid losses.
        var lossesTimer = SettlementTimer.Detailed();
        var crewRisk = DestroyedCrews(state);
        var claims = new List<CrewClaim>();
        // Control can change the morning after the last battle has closed.
        if (scenario.Id == "world-2000") state = LostBases(state, date, claims);
        if (scenario.Id == "world-2000" && (!state.BattleUpdates.IsDefaultOrEmpty ||
            date.DayNumber % 7 == 0 && (state.Occupations is { Length: > 0 } ||
                state.Disputes.Any(w => WarEffort.Pressure(w) > 0)) ||
            state.Disputes.Any(d => d.PeaceOn == null && d.Campaign is { Engaged.Length: > 0 }) ||
            StrategicIncidentCalendar.HasFlights(state, date)))
            state = ResolveCrewLosses(state, previousDay, date, claims, events);
        if (scenario.Id == "world-2000" && date.DayNumber % 7 == 0 &&
            (state.Disputes.Any(w => w.WarSince != null && w.PeaceOn == null) || state.Defense.Any(f => f.Approaches != null)))
            state = Patrols(state, date, claims, events, shipping);
        lossesTimer.Next("losses.crews");
        if (state.BattleUpdates.IsDefaultOrEmpty && claims.Count == 0) return state;
        // A region can host battles from several wars. Use the same field
        // report for the battle, medical ledger and prisoner exchange.
        var fieldWars = new Dictionary<string, DisputeState>(StringComparer.Ordinal);
        var campaigns = new Dictionary<string, DisputeState>(StringComparer.Ordinal);
        if (scenario.Id == "world-2000")
            foreach (var war in state.Disputes)
            {
                if (claims.Count > 0) campaigns.TryAdd(war.Id, war);
                if (war.Chronicle?.Strategy == null) continue;
                if (war.PeaceOn != null || war.WarSince == null) continue;
                foreach (var front in war.Battles) fieldWars.TryAdd(front.Id, war);
            }
        var losses = (state.ServiceLosses ?? []).ToDictionary(item => (item.CountryId, item.Branch));
        var cohorts = state.ServiceRecovery;
        // Keep only today's admissions in the growing buffer. A long campaign
        // can already have tens of thousands of cases awaiting a decision.
        List<ServiceRecoveryCohort>? appended = null;
        var roster = state.Defense.Select((f, i) => (f.CountryId, i)).ToDictionary(x => x.CountryId, x => x.i);
        var serviceDeaths = state.ServiceDeathsByResidence;
        Dictionary<string, long>? presence = null;
        var recorded = false;
        var missionLosses = new Dictionary<string, (int Personnel, int Dead)>();
        var careLoad = new int[state.Defense.Length];
        foreach (var cohort in cohorts ?? [])
            if (cohort.Status is "recovery" or "minor" or "critical" && roster.TryGetValue(cohort.CountryId, out var index))
                careLoad[index] = checked(careLoad[index] + cohort.Personnel);
        var formations = new CasualtyRoster?[state.Defense.Length];
        var sequence = 0;
        foreach (var (rule, claim, members, separateBattle) in LossTargets(state, claims, roster))
        {
            var remote = claim != null;
            if (claim != null)
            {
                sequence++;
                changes.Add(new(claim.Country, null, null, 0, 0, claim.War, claim.Branch, claim.Sunk, claim.Damaged, claim.Aircraft));
            }
            var suffix = separateBattle == null ? "" : "/" + separateBattle;
            var sample = rule.CountryId + suffix;
            if (!roster.TryGetValue(rule.CountryId, out var slot)) continue;
            var force = state.Defense[slot];
            if (force.Composition is not { } composition || force.ActivePersonnel is not { } active) continue;
            var rosterToday = formations[slot] ??= new(composition);
            var groups = rosterToday.Units;
            active -= rosterToday.Unavailable;
            var limit = rule.PersonnelPerActiveDay;
            string? firstField = null;
            HashSet<string>? fronts = null;
            int? deployed = 0;
            foreach (var x in members)
            {
                deployed = checked(deployed + x.Member.DeployedPersonnel);
                if (x.Update.Line == null) continue;
                if (firstField == null) firstField = x.Update.BattleId;
                else if (firstField != x.Update.BattleId)
                    (fronts ??= [firstField]).Add(x.Update.BattleId);
            }
            var medical = rule.Recovery;
            var collapse = 0d;
            var surrender = 0;
            var care = force.Readiness / 100;
            double crew = 0, shelling = 0, expected = 0;
            if (claim != null)
            {
                medical = medical! with { EstimatedFatalShare = claim.FatalShare };
            }
            else if (scenario.Id == "world-2000" && rule.Recovery?.EstimatedFatalShare != null)
            {
                double estimate;
                if (firstField != null && rule.Branch == MilitaryBranch.Land)
                {
                    crew = crewRisk.GetValueOrDefault((rule.CountryId, firstField));
                    estimate = crew;
                    var coverage = ScenarioIndex.For(scenario).Observation(regions, rule.Recovery.ResidentRegionId)?.HealthCoverage;
                    double aid = 0, deployedHere = 0;
                    var count = 0;
                    foreach (var x in members)
                    {
                        if (x.Update.Line is not { } front) continue;
                        var member = x.Member;
                        var contingent = front.Side(member.Side);
                        var strength = member.DeployedPersonnel ?? contingent.Committed;
                        var exposure = Exposure(front, member, out var artillery);
                        var landing = LandingExposure(groups, x.Update.BattleId, date, strength);
                        estimate += artillery + (exposure - artillery) * landing;
                        shelling += artillery;
                        aid += coverage.HasValue ? CareAccess(contingent, coverage.Value) : contingent.Aid;
                        deployedHere += strength;
                        count++;
                        collapse = Math.Max(collapse, FieldOperations.Collapse(front, member.Side));
                        // Surrender is assessed on this front's own cutoff day.
                        surrender += Math.Max(0, Surrendered(front, member));
                    }
                    aid /= count;
                    var treatmentCapacity = deployedHere * (.002 + .01 * aid);
                    aid *= .65 + .35 * Math.Min(1, treatmentCapacity / Math.Max(1, estimate));
                    care = aid;
                    medical = rule.Recovery with
                    {
                        EstimatedFatalShare = FieldFatalShare(rule.Recovery.EstimatedFatalShare.Value, aid, collapse),
                        RecoveryDays = Math.Max(1, (int)Math.Round(rule.Recovery.RecoveryDays * (1.3 - .6 * aid))),
                        ReturnToServiceShare = Math.Clamp(rule.Recovery.ReturnToServiceShare + .2 * (aid - .5) - .1 * collapse, 0, 1)
                    };
                }
                else
                {
                    var intensity = members.Max(m => (int)(m.Update.Intensity ?? BattleIntensity.Quiet));
                    var scale = Math.Clamp(Math.Sqrt(active / 25000d), .4, 6);
                    estimate = scale * intensity * intensity * 1.6;
                }
                expected = estimate;
                limit = (int)Math.Floor(estimate + RandomEventCalendar.Sample(scenario.EventSeed, date, rule.RegionId, sample));
            }
            Dictionary<string, int>? committed = null;
            Dictionary<string, int>? contact = null;
            Dictionary<string, int>? trapped = surrender > 0 ? new(StringComparer.Ordinal) : null;
            var deserted = 0;
            if (claim == null && firstField != null && rule.Branch == MilitaryBranch.Land)
            {
                double exposed = 0;
                foreach (var x in members)
                    if (x.Update.Line is { } front)
                        exposed += (x.Member.DeployedPersonnel ?? 0) * Math.Min(1,
                            front.Side(x.Member.Side).Desertion + .008 * (force.Service?.UnpaidShare ?? 0));
                var deserting = (int)Math.Floor(exposed * .04 + RandomEventCalendar.Sample(scenario.EventSeed, date,
                    rule.RegionId, sample + "/desertion"));
                if (deserting > 0 || limit + surrender > 0) committed = CommittedUnits(members, out contact, trapped);
                if (deserting > 0)
                {
                    var left = RemovePersonnel(groups, rule.Branch, rule.RegionId, deserting, includeMoving: false,
                        includeEquipmentCrews: false, fieldBattles: fronts, fieldBattle: separateBattle ?? firstField, committed: committed,
                        offset: RandomEventCalendar.Sample(scenario.EventSeed, date, rule.RegionId, sample + "/desertion-share"));
                    if (left > 0)
                    {
                        active -= left;
                        deserted = left;
                        rosterToday.Charge(rule.Branch, left);
                        var ledger = losses.GetValueOrDefault((rule.CountryId, rule.Branch)) ?? new(rule.CountryId, rule.Branch, 0, date);
                        losses[(rule.CountryId, rule.Branch)] = ledger with
                        {
                            Deserted = ledger.Deserted + left,
                            LastRecordedOn = date,
                            PersonnelUnavailable = ledger.PersonnelUnavailable + left,
                            ReturnedToCivilianLife = (ledger.ReturnedToCivilianLife ?? 0) + left
                        };
                        recorded = true;
                        events.Add(new($"{date:yyyyMMdd}/desertion/{rule.CountryId}/{rule.RegionId}{suffix}", "desertion", date,
                            rule.CountryId, rule.RegionId, "Desertions", FormattableString.Invariant($"{left} left the ranks."), null));
                    }
                }
            }
            var eligibleLosses = !remote && deployed is { } personnel
                ? Math.Min(limit + surrender, Math.Max(0, personnel - deserted)) : limit + surrender;
            // Direct fire affects only the people in sectors that fought.
            // Use one diminishing roster for all draws. A local surrender
            // cannot remove a neighbouring formation outside the pocket.
            var casualties = Math.Min(eligibleLosses, limit);
            var direct = contact == null || expected <= 0 ? 0 :
                Math.Min(casualties, (int)Math.Round(limit * Math.Clamp(1 - (crew + shelling) / expected, 0, 1)));
            int Remove(int amount, Dictionary<string, int>? exposed, string channel) =>
                RemovePersonnel(groups, rule.Branch, rule.RegionId, amount, includeMoving: false,
                    fieldBattles: fronts, fieldBattle: separateBattle ?? firstField, committed: committed, exposed: exposed,
                    offset: RandomEventCalendar.Sample(scenario.EventSeed, date, rule.RegionId, sample + channel));
            var removed = claim != null ? RemoveCrew(groups, claim) :
                (direct > 0 ? Remove(direct, contact, "/contact-share") : 0) +
                Remove(casualties - direct, null, "/casualty-share");
            var lost = removed + (eligibleLosses > casualties ?
                Remove(eligibleLosses - casualties, contact == null ? null : trapped, "/surrender-share") : 0);
            if (lost == 0) continue;
            rosterToday.Charge(rule.Branch, lost);
            var key = (rule.CountryId, rule.Branch);
            var old = losses.GetValueOrDefault(key) ?? new(rule.CountryId, rule.Branch, 0, date);
            var account = old with { PersonnelUnavailable = old.PersonnelUnavailable + lost, LastRecordedOn = date };
            const string type = "military_casualties_recorded";
            var id = FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{rule.CountryId}-{rule.RegionId}-{rule.Branch}{suffix}");
            if (claim != null) id += $"/{claim.War}/{sequence}";
            var explanation = FormattableString.Invariant($"{lost:N0} personnel became unavailable for active duty.");
            if (medical is { } recovery)
            {
                presence ??= DisplacementLedger.PresenceChanges(state, migration);
                var residence = recovery.ResidentRegionId;
                var residents = Math.Max(0, _population[residence] + presence.GetValueOrDefault(residence) - 1);
                var battle = separateBattle ?? firstField;
                var episode = claim != null ? campaigns.GetValueOrDefault(claim.War) :
                    battle != null && fieldWars.TryGetValue(battle, out var war) && war.Involves(rule.CountryId) ? war : null;
                var strain = episode == null ? 0 : MedicalStrain(careLoad[slot] + lost,
                    active, care,
                    force.Stores?.Availability ?? 1);
                var combatLoss = claim?.Cause == "base capture" ? 0 : lost - CapturedOnSurrender(lost, removed, surrender);
                var expectedDeaths = recovery.EstimatedFatalShare is { } share ? combatLoss * Math.Min(1, share * (1 + .26 * strain) * CalibrationParameters.AtClose(tuning, date, scenario.Start).FatalityScale) + old.FatalRemainder : recovery.DeathsPerActiveDay;
                var deaths = (int)Math.Min(residents, Math.Min(combatLoss, Math.Floor(expectedDeaths)));
                // Mutually exclusive cases. Existing saves have only medical cohorts.
                var survivors = combatLoss - deaths;
                var missing = 0;
                var captive = lost - combatLoss;
                var cohortKey = scenario.GlobalCalibration ? RandomEventCalendar.Append(RandomEventCalendar.Hash(id), "/") : 0;
                if (captive > 0) events.Add(new($"{date:yyyyMMdd}/collapse/{rule.CountryId}/{rule.RegionId}/{sequence}{suffix}",
                    "field_collapse", date, rule.CountryId, rule.RegionId, "Encircled units surrender",
                    FormattableString.Invariant($"{captive} troops laid down their arms."), null));
                if (scenario.GlobalCalibration)
                {
                    for (var n = 0; n < survivors; n++)
                    {
                        var status = RandomEventCalendar.Roll(scenario.EventSeed, date, StatusChannel,
                            RandomEventCalendar.AppendIndex(cohortKey, n));
                        if (status < .025 + .04 * collapse) missing++;
                        else if (claim == null && status < .045 + .23 * collapse) captive++;
                    }
                    Register("missing", missing, 30);
                    Register("captive", captive, 180);
                }
                var injured = lost - deaths - missing - captive;
                void Register(string status, int count, int delay)
                {
                    if (count == 0) return;
                    var due = date.AddDays(Math.Min(delay, DateOnly.MaxValue.DayNumber - date.DayNumber));
                    (appended ??= []).Add(new(id, rule.CountryId, residence, rule.Branch, due,
                        count, count, 0, 0, status, WarId: status == "captive" ? episode?.ActiveWarId ?? episode?.Id ?? CapturingWar(state, rule) : null,
                        Battle: status == "captive" ? battle : null));
                }
                if (deaths > 0)
                {
                    serviceDeaths ??= ImmutableDictionary<string, long>.Empty;
                    serviceDeaths = serviceDeaths.SetItem(residence, serviceDeaths.GetValueOrDefault(residence) + deaths);
                    presence[residence] = presence.GetValueOrDefault(residence) - deaths;
                }
                careLoad[slot] += injured;
                // Keep critical cases in hospital until the outcome date. They must not
                // also enter the return-to-service or disability queues.
                var critical = episode == null || injured == 0 ? 0 : (int)Math.Floor(injured * LateMortality(strain, care) +
                    RandomEventCalendar.Sample(scenario.EventSeed, date, "late mortality", id));
                if (critical > 0)
                    (appended ??= []).Add(new(id, rule.CountryId, residence, rule.Branch,
                        date.AddDays(Math.Min(7, DateOnly.MaxValue.DayNumber - date.DayNumber)), critical, 0, 0, 0,
                        "critical", WarId: episode!.ActiveWarId ?? episode.Id, Origin: claim?.Cause,
                        Battle: battle, InjuryMonth: battle == null ? null : new DateOnly(date.Year, date.Month, 1)));
                var treated = injured - critical;
                var minor = 0;
                var criticalSurvivors = battle == null ? 0 : (int)Math.Floor(treated * (.08 + .08 * strain) +
                    RandomEventCalendar.Sample(scenario.EventSeed, date, "critical care", id));
                var returnCredit = treated * recovery.ReturnToServiceShare + old.ReturnRemainder;
                var returnRemainder = old.ReturnRemainder;
                if (treated > 0)
                {
                    var eligible = recovery.EstimatedFatalShare.HasValue
                        ? (int)Math.Floor(returnCredit)
                        : (int)Math.Round(returnCredit, MidpointRounding.AwayFromZero);
                    if (recovery.EstimatedFatalShare.HasValue) returnRemainder = returnCredit - eligible;
                    var due = date.AddDays(Math.Min((int)Math.Ceiling(recovery.RecoveryDays * (1 + .4 * strain)), DateOnly.MaxValue.DayNumber - date.DayNumber));
                    var disability = 0;
                    if (scenario.GlobalCalibration)
                    {
                        var probability = Math.Clamp(.1 + recovery.RecoveryDays / 450d, .1, .6);
                        for (var n = eligible; n < treated; n++)
                            if (RandomEventCalendar.Roll(scenario.EventSeed, date, DisabilityChannel,
                                RandomEventCalendar.AppendIndex(cohortKey, n)) < probability)
                                disability++;
                    }
                    var light = firstField == null ? 0 : Math.Min(treated - criticalSurvivors, eligible / 3);
                    minor = light;
                    if (criticalSurvivors > 0)
                        due = date.AddDays(Math.Min(DateOnly.MaxValue.DayNumber - date.DayNumber,
                            due.DayNumber - date.DayNumber + (int)Math.Ceiling(30d * criticalSurvivors / treated)));
                    if (light > 0)
                    {
                        var earlier = date.AddDays(Math.Max(0, (due.DayNumber - date.DayNumber) / 3));
                        (appended ??= []).Add(new(id, rule.CountryId, residence, rule.Branch,
                            earlier, light, light, 0, 0, "minor"));
                    }
                    (appended ??= []).Add(new(id, rule.CountryId, residence, rule.Branch, due,
                        treated - light, eligible - light, recovery.MonthlyVeteranBenefitMillions, recovery.VeteranBenefitMonths,
                        DisabilityCases: disability));
                }
                var crewCases = expected > 0 ? (int)Math.Round(combatLoss * crew / expected) : 0;
                var crewDeaths = (int)Math.Round(crewCases * (double)deaths / Math.Max(1, combatLoss));
                var artilleryDeaths = expected > 0 ? Math.Min(deaths - crewDeaths,
                    (int)Math.Floor(deaths * shelling / expected + RandomEventCalendar.Sample(scenario.EventSeed, date, "shelling", id))) : 0;
                changes.Add(new(rule.CountryId, rule.RegionId, null,
                    deaths, injured, claim?.War ?? (battle != null ? episode?.Id : null), rule.Branch, Cause: claim?.Cause,
                    Battle: battle, Minor: minor, Critical: critical + criticalSurvivors, Missing: missing, Captured: captive,
                    CrewCases: crewCases, CrewDeaths: crewDeaths, ShellingDeaths: artilleryDeaths));
                if (claim?.Incident is { } incident)
                {
                    var previous = missionLosses.GetValueOrDefault(incident);
                    missionLosses[incident] = (previous.Personnel + lost, previous.Dead + deaths);
                }
                account = account with
                {
                    Missing = old.Missing + missing,
                    Captive = old.Captive + captive,
                    FatalRemainder = expectedDeaths - Math.Floor(expectedDeaths),
                    ReturnRemainder = returnRemainder,
                    Deaths = (old.Deaths ?? 0) + deaths,
                    Injuries = (old.Injuries ?? 0) + injured,
                    Recovering = (old.Recovering ?? 0) + injured,
                    ReturnedToService = old.ReturnedToService ?? 0,
                    ReturnedToCivilianLife = old.ReturnedToCivilianLife ?? 0
                };
                explanation = FormattableString.Invariant($"{deaths:N0} died and {injured:N0} entered recovery.");
                if (missing + captive > 0) explanation += FormattableString.Invariant($" Missing {missing:N0}, captive {captive:N0}.");
            }
            losses[key] = account;
            recorded = true;
            events.Add(new(id, type, date, rule.CountryId, remote ? null : rule.RegionId,
                "Military casualties recorded", explanation, null));
        }
        if (missionLosses.Count > 0 && state.StrategicHistory is { } history)
        {
            var results = history.ToBuilder();
            for (var i = results.Count - 1; i >= 0 && results[i].Incident.On == date; i--)
            {
                var r = results[i];
                if (r.Mission != null && missionLosses.TryGetValue(r.EventId, out var actual))
                    results[i] = r with { Mission = r.Mission with { Personnel = actual.Personnel, Killed = actual.Dead } };
            }
            state = state with { StrategicHistory = results.DrainToImmutable() };
        }
        if (!recorded) return state;
        var defense = state.Defense.ToBuilder();
        for (var i = 0; i < defense.Count; i++)
            if (formations[i] is { Unavailable: > 0 } rosterToday)
                defense[i] = rosterToday.Close(defense[i], date);
        return state with
        {
            Defense = defense.MoveToImmutable(),
            ServiceLosses = [.. losses.Values],
            ServiceRecovery = appended == null ? cohorts : (cohorts ?? []).AddRange(appended),
            ServiceDeathsByResidence = serviceDeaths
        };
    }

    public static SecurityState AdvanceServiceRecovery(SecurityState state, IReadOnlyDictionary<string, CountryState> countries,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (state.ServiceRecovery is not { IsEmpty: false } cohorts) return state;
        // Preserve the ledger's insertion order, including overdue cohorts and
        // releases brought forward by an exchange on this very day.
        var firstDue = -1;
        var due = 0;
        var reviewed = false;
        for (var i = 0; i < cohorts.Length; i++)
        {
            if (!reviewed && cohorts[i] is { Status: "captive", WarId: not null })
            {
                // This is the first entry an exchange can affect. Count the
                // released portion here and any split remainder at the tail.
                cohorts = Exchange(state, cohorts, date, events);
                reviewed = true;
            }
            if (cohorts[i].DueOn > date) continue;
            if (firstDue < 0) firstDue = i;
            due++;
        }
        if (firstDue < 0) return state;
        var forces = state.Defense.ToDictionary(item => item.CountryId, StringComparer.Ordinal);
        var accounts = (state.ServiceLosses ?? []).ToDictionary(item => (item.CountryId, item.Branch));
        var remaining = ImmutableArray.CreateBuilder<ServiceRecoveryCohort>(cohorts.Length - due);
        remaining.AddRange(cohorts.AsSpan(0, firstDue));
        ImmutableArray<VeteranBenefitCohort>.Builder? benefits = null;
        List<ServiceRecoveryCohort>? fatalities = null;
        foreach (var cohort in cohorts.AsSpan()[firstDue..])
        {
            if (cohort.DueOn > date)
            {
                remaining.Add(cohort);
                continue;
            }
            if (cohort.Status == "critical")
            {
                var old = accounts[(cohort.CountryId, cohort.Branch)];
                accounts[(cohort.CountryId, cohort.Branch)] = old with
                {
                    Deaths = (old.Deaths ?? 0) + cohort.Personnel,
                    Injuries = old.Injuries - cohort.Personnel,
                    Recovering = old.Recovering - cohort.Personnel,
                    LastRecordedOn = date
                };
                (fatalities ??= []).Add(cohort);
                events.Add(new(cohort.CauseId + "-died", "military_hospital_deaths", date, cohort.CountryId,
                    cohort.ResidentRegionId, "Died of wounds", cohort.Personnel.ToString(System.Globalization.CultureInfo.InvariantCulture), cohort.CauseId));
                continue;
            }
            var force = forces[cohort.CountryId];
            var returning = 0;
            if (countries[cohort.CountryId].Institutions?.HasState != false &&
                force.Composition is { } composition && force.ActivePersonnel is { } active)
            {
                returning = Math.Min(cohort.EligibleForService, int.MaxValue - active);
                if (returning > 0)
                    forces[cohort.CountryId] = force with
                    {
                        ActivePersonnel = active + returning,
                        Composition = ChangeServicePersonnel(composition, cohort.Branch, returning) with
                        {
                            UnassignedPersonnel = composition.UnassignedPersonnel + returning
                        }
                    };
            }
            var discharged = cohort.Personnel - returning;
            if (discharged > 0 && cohort is { MonthlyBenefitMillions: > 0, BenefitMonths: > 0 } && date.Year < 9999)
            {
                var first = new DateOnly(date.Year, date.Month, 1).AddMonths(1);
                var lastMonth = Math.Min(cohort.BenefitMonths, (9999 - first.Year) * 12 + 12 - first.Month);
                if (lastMonth > 0)
                    (benefits ??= (state.VeteranBenefits ?? []).ToBuilder()).Add(new(cohort.CountryId, first, first.AddMonths(lastMonth),
                        discharged, cohort.MonthlyBenefitMillions));
            }
            var key = (cohort.CountryId, cohort.Branch);
            var account = accounts[key];
            accounts[key] = account with
            {
                Recovering = account.Recovering - (cohort.Status is "recovery" or "minor" ? cohort.Personnel : 0),
                Missing = account.Missing - (cohort.Status == "missing" ? cohort.Personnel : 0),
                Captive = account.Captive - (cohort.Status == "captive" ? cohort.Personnel : 0),
                Released = account.Released + (cohort.Status == "captive" ? cohort.Personnel : 0),
                Located = account.Located + (cohort.Status == "missing" ? cohort.Personnel : 0),
                Disabled = account.Disabled + Math.Min(discharged, cohort.DisabilityCases),
                ReturnedToService = account.ReturnedToService + returning,
                ReturnedToCivilianLife = account.ReturnedToCivilianLife + discharged
            };
            var (suffix, type, title) = cohort.Status switch
            {
                "minor" => ("-minor-recovered", "military_personnel_recovered", "Military medical recovery concludes"),
                "missing" => ("-located", "personnel_located", "Missing personnel located"),
                "captive" => ("-released", "personnel_released", "Captives released"),
                _ => ("-recovered", "military_personnel_recovered", "Military medical recovery concludes")
            };
            events.Add(new(cohort.CauseId + suffix, type, date, cohort.CountryId,
                cohort.ResidentRegionId, title,
                FormattableString.Invariant($"{returning:N0} returned to military service and {discharged:N0} returned to civilian life."),
                cohort.CauseId));
        }
        if (fatalities != null) state = RecordLateDeaths(state, fatalities);
        return state with
        {
            Defense = [.. state.Defense.Select(item => forces[item.CountryId])],
            ServiceLosses = [.. accounts.Values],
            ServiceRecovery = remaining.MoveToImmutable(),
            VeteranBenefits = benefits?.ToImmutable() ?? state.VeteranBenefits
        };
    }

    private static MilitaryCompositionState ChangeServicePersonnel(MilitaryCompositionState composition, MilitaryBranch branch, int delta) =>
        composition with
        {
            Services = [.. composition.Services.Select(service =>
            {
                if (service.Plan.Branch != branch || service.Plan.Personnel is not { } personnel) return service;
                var count = Math.Max(0, personnel + delta);
                return service with
                {
                    Plan = service.Plan with
                    {
                        Personnel = count,
                        Infantry = service.Plan.Infantry is { } infantry ? Math.Min(infantry, count) : null,
                        SubmarinePersonnel = service.Plan.SubmarinePersonnel is { } submarine ? Math.Min(submarine, count) : null
                    }
                };
            })]
        };

    internal static int RemovePersonnel(ImmutableArray<ArmyFormation>.Builder groups, MilitaryBranch branch, string region, int requested,
        bool includeMoving = true, bool includeEquipmentCrews = true, string? campaign = null, HashSet<string>? fieldBattles = null, double offset = .5,
        string? fieldBattle = null, Dictionary<string, int>? committed = null, Dictionary<string, int>? exposed = null)
    {
        if (requested <= 0) return 0;
        if (branch == MilitaryBranch.Land && !includeMoving && campaign == null && (fieldBattle != null || fieldBattles != null))
        {
            // Damage is assessed for the whole participating contingent. Allocate
            // integer losses proportionally, without always exhausting the latest arrivals.
            bool Listed(string id) => id == fieldBattle || fieldBattles?.Contains(id) == true;
            bool Present(ArmyFormation g) => g.Branch == branch && g.Movement == null &&
                (includeEquipmentCrews || g.EquipmentPurchaseId == null) &&
                (g.Mission?.Lift is { } lift ? lift.Arrived && g.Mission.RegionId == region &&
                    lift.LandingBattle != null && Listed(lift.LandingBattle) :
                    g.RegionId == region && (g.Mission == null || Listed(g.Mission.BattleId)));
            var total = 0;
            int Exposed(ArmyFormation group) => Math.Min(group.Personnel,
                Math.Min(committed?.GetValueOrDefault(group.Id) ?? group.Personnel,
                    exposed?.GetValueOrDefault(group.Id) ?? group.Personnel));
            for (var i = 0; i < groups.Count; i++)
                if (Present(groups[i])) total = checked(total + Exposed(groups[i]));
            if (total == 0) return 0;
            var target = Math.Min(requested, total);
            long cumulative = 0;
            var charged = 0;
            for (int i = groups.Count - 1; i >= 0; i--)
            {
                var group = groups[i];
                if (!Present(group)) continue;
                var available = Exposed(group);
                if (available <= 0) continue;
                cumulative += available;
                var due = cumulative == total ? target : (int)Math.Floor(cumulative * target / (double)total + offset);
                var loss = due - charged;
                if (loss != 0 && committed != null) committed[group.Id] -= loss;
                if (loss == group.Personnel) groups.RemoveAt(i);
                else if (loss > 0) groups[i] = group with
                {
                    Personnel = group.Personnel - loss,
                    Establishment = Math.Max(group.Personnel, group.Establishment)
                };
                charged = due;
            }
            return charged;
        }
        var remaining = requested;
        for (var index = groups.Count - 1; index >= 0 && remaining > 0; index--)
        {
            var group = groups[index];
            if (campaign != null)
            {
                if (group.Mission?.BattleId != campaign || group.Mission.Lift is not { Arrived: true, LandingBattle: null }) continue;
            }
            else if (!includeMoving && group.Mission?.Lift is { } lift)
            {
                if (!lift.Arrived || group.Mission.RegionId != region || lift.LandingBattle == null ||
                    fieldBattle != lift.LandingBattle && fieldBattles?.Contains(lift.LandingBattle) != true) continue;
            }
            else if (group.RegionId != region) continue;
            if (group.Branch != branch || !includeMoving && group.Movement is not null ||
                !includeEquipmentCrews && group.EquipmentPurchaseId is not null) continue;
            var removed = Math.Min(remaining, group.Personnel);
            if (removed == group.Personnel) groups.RemoveAt(index);
            else groups[index] = group with { Personnel = group.Personnel - removed };
            remaining -= removed;
        }
        return requested - remaining;
    }

    public SecurityState SettleVitalBalances(SecurityState state, DateOnly month, MigrationState? migration, IReadOnlyList<CountryState>? countries = null, IReadOnlyDictionary<string, DistrictProfile>? districts = null,
        IReadOnlyList<RegionState>? localRegions = null)
    {
        if (definition.VitalRates is not { IsEmpty: false } rates) return state;
        var impacts = (state.CivilianImpacts ?? []).ToDictionary(x => x.RegionId);
        var regions = localRegions?.Where(r => r.Hazard != null || impacts.ContainsKey(r.Id) || r.Accounts?.Food?.Nutrition != null)
            .ToDictionary(r => r.Id);
        var charged = new Dictionary<string, long>();
        var disruptions = state.Disputes.Where(d => d.PeaceOn == null && d.Campaign != null && d.Chronicle?.FirstContact != null)
            .SelectMany(d => new[] { d.SideA, d.SideB }.Select(id => (id, d.Chronicle!.Days)))
            .GroupBy(x => x.id).ToDictionary(g => g.Key, g => Math.Min(.06, g.Sum(x => x.Days) * .001));
        var previous = (state.VitalBalances ?? []).ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        var changes = DisplacementLedger.PresenceChanges(state, migration);
        var settled = state with
        {
            VitalBalances = [.. rates.Select(rate =>
        {
            var old = previous.GetValueOrDefault(rate.RegionId);
            var population = Math.Max(1, _population[rate.RegionId] + changes.GetValueOrDefault(rate.RegionId));
            var history = _history.GetValueOrDefault(rate.RegionId);
            var anchor = history?.FirstOrDefault(year => year.Year == scenario.Start.Year);
            // Inflation and migration may have longer series than vital statistics.
            var born = history?.LastOrDefault(year => year.Year <= month.Year && year.BirthRate.HasValue);
            var died = history?.LastOrDefault(year => year.Year <= month.Year && year.DeathRate.HasValue);
            var birthRate = AdjustRate(rate.AnnualBirthRate, anchor?.BirthRate, born?.BirthRate);
            var deathRate = AdjustRate(rate.AnnualOrdinaryDeathRate, anchor?.DeathRate, died?.DeathRate);
            if (countries?[_home[rate.RegionId]].Development is { } development)
            {
                // Phase in modelled factors over three years to avoid a January jump
                // when only the initial year was available for calibration.
                double Blend(int? last, double factor)
                {
                    var gap = 12 * (month.Year - (last ?? scenario.Start.Year) - 1) + month.Month;
                    return 1 + (factor - 1) * Math.Clamp(gap / 36d, 0, 1);
                }
                // Historical rates already reflect contemporary family policy.
                var home = countries[_home[rate.RegionId]];
                var law = Legislation.Current(home.Institutions);
                var policy = law.ChildLimit;
                var observed = scenario.OpeningLaws?.GetValueOrDefault(home.Id)?.ChildLimit;
                var enforcement = Math.Clamp((home.Society?.Administration ?? 50) / 75, 0, 1);
                var change = DevelopmentPlanning.BirthWeight(rate.RegionId, policy, .5, enforcement) /
                    DevelopmentPlanning.BirthWeight(rate.RegionId, observed, .5, enforcement);
                birthRate *= Blend(born?.Year, development.FertilityFactor * change);
                deathRate *= Blend(died?.Year, development.MortalityFactor);
                if (scenario.GlobalCalibration && month.Year > scenario.Start.Year)
                {
                    var cohort = PopulationDynamics.CohortRates(development);
                    var nation = countries[_home[rate.RegionId]];
                    var affordability = (nation.EconomyReport?.Housing.RentBurden ?? .26) - .26;
                    var income = development.Observation.RealOutputUsd * 12e6 / Math.Max(1L, development.Observation.Population);
                    var means = Math.Clamp(Math.Log(1 + income / 3000) / 3, 0, 1);
                    var life = nation.Progress?.LifeExpectancy ?? 70;
                    var families = Math.Clamp(1 + (home.Budget?.PaymentArrears is > 0 ? 0 : law.FamilySupport) - .30 * affordability + .035 * (means - .4) +
                        .025 * NationalReviewModel.Policy(nation, "Households"), .85, 1.08);
                    var survival = Math.Clamp(1 - .006 * (life - 70) - .03 * (means - .4), .86, 1.18);
                    var birthWeight = PopulationDynamics.CohortWeight(month, born?.Year ?? scenario.Start.Year);
                    var deathWeight = PopulationDynamics.CohortWeight(month, died?.Year ?? scenario.Start.Year);
                    // Retain local differences without multiplying the new age distribution
                    // by the old fertility and mortality adjustment a second time.
                    var localBirths = anchor?.BirthRate is > 0 ? rate.AnnualBirthRate / anchor.BirthRate.Value : 1;
                    var localDeaths = anchor?.DeathRate is > 0 ? rate.AnnualOrdinaryDeathRate / anchor.DeathRate.Value : 1;
                    birthRate += birthWeight * (cohort.Births * families * localBirths * DevelopmentPlanning.BirthWeight(rate.RegionId, policy, .5, enforcement) - birthRate);
                    deathRate += deathWeight * (cohort.Deaths * survival * localDeaths - deathRate);
                }
            }
            if (state.PlayerEffects?.GetValueOrDefault(rate.RegionId) is { } effect)
            {
                birthRate *= effect.Births;
                deathRate *= effect.Deaths;
            }
            if (state.NuclearAffairs?.Emergencies is { Length: > 0 } emergencies &&
                emergencies.FirstOrDefault(item => item.RegionId == rate.RegionId) is { } crisis)
            {
                birthRate *= 1 - .16 * crisis.Burden;
                deathRate *= 1 + .08 * crisis.Burden;
            }
            if ((rate.Evidence?.Regional != true || month.Year > scenario.Start.Year) &&
                districts?.GetValueOrDefault(rate.RegionId) is { } local)
            {
                birthRate *= local.Fertility;
                deathRate *= local.Mortality;
            }
            // Lost family income and uncertainty defer births even without local physical damage.
            var countryId = scenario.Countries[_home[rate.RegionId]].Id;
            var calibration = tuning?.Invoke(month) ?? CalibrationParameters.Default;
            birthRate *= calibration.BirthScale;
            deathRate *= calibration.MortalityScale;
            var beforeConflict = deathRate;
            var impact = scenario.Id == "world-2000" ? impacts.GetValueOrDefault(rate.RegionId) : null;
            var region = regions?.GetValueOrDefault(rate.RegionId);
            var food = region?.Accounts?.Food;
            var unmet = food is { Demand: > 0 } ? food.UnmetDemand / food.Demand : 0;
            // A settled nutrition account replaces the former war-only hunger component.
            // Retain deaths from destroyed services and epidemics unrelated to malnutrition.
            var nutrition = food?.Nutrition;
            var civil = CivilCrisis(impact, nutrition != null && old?.Hunger > 0 ? old with { Hunger = 0 } : old,
                nutrition == null ? unmet : 0, region?.HealthCoverage ?? 1);
            var shock = Math.Max(disruptions.GetValueOrDefault(countryId), civil.FertilityLoss);
            if (nutrition != null)
                shock = 1 - (1 - shock) * (1 - .35 * nutrition.Wasting - .08 * nutrition.ChildhoodDamage);
            var gaps = old?.DeferredBirths;
            if (gaps != null && month.Month == 1)
            {
                gaps = gaps.RemoveRange(gaps.Keys.Where(y => y < month.Year - 39));
                if (gaps.Count == 0) gaps = null;
            }
            if (shock > 0)
                gaps = (gaps ?? ImmutableDictionary<int, double>.Empty).SetItem(month.Year,
                    (gaps?.GetValueOrDefault(month.Year) ?? 0) + shock / 12);
            // Once fertility is derived from the simulated age bands they
            // already contain the smaller generation, so taper this correction.
            var anchored = 1 - PopulationDynamics.CohortWeight(month, born?.Year ?? scenario.Start.Year);
            birthRate *= (1 - shock) * (1 - anchored * GenerationGap(gaps, month.Year));
            deathRate *= 1 + civil.Mortality;
            var birthForecast = birthRate * population / 12 + (old?.BirthRemainder ?? 0);
            var deathForecast = deathRate * population / 12 + (old?.DeathRemainder ?? 0);
            var births = (long)Math.Floor(birthForecast);
            var deaths = Math.Min(population - 1, (long)Math.Floor(deathForecast));
            var extra = Math.Max(0, deaths - (long)Math.Floor(beforeConflict * population / 12 + (old?.DeathRemainder ?? 0)));
            deaths += Math.Min(population - 1 - deaths, region?.Hazard?.Deaths ?? 0);
            var famineDeaths = Math.Min(population - 1 - deaths, (nutrition?.DirectDeaths ?? 0) + (nutrition?.DiseaseDeaths ?? 0));
            deaths += famineDeaths;
            // Only the share linked to disrupted services is also an indirect war loss.
            extra += (long)Math.Round(famineDeaths * Math.Clamp(Math.Max(impact?.LastExposure ?? 0, impact?.ServiceDisruption ?? 0), 0, 1));
            if (extra > 0 && impact?.WarExposure is { Count: > 0 } contributions)
                ShareIndirect(charged, contributions, extra);
            return new RegionalVitalBalance(rate.RegionId, (old?.TotalBirths ?? 0) + births,
                (old?.TotalOrdinaryDeaths ?? 0) + deaths, births, deaths,
                birthForecast - Math.Floor(birthForecast), deathForecast - Math.Floor(deathForecast), month,
                scenario.GlobalCalibration ? AdvanceBirthCohorts(old, month, births, deaths, population, scenario.Start.Year,
                    rate.AnnualBirthRate > 0 ? birthRate / rate.AnnualBirthRate : 1) : null,
                (old?.IndirectDeaths ?? 0) + extra, civil.Hunger, civil.Outbreak, gaps);
        })]
        };
        return AttributeIndirect(settled, charged);
    }

    private static double AdjustRate(double opening, double? anchor, double? observed) =>
        anchor is > 0 && observed.HasValue ? opening * observed.Value / anchor.Value : opening;

    private static List<BirthCohort> AdvanceBirthCohorts(RegionalVitalBalance? old, DateOnly month, long births,
        long deaths, long population, int openingYear, double rateRatio)
    {
        var firstYear = Math.Max(openingYear, month.Year - 18);
        var cohorts = old?.BirthCohorts;
        if (cohorts is null && old is { TotalBirths: > 0 })
        {
            var span = old.Month.Year - openingYear + 1;
            if (span > 0)
                cohorts = [.. Enumerable.Range(firstYear, Math.Max(0, old.Month.Year - firstYear + 1))
                    .Select(year => new BirthCohort(year, old.TotalBirths / span))];
        }

        var survivors = (cohorts ?? []).Where(item => item.Year >= firstYear && item.Year <= month.Year)
            .Select(item => item with { Children = item.Children - (long)Math.Round((double)item.Children / population * deaths) }).ToList();
        if (survivors.Count > 0 && survivors[^1].Year == month.Year)
        {
            var prior = survivors[^1];
            survivors[^1] = prior with
            {
                Children = prior.Children + births,
                RelativeBirthRate = ((prior.RelativeBirthRate ?? 1) * (month.Month - 1) + rateRatio) / month.Month
            };
        }
        else survivors.Add(new(month.Year, births, rateRatio, (old?.TotalBirths ?? 0) - (old?.TotalOrdinaryDeaths ?? 0)));
        return survivors;
    }
}
