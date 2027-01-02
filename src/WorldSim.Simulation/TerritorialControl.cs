using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class TerritorialControl(IReadOnlyDictionary<string, string> openingOwners,
    IReadOnlyDictionary<string, DisputeDefinition> definitions,
    IReadOnlyDictionary<string, RegionDefinition>? geography = null)
{
    // The administrative ledger holds just the current settlement. Archive
    // a displaced title once at day close so even a second transfer or a
    // restoration cannot recolour the intervening battle reports.
    internal static WorldState PreserveTitles(WorldState previous, WorldState next)
    {
        if (previous.Security?.Administration is not { IsEmpty: false } old ||
            next.Security is not { } security || old == security.Administration) return next;
        var current = security.Administration ?? [];
        Dictionary<string, RegionalAdministration>? index = null;
        ImmutableArray<SovereigntyPeriod>.Builder? changes = null;
        for (int i = 0; i < old.Length; i++)
        {
            var title = old[i];
            if (title.Sovereign is not { } sovereign || title.EffectiveOn >= next.Date ||
                i < current.Length && ReferenceEquals(current[i], title)) continue;
            index ??= current.ToDictionary(r => r.RegionId, StringComparer.Ordinal);
            var replacement = index.GetValueOrDefault(title.RegionId);
            if (replacement?.Sovereign == sovereign && replacement.EffectiveOn == title.EffectiveOn) continue;
            changes ??= (security.FormerSovereignty ?? []).ToBuilder();
            changes.Add(new(title.RegionId, sovereign, title.EffectiveOn, next.Date));
        }
        return changes == null ? next : next with { Security = security with { FormerSovereignty = changes.ToImmutable() } };
    }

    // A paused front can outlive the expedition. Preserve the history, but
    // release the live line after the last foreign formation has withdrawn.
    internal static SecurityState WithdrawnLines(SecurityState state, DateOnly date)
    {
        Dictionary<string, DefenseState>? forces = null;
        var disputes = state.Disputes;
        for (int i = 0; i < disputes.Length; i++)
        {
            var war = disputes[i];
            if (war.DomesticOpposition != null || war.WarSince == null || war.PeaceOn < date) continue;
            var battles = war.Battles;
            for (int j = 0; j < battles.Length; j++)
            {
                var b = battles[j];
                if (b.Line is not { } line || line.On >= date || Math.Abs(b.Score) >= 100 ||
                    b.ClosedOn < date || b.ClosedOn == null && !b.Suspended && b.CeasefireUntil == null) continue;
                var left = b.LocalParties?.SideA ?? war.SideA;
                var right = b.LocalParties?.SideB ?? war.SideB;
                var visitor = b.Administrator == left ? right : b.Administrator == right ? left : null;
                if (visitor == null || state.Occupations?.Any(o => o.RegionId == b.RegionId) == true) continue;
                forces ??= state.Defense.ToDictionary(f => f.CountryId);
                bool Holds(string id) => forces.GetValueOrDefault(id)?.Composition?.Formations is not { } groups ||
                    groups.Any(g => g.Branch == MilitaryBranch.Land && g.Personnel > 0 &&
                        DeploymentLogistics.PresentAt(g, b.Id, b.RegionId));
                if (Holds(visitor) || war.Members().Any(p => p.Ally == visitor && p.On <= date && Holds(p.CountryId))) continue;
                battles = battles.SetItem(j, b with
                {
                    Line = null,
                    Score = 0,
                    RecentScores = [],
                    CandidateSide = 0,
                    LeadingSide = 0,
                    LeadingStreak = 0
                });
            }
            if (battles != war.Battles) disputes = disputes.SetItem(i, war with { Battles = battles });
        }
        return disputes == state.Disputes ? state : state with { Disputes = disputes };
    }

    public SecurityState Advance(SecurityState state, DateOnly date, ImmutableArray<WorldEvent>.Builder events,
        IReadOnlyDictionary<string, CountryState>? governments = null, ConstitutionalState? constitution = null)
    {
        var closingDate = date.AddDays(-1);
        var newResults = state.Disputes.Where(dispute => dispute.DomesticOpposition is null)
            .SelectMany(dispute => dispute.Battles.Where(battle => battle.ClosedOn == closingDate &&
                (battle.LocalParties == null || battle.Line is { LimitedTheatre: false } &&
                    dispute.Opposes(battle.LocalParties.SideA, battle.LocalParties.SideB)) && Math.Abs(battle.Score) == 100 &&
                (battle.Line == null || (battle.Score > 0 ? battle.Line.ControlA : battle.Line.ControlB) >= .999))
                .Select(battle => (Dispute: dispute, Battle: battle))).ToArray();
        if (newResults.Length == 0 && state.Occupations is not { IsEmpty: false } &&
            state.ContestedControl is not { IsEmpty: false }) return state;

        var occupations = (state.Occupations ?? []).ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        var administration = (state.Administration ?? []).ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        var offers = state.TerritorialOffers?.ToBuilder();
        // Match reciprocal concessions atomically, before mutating either side.
        var exchange = new HashSet<string>();
        foreach (var peace in state.Disputes.Where(d => d.PeaceOn == date && d.DomesticOpposition == null &&
            d.Decision != SecuritySimulation.ExpiredMandate))
        {
            if (CampaignPolicy.RestoreBorders(peace) || CampaignAims.Active(peace)?.Targets != null) continue;
            var eligible = occupations.Values.Where(o => o.DisputeId == peace.Id && o.WarId == (peace.ActiveWarId ?? peace.Id)
                && governments?.GetValueOrDefault(o.Sovereign)?.DeploymentMandate == null
                && o.CessionOn == null && !peace.Battles.Any(b => b.Id == o.BattleId && b.Line?.LimitedTheatre == true)
                && !o.Disrupted && o.Resistance < .4 && date.DayNumber - o.Since.DayNumber >= 180 &&
                FieldOperations.Front(definitions[peace.Id], o.RegionId,
                    peace.Battles.Any(b => b.Id == o.BattleId && b.DeclaredObjective)).AllowCessionInPeace != false &&
                !(state.TerritorialOffers ?? []).Any(t => t.BattleId == o.BattleId && t.Accepted == true))
                .OrderBy(o => o.RegionId, StringComparer.Ordinal).ToArray();
            var a = eligible.Where(o => o.Sovereign == peace.SideA && o.Controller == peace.SideB);
            var b = eligible.Where(o => o.Sovereign == peace.SideB && o.Controller == peace.SideA);
            foreach (var pair in a.Zip(b))
            {
                exchange.Add(pair.First.RegionId);
                exchange.Add(pair.Second.RegionId);
                Publish(pair.First, date, events, "territorial_exchange", "Reciprocal concessions agreed",
                    $"The peace settlement exchanges {pair.First.RegionId} and {pair.Second.RegionId}.", null);
            }
        }
        foreach (var occupation in occupations.Values.ToArray())
        {
            var region = occupation.RegionId;
            var current = state.Disputes.First(item => item.Id == occupation.DisputeId);
            if (occupation.WithdrawalOn is { } withdrawal && withdrawal <= date)
            {
                occupations.Remove(region);
                Publish(occupation, date, events, "occupation_ended", "Peace restores regional control",
                    "Monitored withdrawal completed", occupation.SettlementEventId);
                continue;
            }
            var local = current.Battles.FirstOrDefault(b => b.Id == occupation.BattleId)?.LocalParties;
            if (local != null && current.PeaceOn == null && !current.Opposes(local.SideA, local.SideB) &&
                occupation.CessionOn == null && occupation.WithdrawalOn == null)
            {
                occupations[region] = occupation with { WithdrawalOn = date.AddDays(30) };
                Publish(occupation, date, events, "withdrawal_agreed", "Monitored withdrawal agreed",
                    "Local participation ended. Control returns to the sovereign state within 30 days.", null);
                continue;
            }
            if (geography != null && current.PeaceOn == null && occupation.WithdrawalOn == null &&
                occupation.CessionOn == null && geography.TryGetValue(region, out var area) &&
                state.Defense.FirstOrDefault(f => f.CountryId == occupation.Controller) is { } force &&
                !current.Battles.Any(b => b.RegionId == region && b.ClosedOn == null))
            {
                var share = OccupationSecurity.Coverage(force, occupation, area);
                var loss = OccupationSecurity.Erosion(occupation.ControlLoss, share, occupation.Resistance);
                if (loss >= 1)
                {
                    occupations.Remove(region);
                    Publish(occupation, date, events, "region_liberated", "Regional control restored",
                        "The occupation could no longer maintain a supplied garrison.");
                    continue;
                }
                occupations[region] = occupation with { ControlLoss = loss };
            }
            var decision = occupation;
            if (decision.CessionOn is null && current.PeaceOn == date &&
                (current.ActiveWarId ?? current.Id) == occupation.WarId)
            {
                var battle = current.Battles.Single(item => item.Id == occupation.BattleId);
                var terms = FieldOperations.Front(definitions[current.Id], battle);
                var defenderIsA = occupation.Sovereign == (local?.SideA ?? current.SideA);
                var defenderExhaustion = defenderIsA ? battle.ExhaustionA : battle.ExhaustionB;
                var occupierExhaustion = defenderIsA ? battle.ExhaustionB : battle.ExhaustionA;
                var defenderAttitude = defenderIsA ? current.AttitudeA : current.AttitudeB;
                var negotiated = offers?.LastOrDefault(item => item.BattleId == occupation.BattleId && item.SettledOn is null &&
                    item.Accepted is not false);
                var offerIndex = negotiated == null ? -1 : offers!.IndexOf(negotiated);
                if (negotiated != null) offers![offerIndex] = negotiated with { SettledOn = date };
                if (battle.Line?.LimitedTheatre == true && current.Initiator == occupation.Controller &&
                    negotiated is not { Accepted: true } && current.Decision != SecuritySimulation.ExpiredMandate)
                {
                    const string type = "withdrawal_agreed";
                    occupations[region] = occupation with
                    {
                        WithdrawalOn = date.AddDays(30),
                        SettlementEventId = EventId(occupation, date, type)
                    };
                    Publish(occupation, date, events, type, "Monitored withdrawal agreed",
                        "The peace agreement preserves sovereignty and requires withdrawal within 30 days.", null);
                    continue;
                }
                // Local possession cannot be ceded by the principals on another member's behalf.
                // Only an outstanding claim on the actual seceded territory survives
                // as a default term of unconditional surrender. Signed terms prevail.
                var reclaimed = current.Surrender is
                {
                    SignedOn: { } signed, Kind: "Unconditional surrender",
                    TerritoryLost: >= .999
                } capitulation && signed <= date && signed >= current.WarSince &&
                    capitulation.Country == occupation.Sovereign &&
                    constitution?.Order?.Status(occupation.Sovereign)?.Claimant == occupation.Controller &&
                    constitution.States.Any(s => s.Id == occupation.Sovereign && s.Parent == occupation.Controller &&
                        s.Regions.Contains(region) && s.Since <= current.WarSince);
                var term = current.Decision == SecuritySimulation.ExpiredMandate || local != null && negotiated is not { Accepted: true } ? TerritorialTerm.ReturnControl :
                    negotiated is { Accepted: true } ? negotiated.Term :
                    CampaignPolicy.RestoreBorders(current) ? TerritorialTerm.ReturnControl :
                    CampaignAims.Term(current, state, occupation) is { } imposed ? imposed :
                    reclaimed ? TerritorialTerm.Cede :
                    governments?.GetValueOrDefault(occupation.Sovereign)?.DeploymentMandate != null && defenderExhaustion < 95 ?
                        TerritorialTerm.ReturnControl :
                    exchange.Contains(region) || (terms.AllowCessionInPeace ?? (defenderExhaustion >= 70 &&
                        (defenderAttitude >= -25 || defenderExhaustion - occupierExhaustion >= 20)))
                        ? TerritorialTerm.Cede : TerritorialTerm.ReturnControl;
                var effective = term != TerritorialTerm.Cede || date.Day == 1 || date.Year == 9999 && date.Month == 12 ? date :
                    new DateOnly(date.Year, date.Month, 1).AddMonths(1);
                if (negotiated is { Accepted: true })
                {
                    offers![offerIndex] = offers[offerIndex] with { Outcome = term, EffectiveOn = effective };
                }
                var cause = negotiated is { Accepted: true } ? negotiated.ResponseEventId : null;
                if (term == TerritorialTerm.CivilAdministration)
                {
                    occupations.Remove(region);
                    var previous = administration.GetValueOrDefault(region);
                    var recognized = openingOwners[region];
                    administration[region] = new(region, recognized, occupation.Controller,
                        previous?.AccountingAuthority ?? recognized, negotiated!.EventId, date,
                        "Civil administration established by the ratified peace agreement.", previous?.Sovereign);
                    Publish(occupation, date, events, "regional_administration_changed", "Peace agreement establishes civil administration",
                        "Civil authority changes on the day of settlement. The existing sovereignty and fiscal authority continue.", cause);
                    continue;
                }
                if (term == TerritorialTerm.ReturnControl)
                {
                    occupations.Remove(region);
                    if (administration.GetValueOrDefault(region) is { } previous && previous.Administrator != occupation.Sovereign)
                        administration[region] = previous with
                        {
                            Administrator = occupation.Sovereign,
                            AccountingAuthority = previous.Unilateral
                                ? occupation.Sovereign : previous.AccountingAuthority,
                            AgreementId = negotiated?.EventId ?? occupation.WarId,
                            EffectiveOn = date,
                            Basis = "Control restored under the peace agreement."
                        };
                    Publish(occupation, date, events, "occupation_ended", "Peace restores regional control",
                        "The peace agreement returns control to the sovereign state.", cause);
                    continue;
                }
                const string agreementType = "territorial_cession_agreed";
                decision = occupation with { CessionOn = effective, SettlementEventId = EventId(occupation, date, agreementType) };
                occupations[region] = decision;
                Publish(occupation, date, events, agreementType, "Peace agreement cedes the region",
                    FormattableString.Invariant($"The territorial and fiscal transfer takes effect on {effective:yyyy-MM-dd}."), cause);
            }
            if (decision.CessionOn is not { } cession || cession > date) continue;
            occupations.Remove(region);
            administration[region] = new(region, openingOwners[region], occupation.Controller, occupation.Controller,
                occupation.WarId, date, RegionalAdministration.CessionBasis, occupation.Controller)
            {
                ResidualResistance = CampaignAims.Active(current) is { Goal: CampaignAims.Annex } &&
                    current.Initiator == occupation.Controller ? Math.Max(.55, occupation.Resistance) : 0
            };
            Publish(occupation, date, events, "territorial_cession_effective", "Region transferred under the peace agreement",
                "The new sovereignty and fiscal authority take effect.", decision.SettlementEventId);
        }
        var currentWars = state.Disputes.Where(item => item.PeaceOn is null)
            .Select(item => (item.Id, WarId: item.ActiveWarId ?? item.Id)).ToHashSet();
        var contested = new Dictionary<string, RegionalControlDispute>(StringComparer.Ordinal);
        foreach (var item in state.ContestedControl ?? [])
        {
            if (administration.GetValueOrDefault(item.RegionId)?.EffectiveOn >= item.Since) continue;
            var region = item.RegionId;
            var sovereign = administration.GetValueOrDefault(region)?.Sovereign ?? openingOwners[region];
            var review = date.DayNumber - item.Since.DayNumber >= 30 && geography?.ContainsKey(region) == true;
            bool Supported(RegionalControlClaim claim) =>
                currentWars.Contains((claim.DisputeId, claim.WarId)) && (!review || claim.CountryId == sovereign ||
                    occupations.GetValueOrDefault(region)?.Controller == claim.CountryId ||
                    state.Defense.FirstOrDefault(f => f.CountryId == claim.CountryId) is not { Composition: not null } force ||
                    OccupationSecurity.Present(force, region) > 0);
            var remaining = item with { Claims = [.. item.Claims.Where(Supported)] };
            if (remaining.Claimants.Skip(1).Any())
            {
                contested.Add(region, remaining);
                continue;
            }

            // Losing a rival claim alone confers no title. A surviving claimant
            // also needs a victory and troops still holding the location.
            var claimant = remaining.Claims.FirstOrDefault();
            if (claimant != null && claimant.CountryId != sovereign && !occupations.ContainsKey(region) &&
                !newResults.Any(x => x.Battle.RegionId == region) &&
                state.Defense.FirstOrDefault(f => f.CountryId == claimant.CountryId) is { } holder &&
                OccupationSecurity.Present(holder, region) > 0 &&
                state.Disputes.FirstOrDefault(d => d.Id == claimant.DisputeId) is { } war &&
                war.Battles.LastOrDefault(b => b.RegionId == region) is { ClosedOn: not null } won &&
                Math.Abs(won.Score) == 100 && (won.Score > 0 ? won.LocalParties?.SideA ?? war.SideA :
                    won.LocalParties?.SideB ?? war.SideB) == claimant.CountryId &&
                !ConflictArea.ByPair[BilateralDiplomacy.Key(won.LocalParties?.SideA ?? war.SideA,
                    won.LocalParties?.SideB ?? war.SideB)].Any(a => a.Region == region && a.Share < 1 && a.Kind != "Water"))
            {
                var zone = new RegionalOccupation(region, sovereign, claimant.CountryId, war.Id, claimant.WarId, won.Id, date);
                occupations.Add(region, zone);
                Publish(zone, date, events, "region_occupied", "Region comes under military control",
                    "Only one of the competing claimants maintains a garrison in the region.");
            }
            events.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}-region_control_claims_ended-{region}"),
                "region_control_claims_ended", date, sovereign, region, "Competing claims ended",
                "The remaining military presence and the existing settlement determine control.", null));
        }
        foreach (var group in newResults.GroupBy(item => item.Battle.RegionId, StringComparer.Ordinal))
        {
            var region = group.Key;
            var arrangement = administration.GetValueOrDefault(region);
            if (arrangement?.EffectiveOn >= closingDate) continue;
            var sovereign = arrangement?.Sovereign ?? openingOwners[region];
            var candidates = group.Where(item => item.Dispute.PeaceOn is null &&
                    ((item.Battle.LocalParties?.SideA ?? item.Dispute.SideA) == sovereign ||
                     (item.Battle.LocalParties?.SideB ?? item.Dispute.SideB) == sovereign))
                .Select(item => (item.Dispute, item.Battle, Winner: item.Battle.Score > 0 ?
                    item.Battle.LocalParties?.SideA ?? item.Dispute.SideA : item.Battle.LocalParties?.SideB ?? item.Dispute.SideB))
                .OrderBy(item => item.Battle.Id, StringComparer.Ordinal).ToArray();
            if (candidates.Length == 0) continue;

            if (occupations.TryGetValue(region, out var lost) && candidates.Any(x =>
                x.Winner == sovereign && x.Dispute.Id == lost.DisputeId && x.Battle.Line != null &&
                x.Battle.Administrator == lost.Controller && x.Battle.OpenedOn >= lost.Since))
            {
                occupations.Remove(region);
                Publish(lost, date, events, "region_liberated", "Regional control restored",
                    "The sovereign regained control of the occupied region.", null);
            }
            var previous = contested.GetValueOrDefault(region);
            var claims = candidates.Select(item => new RegionalControlClaim(item.Winner, item.Dispute.Id,
                    item.Dispute.ActiveWarId ?? item.Dispute.Id)).Concat(previous?.Claims ?? []);
            if (occupations.TryGetValue(region, out var currentOccupation))
                claims = claims.Append(new(currentOccupation.Controller, currentOccupation.DisputeId, currentOccupation.WarId));
            var competing = new RegionalControlDispute(region, previous?.Since ?? date,
                [.. claims.Distinct().OrderBy(claim => claim.CountryId, StringComparer.Ordinal)
                    .ThenBy(claim => claim.DisputeId, StringComparer.Ordinal)]);
            if (competing.Claimants.Skip(1).Any())
            {
                contested[region] = competing;
                if (previous is null || !previous.Claimants.SequenceEqual(competing.Claimants))
                    events.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}-region_control_contested-{region}"),
                        "region_control_contested", date, sovereign, region, "Regional control is contested",
                        "Competing claims await a settlement. The current fiscal authority continues.", null));
                continue;
            }

            var (dispute, battle, winner) = candidates[0];
            if (ConflictArea.ByPair[BilateralDiplomacy.Key(battle.LocalParties?.SideA ?? dispute.SideA,
                battle.LocalParties?.SideB ?? dispute.SideB)]
                .Any(a => a.Region == region && a.Share < 1 && a.Kind != "Water")) continue;
            if (occupations.ContainsKey(region) || winner == sovereign || dispute.PeaceOn is not null) continue;
            var occupation = new RegionalOccupation(region, sovereign, winner, dispute.Id, dispute.ActiveWarId ?? dispute.Id, battle.Id, date);
            occupations.Add(region, occupation);
            Publish(occupation, date, events, "region_occupied", "Region comes under military control",
                "The result changes control of the region. Sovereignty and fiscal authority continue under the previous settlement.",
                FormattableString.Invariant($"{closingDate:yyyy-MM-dd}-battle_closed-{battle.Id}"));
        }

        return state with
        {
            Occupations = [.. occupations.Values],
            Administration = [.. administration.Values],
            ContestedControl = contested.Count == 0 ? null : [.. contested.Values],
            TerritorialOffers = offers?.ToImmutable()
        };
    }

    private static string EventId(RegionalOccupation item, DateOnly date, string type) =>
        FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{item.BattleId}");

    private static void Publish(RegionalOccupation item, DateOnly date, ImmutableArray<WorldEvent>.Builder events,
        string type, string title, string explanation, string? cause = null) =>
        events.Add(new(EventId(item, date, type), type, date, item.Controller,
            item.RegionId, title, explanation, cause ?? EventId(item, item.Since, "region_occupied"),
            PartnerCountryId: item.Sovereign));
}
