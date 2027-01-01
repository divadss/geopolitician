using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Only existing commercial links are eligible. The scenario and prior saves
// remain immutable. The next daily step applies the dated decision.
internal sealed class TradePolicy
{
    private readonly VotingBody? _forum;
    private readonly HashSet<(string, string)> _food;
    private readonly HashSet<(string, string)> _energy;

    // Precautionary restrictions and wartime measures both enter the mutable
    // ledger. Missing either kind invalidates the effective engine every day.
    private const string Precaution = "precaution-";
    private const string Measure = "measure-";
    internal static bool IsDynamic(EnergySanction restriction) =>
        restriction.Id.StartsWith(Precaution, StringComparison.Ordinal) ||
        restriction.Id.StartsWith(Measure, StringComparison.Ordinal);

    internal TradePolicy(Scenario scenario)
    {
        var owner = ArmyFormations.RegionOwners(scenario);
        _forum = scenario.Security?.VotingBodies?.FirstOrDefault(b => b.Id == ModeledTradeCase.Forum);
        _food = (scenario.FoodMarket?.Links ?? []).Where(l => l.MonthlyCapacity > 0 && !l.EmergencyImport)
            .Select(l => (owner[l.FromRegionId], owner[l.ToRegionId])).ToHashSet();
        _energy = scenario.EnergyLinks.Where(l => l.MonthlyUnits > 0)
            .Select(l => (owner[l.FromRegionId], owner[l.ToRegionId])).ToHashSet();
    }

    internal WorldState Review(WorldState world)
    {
        if (world.Security is not { } security) return world;
        var measures = security.Measures ?? [];
        var opening = measures.Length;
        var date = world.Date;
        var countries = world.Countries.ToDictionary(c => c.Id);
        foreach (var service in security.Intelligence ?? [])
            foreach (var report in service.Reports)
            {
                if (report is not { Kind: "warning", Observation.Activity: "Concentration", Confidence: >= 80, ConfirmedOn: null } ||
                    date.DayNumber - report.On.DayNumber is < 0 or >= 14 || service.CountryId != report.Concerned &&
                    security.DefensePacts?.Any(p => p.Owes(service.CountryId, report.Concerned)) != true ||
                    countries.GetValueOrDefault(service.CountryId)?.Institutions?.HasState != true ||
                    countries.GetValueOrDefault(report.Subject)?.Institutions?.HasState != true ||
                    !_energy.Contains((service.CountryId, report.Subject)) ||
                    measures.Any(x => x.Restriction.Issuer == service.CountryId &&
                        x.Restriction.Target == report.Subject && x.Restriction.EndsOn > date)) continue;
                var id = $"{Precaution}{service.CountryId}-{report.Subject}-{date:yyyyMMdd}";
                measures = measures.Add(new(new EnergySanction(id, service.CountryId, report.Subject, date,
                    date.AddDays(1), date.AddDays(15), date.AddDays(30), .08, "Preventive export restriction", Instrument: SanctionInstrument.Energy), null));
            }
        foreach (var dispute in security.Disputes.Where(d => d.PeaceOn == null && d.WarSince != null))
        {
            if (WarAccountability.Severe(dispute) && (dispute.Chronicle?.FirstContact <= date ||
                CampaignAims.Existential(dispute.Responsibility?.Goal)))
                foreach (var issuer in dispute.Responsibility!.Coalition)
                    if (!dispute.Involves(issuer)) Consider(issuer, dispute.Responsibility.Attacker, coordinated: true);
            foreach (var response in dispute.Politics?.Responses ?? [])
                if (response.Decision == "Economic sanctions") Consider(response.CountryId, response.Partner);
            if (dispute.Initiator is { } actor && dispute.Chronicle?.Operation?.Posture == "Embargo")
                Consider(actor, actor == dispute.SideA ? dispute.SideB : dispute.SideA);
            if (dispute.DomesticOpposition == null && dispute.Chronicle?.Days >= 30)
            {
                Consider(dispute.SideA, dispute.SideB);
                Consider(dispute.SideB, dispute.SideA);
            }

            void Consider(string issuer, string target, bool coordinated = false)
            {
                if (issuer == target || countries.GetValueOrDefault(issuer)?.Institutions?.HasState != true ||
                    countries.GetValueOrDefault(target)?.Institutions?.HasState != true) return;
                var pair = (issuer, target);
                if (!_food.Contains(pair) && !_energy.Contains(pair)) return;
                var id = FormattableString.Invariant($"{Measure}{issuer}-{target}-{dispute.Id}-{dispute.WarSince:yyyyMMdd}");
                if (measures.Any(x => x.Restriction.Id == id || x.Restriction.Issuer == issuer &&
                    x.Restriction.Target == target && x.Restriction.EndsOn > date)) return;
                var instrument = _energy.Contains(pair) && (coordinated || !_food.Contains(pair))
                    ? SanctionInstrument.Energy : SanctionInstrument.Staples;
                var restriction = new EnergySanction(id, issuer, target, date.AddDays(1), date.AddDays(8),
                    date.AddMonths(3), date.AddMonths(18), coordinated && instrument == SanctionInstrument.Staples ? .08 : .20,
                    coordinated ? "Coordinated response to aggression" : "Temporary commercial export restriction",
                    EndIfDisputeSettled: dispute.Id, Instrument: instrument);
                TradeCaseDefinition? challenge = null;
                if (instrument == SanctionInstrument.Staples && _forum != null)
                {
                    var proposed = new TradeCaseDefinition("review-" + id, "Commercial food export restriction",
                        _forum.Id, target, issuer, date.AddDays(15), Panel: new(30, 180, 60,
                            "The panel requests withdrawal of the export restriction.", id, 60, .12,
                            new(90, 30, "The review confirms the finding."), new(30, 45)));
                    if (TradeCaseState.HaveStanding(_forum, security, proposed, date, world.Countries)) challenge = proposed;
                }
                measures = measures.Add(new(restriction, challenge));
            }
        }
        return opening == measures.Length ? world : world with { Security = security with { Measures = measures } };
    }

