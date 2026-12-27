using WorldSim.Core;

namespace WorldSim.Server;

internal sealed record ServiceReformView(string Stage, double Progress, double Opposition, DateOnly? Poll, double? Yes)
{
    internal static ServiceReformView Describe(ContractReform reform) =>
        new(reform.Stage, reform.Progress, reform.Opposition, reform.Poll, reform.Yes);
}

internal sealed record InstitutionView(string Form, string Succession, string Legislature, string Executive,
    bool Estimated, double Capacity, InstitutionRules Laws, InstitutionRules Practice, DateOnly Since, string? Arrangement,
    PoliticalPreferences Preferences, PoliticalProgramView[] Programs, DateOnly? EffectiveOn, double? TransitionProgress,
    string? CauseId, PartyPlatform? CoalitionProgramme, bool HasHistoricalEvidence, AccessState? Access, string? TradePartner, string? EconomicZone)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ConstitutionalReport? Constitution { get; init; }
    public ServiceReformView? ServiceReform { get; init; }
    public IReadOnlyDictionary<string, ServiceReformView>? RegionalContracts { get; init; }
}

internal sealed record PoliticalProgramView(string Affiliation, double EconomicFreedom, double SocialProgress);

internal sealed record RegionalBallotView(long Eligible, long Turnout, string Allocation, IReadOnlyList<RegionalVoteView> Groups)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? DistrictRegion { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<int>? DistrictSizes { get; init; }
}

internal sealed record RegionalVoteView(string Affiliation, long Votes, int? Seats,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    long? ListVotes = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    int? ListSeats = null);

internal static class InstitutionViews
{
    public static double[] Scores(PoliticalAxes axes) =>
    [
        axes.Competition, axes.ExecutiveChecks, axes.CivilLiberties, axes.Economic.Index, axes.SocialProgress,
        axes.Decentralization, axes.DirectParticipation, axes.Secularity, axes.MarketCoordination, axes.Redistribution,
        axes.CivilianControl, axes.InternationalOpenness,
    ];

    public static string Regime(CountryDefinition country, InstitutionState? state)
    {
        if (state?.Government != null && state.HasState) return RegimeState.Classification(country, state);
        if (state is null) return country.Regime;
        if (!state.HasState) return state.Arrangement ?? "Stateless administration";
        if (country.Regime is "International administration" or "Disputed administration") return country.Regime;
        var axes = state.Practice.Axes;
        if (country.InstitutionEvidence is not null || country.Regime is "Constitutional monarchy" or "Interim self-government")
        {
            var opening = InstitutionProfiles.Opening(country).Practice.Axes;
            if (axes.Competition == opening.Competition && axes.ExecutiveChecks == opening.ExecutiveChecks &&
                axes.CivilLiberties == opening.CivilLiberties)
                return country.Regime;
        }
        if (axes.Competition >= 80 && axes.ExecutiveChecks >= 75 && axes.CivilLiberties >= 75) return "Liberal democracy";
        if (axes.Competition >= 60) return "Electoral democracy";
        if (axes.Competition >= 32 && country.Regime != "Unspecified") return "Electoral autocracy";
        return axes.Competition < 32 ? "Closed autocracy" : country.Regime;
    }

