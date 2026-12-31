using System.Collections.Immutable;
using System.Globalization;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed record CharterArticle(string Field, string Value, string Effect, int Premium)
{
    internal bool Applies(StateCharter charter) => Value == (Field switch
    {
        "years" => charter.Years.ToString(CultureInfo.InvariantCulture),
        "terms" => charter.Terms.ToString(CultureInfo.InvariantCulture),
        "chambers" => charter.Chambers.ToString(CultureInfo.InvariantCulture),
        "assent" => charter.Assent,
        "structure" => charter.Structure,
        "ballots" => charter.Ballots,
        _ => null
    });
}

public sealed partial class FoundingMarket
{
    // One tariff feeds the editor and the binding quote. Only additional power
    // above the template and any retained rights of the same office is charged.
    private ImmutableArray<CharterArticle> Articles(GovernmentForm model, StateCharter defaults)
    {
        var list = ImmutableArray.CreateBuilder<CharterArticle>();
        var retained = model.Id == _current.Id;
        var elections = retained ? _country.Institutions?.Government?.Elections : null;
        var elected = ElectedChamber(model.Id);
        var crown = model.Executive == ExecutiveModel.Royal;
        void Add(string field, string value, string effect, int units = 0)
        {
            var cost = units <= 0 ? 0 : Math.Max(25, StatePrices.Round(.025 * units * _price.Credits));
            list.Add(new(field, value, effect, cost));
        }
        if (elected)
        {
            var length = Math.Max(defaults.Years, elections?.TermYears ?? 0);
            for (var years = 5; years <= 6; years++)
                Add("years", years.ToString(CultureInfo.InvariantCulture), crown ? "assembly" : "longer", crown ? 0 : years - length);
            if (!crown)
            {
                if (defaults.Terms > 0) Add("terms", "0", "unlimited", elections?.TermLimit == 0 ? 0 : 2);
                Add("terms", "1", "limited");
                if (defaults.Terms != 2) Add("terms", "2", "limited");
            }
            if (model.Executive != ExecutiveModel.Directory && model.Id != "elective")
                Add("chambers", "2", "upper");
        }
        if (HoldsVeto(model))
        {
            var previous = !retained ? 0 : _rules.Procedure.Assent switch
            {
                AssentRule.TwoThirds or AssentRule.Absolute => 2,
                AssentRule.Return or AssentRule.Majority or AssentRule.ThreeFifths => 1,
                _ => 0
            };
            Add("assent", "return", "defer", 1 - previous);
            Add("assent", "qualified", "qualified", 2 - previous);
        }
        else Add("assent", "return", "separate");
        Add("assent", "court", "judicial");
        if (defaults.Ballots == "binding")
        {
            var relax = retained && _rules.Civic?.MandatoryCharter != true ? 0 : 1;
            Add("ballots", "consultative", "advisory", relax);
            Add("ballots", "none", "advisory", relax);
        }
        else Add("ballots", "binding", "referendum");
        if (defaults.Structure != "federal") Add("structure", "federal", "regional");
        Add("structure", "confederation", "regional");
        return list.ToImmutable();
    }

    internal static bool ElectedChamber(string form) =>
        form is not ("party" or "absolute" or "personal" or "junta" or "clerics" or "councilCrown");

    internal static bool HoldsVeto(GovernmentForm model) =>
        model.Executive is ExecutiveModel.Presidential or ExecutiveModel.AssemblyPresident or ExecutiveModel.Royal &&
        ElectedChamber(model.Id) && model.Id != "elective" &&
        (model.Powers.Taxes is Power.Consent or Power.Propose || model.Powers.Budget is Power.Consent or Power.Propose);

    private static string ArticlesKey(StateCharter c) => FormattableString.Invariant(
        $"{c.Structure}/{c.Chambers}/{c.Years}/{c.Terms}/{c.Assent}/{c.Succession}/{c.Autonomy}/{c.Ballots}/{c.Economy}/{c.Money}/{c.Languages}/{c.Religion}/{c.Alignment}/{c.Service}/{c.Capital}") + (c.Denomination == null ? "" : "/" + c.Denomination);
}