    internal static TradeCaseState Respond(TradeCaseDefinition item, TradeCaseState row, DateOnly date,
        ImmutableArray<WorldEvent>.Builder events)
    {
        var age = date.DayNumber - row.RequestedOn.DayNumber;
        var panel = row.Panel;
        if (age >= 7 && row.RepliedOn == null && row.PanelRequestedOn == null)
            return Publish(row with { RepliedOn = date }, "trade-reply", "Government responds to consultation request");
        if (age >= 21 && row.TalksOn == null && row.PanelRequestedOn == null)
            return Publish(row with { TalksOn = date }, "trade-talk", "Trade consultations begin");
        if (date >= row.PanelEligibleOn && row.PanelRequestedOn == null)
            return Publish(row with { PanelRequestedOn = date }, "trade-panel", "Trade dispute panel requested", true);
        if (panel is { ImplementationDueOn: { } due, ImplementationOrderedOn: null, ImplementedOn: null } &&
            date >= due.AddDays(-7))
            return Publish(row with { Panel = panel with { ImplementationOrderedOn = date } },
                "trade-implement", "Government orders implementation of the trade finding");
        if (panel?.ImplementedOn < date && panel.Reviews is not { Length: > 0 })
            return Publish(row with { Panel = panel with { Reviews = [new(date, Id("trade-review"))] } },
                "trade-review", "Compliance review requested", true);
        return row;

        string Id(string kind) => $"{kind}-{item.Id}";
        TradeCaseState Publish(TradeCaseState revised, string kind, string title, bool complainant = false)
        {
            events.Add(new(Id(kind), kind, date, complainant ? item.Complainant : item.Respondent, null,
                title, item.Title, "trade-case-" + item.Id, PartnerCountryId: complainant ? item.Respondent : item.Complainant));
            return revised;
        }
    }
}