    public static InstitutionView Describe(CountryDefinition country, CountryState state, InstitutionalProfile opening,
        InstitutionState? current, DateOnly date, WorldState? political = null)
    {
        var government = state.Assembly?.Cabinet ?? [];
        var groups = country.Assembly?.Parties;
        var parties = groups is null ? [] : government.Where(groups.ContainsKey).Select(id =>
        {
            var group = groups[id];
            var (market, social) = PartyPlatform.ForParty(group, date);
            return new PoliticalProgramView(PoliticalViews.PartyLabel(group.Name), market, social);
        }).ToArray();
        var total = government.Sum(id => state.Assembly?.Seats.GetValueOrDefault(id) ?? 0);
        PartyPlatform? compromise = null;
        if (government.Count > 1 && groups is not null && government.All(groups.ContainsKey) && total > 0)
        {
            var goals = government.Select(id => (Seats: state.Assembly!.Seats.GetValueOrDefault(id),
                Platform: PartyPlatform.ForParty(groups[id], date))).ToArray();
            compromise = new(goals.Sum(goal => goal.Seats * goal.Platform.EconomicFreedom) / total,
                goals.Sum(goal => goal.Seats * goal.Platform.SocialProgress) / total);
        }
        var order = current?.Government;
        var charter = PoliticalViews.Rules(state, country);
        var contractual = current?.ContractReform is { Progress: 1 } && !current.HasState;
        return new(contractual ? "Anarcho-capitalism" : order?.Form ?? opening.Form,
            contractual ? "Not applicable" : order?.Suspended == true ? "Suspended" : charter?.Succession ?? opening.Succession,
            contractual ? "Not applicable" : order?.Suspended == true ? "Suspended" : state.Assembly?.Chamber ??
                (order?.NewConstitution == true ? "National Assembly" : opening.Legislature),
            contractual ? "Contractual providers" : order?.Suspended == true ? order.Authority : charter?.System ?? opening.Executive,
            true, state.Society?.Administration / 100 ?? opening.Capacity,
            current?.Laws ?? opening.Laws, current?.Practice ?? opening.Practice,
            current?.Since ?? default, current?.Arrangement, opening.Preferences, parties,
            current?.Transition?.EffectiveOn, current?.Transition?.Progress, current?.LastChangeId, compromise,
            country.InstitutionEvidence is not null, state.Access, country.Access?.Patron,
            country.Regions.FirstOrDefault(r => r.Id == country.Access?.Zone)?.Name)
        {
            Constitution = political == null || charter == null ? null :
                ConstitutionalReport.Describe(country, state, opening, charter, political),
            ServiceReform = current?.ContractReform is { } reform ? ServiceReformView.Describe(reform) : null,
            RegionalContracts = current?.RegionalContracts?.ToDictionary(p => p.Key, p => ServiceReformView.Describe(p.Value))
        };
    }

    public static RegionalBallotView? Ballot(CountryState state, CountryDefinition country, RegionalBallot? ballot)
    {
        if (ballot is null) return null;
        var allocation = ballot.Tier switch
        {
            SeatTier.NationalList => "District winners keep their seats. List votes determine national representation.",
            SeatTier.RegionalList => "The regional list fills the gap between each party’s entitlement and its district seats.",
            SeatTier.ParallelNational => "Local candidates compete for district seats. Separate list votes determine national list seats.",
            SeatTier.TerritorialCompensation => "Regional lists earn seats locally. Unused votes for candidates and lists determine national compensation.",
            SeatTier.SingleChoice => "Each voter chooses one candidate. The candidates with the most votes in each district win its seats.",
            SeatTier.Transferable => "First preferences are shown here. Each district transfers surplus votes and preferences from eliminated candidates.",
            SeatTier.SingleVote => "One vote elects local candidates and counts towards party seats nationally.",
            SeatTier.Adjustment => "Fixed seats are shown here. Adjustment seats are allocated nationally.",
            _ when ballot.ListVotes != null => "District seats are shown here. List seats are allocated by block.",
            _ when country.Assembly?.Constituencies?.Allocation == "plurality" => "Regional plurality vote",
            _ when country.Assembly?.Constituencies?.Allocation == "regionalProportional" => "Regional proportional vote",
            _ => "National allocation from regional votes"
        };
        // A party may have a list but no local candidate, or disappear
        // after the election. Keep its votes and use the archived label.
        var ids = ballot.Votes.Keys;
        if (ballot.ListVotes != null) ids = ids.Union(ballot.ListVotes.Keys, StringComparer.Ordinal);
        if (ballot.Seats != null) ids = ids.Union(ballot.Seats.Keys, StringComparer.Ordinal);
        if (ballot.ListSeats != null) ids = ids.Union(ballot.ListSeats.Keys, StringComparer.Ordinal);
        var groups = ids.OrderByDescending(id => ballot.ListVotes?.GetValueOrDefault(id) ?? ballot.Votes.GetValueOrDefault(id))
            .ThenBy(id => id, StringComparer.Ordinal)
            .Select(id => new RegionalVoteView(PoliticalViews.Party(state, country, id), ballot.Votes.GetValueOrDefault(id),
                ballot.Seats?.GetValueOrDefault(id), ballot.ListVotes?.GetValueOrDefault(id),
                ballot.ListSeats?.GetValueOrDefault(id))).ToArray();
        return new(ballot.Eligible, ballot.Turnout, allocation, groups)
        {
            DistrictRegion = ballot.DistrictRegion,
            DistrictSizes = ballot.DistrictSizes
        };
    }
}
