using System.Collections.Immutable;
using System.Globalization;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class RandomEventMonth
{
    private readonly Dictionary<(string Effect, int Target), EventImpact> _effects = [];
    private readonly Dictionary<string, double> _relations = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (BilateralScore Previous, double Delta)> _diplomacy = new(StringComparer.Ordinal);

    public ImmutableArray<RandomEventOccurrence>? Occurrences { get; set; }
    public EventImpact Get(string effect, int target) => _effects.GetValueOrDefault((effect, target));

    public void Add(string effect, int target, double amount, string cause)
    {
        var key = (effect, target);
        var previous = _effects.GetValueOrDefault(key);
        _effects[key] = new(previous.Delta + amount, previous.Cause ?? cause);
    }

    public void AddRelation(string pair, BilateralScore previous, DisputeState? dispute, double amount)
    {
        if (dispute is not null)
        {
            _relations[dispute.Id] = _relations.GetValueOrDefault(dispute.Id) + amount;
            return;
        }

        var delta = _diplomacy.GetValueOrDefault(pair).Delta;
        _diplomacy[pair] = (previous, delta + amount);
    }

    public SecurityState? ApplyRelations(SecurityState? security)
    {
        if (security is null || (_relations.Count == 0 && _diplomacy.Count == 0)) return security;
        var standings = security.DiplomaticRelations;
        if (_diplomacy.Count > 0)
        {
            standings = (standings ?? ImmutableDictionary<string, BilateralScore>.Empty)
                .SetItems(_diplomacy.Select(entry =>
                    KeyValuePair.Create(entry.Key, entry.Value.Previous.Shift(entry.Value.Delta))));
        }
        return security with
        {
            DiplomaticRelations = standings,
            Disputes = _relations.Count == 0 ? security.Disputes : [.. security.Disputes.Select(dispute =>
                _relations.TryGetValue(dispute.Id, out var amount)
                    ? dispute with { AttitudeA = Math.Clamp(dispute.AttitudeA + amount, -100, 100),
                        AttitudeB = Math.Clamp(dispute.AttitudeB + amount, -100, 100) } : dispute)],
        };
    }

    public Dictionary<int, HarvestAdjustment>? AdjustHarvest(Dictionary<int, HarvestAdjustment>? adjustments, int regions)
    {
        for (var index = 0; index < regions; index++)
        {
            var effect = Get("harvest", index);
            if (effect.Cause is not { } cause) continue;
            adjustments ??= [];
            var previous = adjustments.GetValueOrDefault(index);
            var lostShare = 1 - (1 - previous.LostShare) * effect.Factor;
            adjustments[index] = new(lostShare, previous.CauseId ?? cause);
        }
        return adjustments;
    }

    public static string Describe(RandomEventRule rule)
    {
        if (rule.Effect == "credit")
            return rule.Amount > 0
                ? "Událost snižuje sazbu nových úvěrů. Objem úvěrů dál omezuje kapitál a likvidita bank."
                : "Událost zvyšuje sazbu nových úvěrů a omezuje částku, kterou banky mohou půjčit.";
        var indicator = rule.Effect switch
        {
            "harvest" => "objem souhrnné sklizně",
            "production" => "dostupná výrobní kapacita",
            "tourism" => "poptávka návštěvníků",
            "school" => "dostupná kapacita škol",
            "care" => "dostupná kapacita péče",
            "approval" => "podpora vlády",
            "safety" => "pocit bezpečí",
            "relations" => "skóre vzájemných diplomatických vztahů",
            _ => null,
        };
        if (indicator is null) return "Prezidentský úřad přebírá dočasný nástupce do řádného předání mandátu.";
        var points = rule.Effect is "approval" or "safety" or "relations";
        var amount = Math.Abs(rule.Amount) * (points ? 1 : 100);
        var unit = (points, amount) switch
        {
            (false, _) => "%",
            (_, 1) => "bod",
            (_, 2 or 3 or 4) => "body",
            _ when amount == Math.Truncate(amount) => "bodů",
            _ => "bodu",
        };
        var magnitude = amount.ToString("0.##", CultureInfo.GetCultureInfo("cs-CZ"));
        return $"V modelu se {(rule.Amount > 0 ? "zvyšuje" : "snižuje")} {indicator} o {magnitude} {unit}.";
    }
}

internal readonly record struct EventImpact(double Delta, string? Cause)
{
    public double Factor => 1 + Math.Clamp(Delta, -0.75, 0.75);
}
