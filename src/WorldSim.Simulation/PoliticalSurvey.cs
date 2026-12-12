using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PoliticalMonth
{
    private (ImmutableArray<Constituency> Regions, ImmutableArray<Electorate> Groups, double Turnout) Survey(
        IEnumerable<(RegionDefinition, RegionState, long)> regions, List<PoliticalParty> parties, PowerBalance power, double memory)
    {
        var national = InstitutionProfiles.Opening(country).Preferences;
        var ages = society.Ages;
        var adults = Math.Max(1, ages.WorkingAge + ages.Seniors);
        var seniors = ages.Seniors / (double)adults;
        var youth = Math.Clamp(ages.Children / (double)adults * .58, .08, .32) * (1 - seniors);
        var adultShare = Math.Clamp((adults - ages.WorkingAge * .06) / (double)Math.Max(1, society.Observation.Population), 0, 1);
        string[] labels = ["Young adults", "Retired", "Lower-income households", "Rural producers",
            "Industrial workers", "Skilled services", "Small businesses"];
        var population = new double[labels.Length];
        var approval = new double[labels.Length];
        var affinities = new double[labels.Length, parties.Count];
        var constituencies = ImmutableArray.CreateBuilder<Constituency>();
        double cast = 0, electorate = 0;
        var incumbent = parties.FirstOrDefault(p => p.Id == Incumbent) ?? parties.MaxBy(p => p.Base)!;
        var previousIndex = prior?.Parties.Select((p, index) => (p.Id, index)).ToDictionary(x => x.Id, x => x.index);
        var old = prior?.Regions.ToDictionary(r => r.Id);
        var governing = parties.Select(p => p == incumbent || state.Assembly?.Cabinet?.Contains(p.Id) == true).ToArray();
        foreach (var (definition, region, residents) in regions)
        {
            var local = InstitutionProfiles.Region(national, country, definition);
            var last = old?.GetValueOrDefault(region.Id);
            var eligible = (long)Math.Round(residents * adultShare);
            var urban = region.Community?.Urban ?? Math.Clamp(Math.Log10(1 + residents / Math.Max(1, definition.AreaKm2)) / 3.2, .08, .97);
            var industry = Math.Clamp(definition.IndustrialShare, 0, 1);
            var education = Math.Clamp(region.EducationCoverage, 0, 1);
            var rest = 1 - seniors - youth;
            var poor = Math.Clamp(.13 + economy.Households.Poverty * .65 + (1 - region.Employment) * .5, .1, .58);
            var rural = (1 - urban) * .52;
            var workers = (1 - rural) * industry;
            var skilled = (1 - workers - rural) * (.33 + education * .49);
            double[] shares = [youth, seniors, rest * poor, rest * (1 - poor) * rural, rest * (1 - poor) * workers,
                rest * (1 - poor) * skilled, rest * (1 - poor) * Math.Max(0, 1 - rural - workers - skilled)];
            var support = new double[parties.Count];
            var alignment = new double[parties.Count];
            var satisfaction = Score(.42 * memory + .36 * region.Satisfaction + .12 * (state.Society?.LivingStandard ?? region.Satisfaction) + .1 * power.Approval - 20 * (1 - region.Employment));
            var authority = Adjust(last?.Authority ?? 75, 35 + satisfaction * .45 + power.Loyalty * .24
                - (society.Pressure?.Severity ?? 0) * 28 - local.Disagreement * .2 + (last?.Council == incumbent.Name ? 5 : last?.Mayor == incumbent.Name ? 2 : 0), .13);
            var turnout = Math.Clamp(54 + .10 * power.Legitimacy + education * 7 + seniors * 14 - youth * 12 +
                local.Disagreement * .16 + parties.Max(p => p.Campaign) * .09 + (country.Id is "AUS" or "BEL" or "BRA" ? 15 : 0)
                + Math.Max(0, 30 - power.Competition) * .63 - (100 - authority) * .13, 22, 98);
            if (country.PoliticalBaseline?.Turnout is { } anchor)
                turnout = Math.Clamp(.68 * anchor + .32 * turnout + (power.Legitimacy - 55) * .08, 20, 98);
            for (int group = 0; group < shares.Length; group++)
            {
                var count = shares[group] * Math.Max(1, eligible);
                var market = Score(local.EconomicFreedom + group switch { 2 => -21, 4 => -12, 6 => 22, 5 => 8, _ => -5 });
                var social = Score(local.SocialProgress + (state.Society?.GenerationShift ?? 0) + group switch { 0 => 18, 1 => -17, 3 => -14, 5 => 12, _ => 0 });
                var preference = new Manifesto(market, 100 - market, Score(100 - market + (group is 1 or 2 ? 18 : 0)),
                    social, social, (market + social) / 2, (social + axes.InternationalOpenness) / 2,
                    Score(social + (group == 0 ? 18 : 0)), group == 3 ? 73 : axes.Decentralization,
                    Score(social + local.Disagreement * .4), (axes.Secularity + social) / 2, 100 - social);
                var classApproval = state.Society?.Strata[group switch { 2 => 0, 6 => 2, _ => 1 }].Approval ?? satisfaction;
                var rating = Score(.78 * satisfaction + .22 * classApproval - group switch
                {
                    0 => economy.Labour.YouthRate * 38 + economy.Housing.RentBurden * 14,
                    1 => Math.Max(0, economy.Inflation ?? 0) * 40,
                    2 => economy.Households.Poverty * 35,
                    4 => 35 * (1 - region.Employment),
                    6 => (economy.Funding?.Stress ?? 0) * 22,
                    _ => 0
                });
                population[group] += count;
                approval[group] += count * rating;
                for (int i = 0; i < parties.Count; i++)
                {
                    var p = parties[i];
                    var bonus = (governing[i] ? 1 : -.5) * (rating - 53) + (p.Credibility - 50) * .46 +
                        (p.Leader.Appeal - 50) * (system.Preferential ? .35 : .15) + p.Campaign * .11;
                    var attraction = Math.Exp((bonus - preference.Distance(p.Program) * 1.65) / 35);
                    alignment[i] = Math.Max(.15, p.Base) * (p.Loyalty / 130 + (1 - p.Loyalty / 130) * attraction);
                }
                Normalize(alignment);
                for (int i = 0; i < parties.Count; i++)
                {
                    affinities[group, i] += alignment[i] * count;
                    support[i] += alignment[i] * shares[group];
                }
            }
            for (int i = 0; i < support.Length; i++)
            {
                var index = previousIndex?.GetValueOrDefault(parties[i].Id, -1) ?? -1;
                support[i] = Adjust(index >= 0 && last != null ? last.Support[index] : parties[i].Support, support[i], .19);
            }
            Normalize(support);
            var council = last?.Council;
            var mayor = last?.Mayor;
            if (power.Competition >= 38 && date.Month == 10 && parties.Any(p => p.Admitted))
            {
                var ranked = Enumerable.Range(0, support.Length).Where(i => parties[i].Admitted);
                if (date.Year % 4 == 0) council = parties[ranked.MaxBy(i => support[i])].Name;
                if (date.Year % 4 == 2) mayor = parties[ranked.MaxBy(i => support[i] * (.6 + parties[i].Leader.Appeal / 100))].Name;
            }
            constituencies.Add(new(region.Id, definition.Name, eligible, turnout, authority, [.. support], council, mayor));
            cast += turnout * eligible;
            electorate += eligible;
        }
        var groups = labels.Select((label, g) => new Electorate(label, population[g] * 100 / Math.Max(1, population.Sum()),
            approval[g] / Math.Max(1, population[g]), parties[Enumerable.Range(0, parties.Count).MaxBy(i => affinities[g, i])].Name));
        return (constituencies.ToImmutable(), [.. groups], cast / Math.Max(1, electorate));
    }
}
