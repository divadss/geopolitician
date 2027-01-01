using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed record CrownDecision(CrownState State, string? Reason = null, bool Changed = false);
internal readonly record struct RoyalCourt(double Trust, double ArmyLoyalty, double Strain,
    bool Transition = false, DateOnly? JointAccession = null);

internal static class CrownCalendar
{
    internal static Dictionary<string, CrownDecision> Shared(ImmutableArray<CountryState> countries,
        ImmutableArray<CountryDefinition> definitions, DateOnly date, int seed)
    {
        var houses = new Dictionary<string, (CrownLaw Law, CrownState? State, string Member)>(StringComparer.Ordinal);
        foreach (var (index, c) in countries.Index())
        {
            if (c.Institutions?.HasState != true) continue;
            var prior = c.Institutions.Government;
            var rules = prior?.Charter ?? (prior?.NewConstitution == true ? null : definitions[index].Charter);
            if (rules?.Crown is not { SharedHouse: { } key } law) continue;
            var state = prior?.Crown;
            // A re-entering administration may have missed a review. Prefer
            // the most recent record, with a stable tie break for old saves.
            if (houses.TryGetValue(key, out var current))
            {
                var comparison = Nullable.Compare(current.State?.Reviewed, state?.Reviewed);
                if (comparison > 0 || comparison == 0 && string.CompareOrdinal(current.Member, c.Id) <= 0) continue;
            }
            houses[key] = (law, state, c.Id);
        }
        var changes = new Dictionary<string, CrownDecision>(houses.Count, StringComparer.Ordinal);
        foreach (var (key, house) in houses)
            changes.Add(key, Review(house.Law, house.State, new RoyalCourt(72, 75, 0), date,
                purpose => RandomEventCalendar.Sample(seed, date, "crown/" + purpose, key)));
        return changes;
    }

    internal static CrownState Opening(CrownLaw law, DateOnly date) =>
        new(date, law.Acceded, law.Age, law.Female, Math.Clamp(102 - Math.Pow(Math.Max(0, law.Age - 26), 2) / 82, 38, 99),
            law.ServedMonths, 0, law.HeirAge is { } age ?
                new(age, law.HeirFemale, law.Age - age < 15, 78) : null,
            Regency: law.Age < 18 && law.Rule != SuccessionLaw.ExOfficio ? Regency.Minority : Regency.None);

    private static double MonthlyMortality(int age, double health)
    {
        var annual = Math.Clamp(.0007 + .000031 * Math.Exp(.094 * age) + .008 * Math.Max(0, 29 - health), 0, .93);
        return 1 - Math.Pow(1 - annual, 1d / 12);
    }

    internal static bool Precedes(SuccessionLaw rule, Claimant candidate, Claimant? heir)
    {
        if (rule == SuccessionLaw.MaleLine && candidate.Female) return false;
        if (heir == null) return true;
        if (rule == SuccessionLaw.FamilyCouncil) return candidate.Support > heir.Support;
        if (candidate.Collateral != heir.Collateral) return !candidate.Collateral;
        if (rule == SuccessionLaw.MalePreference && candidate.Female != heir.Female) return !candidate.Female;
        return candidate.Age > heir.Age;
    }

    internal static CrownDecision Review(CrownLaw law, CrownState? previous, RoyalCourt court,
        DateOnly date, Func<string, double> draw)
    {
        if (previous == null)
        {
            var opening = Opening(law, date);
            return new(law.Rule == SuccessionLaw.ExOfficio ? opening with { Acceded = court.JointAccession } : opening);
        }
        if (previous.Reviewed >= date) return new(previous);
        if (law.Rule == SuccessionLaw.ExOfficio)
        {
            var appointment = court.JointAccession;
            var changed = previous.Acceded != null && appointment > previous.Acceded;
            var joint = previous with
            {
                Reviewed = date,
                Acceded = appointment ?? previous.Acceded,
                Generation = previous.Generation + (changed ? 1 : 0)
            };
            return new(joint, changed ? "Joint head of state changed by office" : null, changed);
        }

        var elapsed = (date.Year - previous.Reviewed.Year) * 12 + date.Month - previous.Reviewed.Month;
        var years = date.Year - previous.Reviewed.Year;
        var age = previous.Age + years;
        var normal = 100 - Math.Pow(Math.Max(0, age - 26), 2) / 82;
        var health = Math.Clamp(previous.Health + .035 * (normal - previous.Health) +
            2.4 * (draw("health") - .5) - (draw("illness") < .001 + .0004 * Math.Max(0, age - 52) ? 18 : 0), 0, 100);
        Claimant? Age(Claimant? person) => person == null ? null : person with { Age = person.Age + years };
        var s = previous with
        {
            Reviewed = date,
            Age = age,
            Health = health,
            MandateMonths = previous.MandateMonths + elapsed,
            Heir = Age(previous.Heir),
            Challenger = Age(previous.Challenger)
        };
        bool Female(string key) => law.Rule is SuccessionLaw.Equal or SuccessionLaw.MalePreference && draw(key) < .49;
        Claimant Relative() => new(24 + (int)(draw("kin age") * 43), Female("kin sex"), true,
            Math.Clamp(30 + .35 * court.ArmyLoyalty + 25 * draw("kin support"), 15, 95));
        Claimant? NextHeir(int incomingAge)
        {
            if (law.Rule == SuccessionLaw.Elective) return null;
            if (law.Rule == SuccessionLaw.FamilyCouncil || incomingAge < 21 || draw("line") < .13)
                return Relative();
            var gap = 20 + (int)(draw("generation") * 17);
            if (incomingAge < gap) return Relative();
            return new(incomingAge - gap, Female("heir sex"), false, 62 + 28 * draw("heir support"));
        }
        CrownDecision Install(Claimant candidate, string reason, int? votes = null)
        {
            var successor = new CrownState(date, date, candidate.Age, candidate.Female,
                Math.Clamp(102 - .65 * Math.Max(0, candidate.Age - 34) + 10 * (draw("incoming") - .5), 35, 100),
                0, s.Generation + 1, NextHeir(candidate.Age), Regency: candidate.Age < 18 ?
                    Regency.Minority : Regency.None, CouncilSupport: votes);
            return new(successor, reason, true);
        }
        CrownDecision Elect()
        {
            var rounds = s.Rounds + 1;
            var support = (int)Math.Clamp(Math.Round(.35 * court.Trust + .15 * court.ArmyLoyalty +
                45 * draw("electors") + 12 * rounds - .15 * court.Strain), 1, 100);
            if (support < (law.TermYears > 0 ? 51 : 67))
                return new(s with { Regency = Regency.Interregnum, Rounds = rounds, CouncilSupport = support },
                    rounds == 1 ? "Electoral council called a further ballot" : null);
            var candidate = new Claimant((law.TermYears == 0 ? 51 : 38) + (int)(draw("elected age") * 31),
                false, true, support);
            return Install(candidate, "Elective sovereign chosen", support);
        }
        if (s.Regency == Regency.Interregnum) return Elect();
        if (s is { Regency: Regency.Disputed, Heir: { } claimant, Challenger: { } rival })
        {
            var margin = claimant.Support - rival.Support + .25 * (court.ArmyLoyalty - 50) +
                35 * (draw("arbitration") - .5);
            if (Math.Abs(margin) < 15 - 2 * s.Rounds)
                return new(s with { Rounds = s.Rounds + 1 });
            return Install(margin >= 0 ? claimant : rival, margin >= 0 ?
                "Royal succession upheld" : "Rival claim to the crown accepted");
        }

        if (s.Heir is { } h && (h.Age >= 108 || draw("heir mortality") < MonthlyMortality(h.Age, 80)))
            s = s with { Heir = null };
        if (law.Rule != SuccessionLaw.Elective && age is >= 20 and <= 52 &&
            (s.Heir == null || s.Heir.Collateral || law.Rule == SuccessionLaw.MalePreference && s.Heir.Female) &&
            draw("issue") < .011)
        {
            var child = new Claimant(0, draw("issue sex") < .49, false, 75);
            if (Precedes(law.Rule, child, s.Heir)) s = s with { Heir = child };
        }
        if (law.Rule == SuccessionLaw.FamilyCouncil && date.Month == 1)
        {
            var challenger = Relative();
            if (Precedes(law.Rule, challenger, s.Heir)) s = s with { Heir = challenger };
        }
        var died = previous.Health <= 0 || age >= 110 || health < 3 || draw("mortality") < MonthlyMortality(age, previous.Health);
        var retire = .00018 * Math.Max(0, age - 62) + .0008 * Math.Max(0, 40 - health) +
            (court.Transition && age >= 50 ? .025 : 0) +
            .00022 * Math.Max(0, court.Strain - court.Trust - 25);
        var abdicate = !died && age >= 35 && (s.Heir?.Age >= 18 || law.Rule == SuccessionLaw.Elective) &&
            draw("abdication") < retire;
        var due = law.TermYears > 0 && s.MandateMonths >= 12 * law.TermYears;
        if (law.Rule == SuccessionLaw.Elective && (due || died || abdicate))
        {
            if (due && !died && !abdicate && !law.Rotating &&
                draw("renewal") < Math.Clamp(.38 + .006 * court.Trust - .003 * court.Strain, .10, .95))
                return new(s with { MandateMonths = 0, Rounds = 0, CouncilSupport = (int)Math.Clamp(court.Trust + 10, 51, 100) },
                    "Elective sovereign confirmed");
            return Elect();
        }
        if (died || abdicate)
        {
            var designated = s.Heir ?? Relative();
            var dispute = Math.Clamp((s.Heir == null ? .16 : .025) + (designated.Collateral ? .09 : 0) +
                .004 * (court.Strain - court.Trust) + .003 * (58 - designated.Support), 0, .72);
            if (draw("challenge") < dispute)
                return new(s with { Regency = Regency.Disputed, Rounds = 1, Heir = designated, Challenger = Relative() },
                    "Royal succession contested");
            return Install(designated, abdicate ? "Sovereign abdicated" : "Dynastic succession");
        }
        var regency = age < 18 ? Regency.Minority : health < 28 ||
            previous.Regency == Regency.Incapacity && health < 43 ? Regency.Incapacity : Regency.None;
        return new(s with { Regency = regency }, regency == previous.Regency ? null :
            regency == Regency.None ? "Regency ended" : "Regency began");
    }

    internal static bool Propose(CrownMemory memory, DateOnly date, double proposal) =>
        memory.Since <= date.AddYears(-5) && !(memory.LastBallot > date.AddYears(-8)) &&
        proposal < Math.Clamp((memory.Support - 24) / 450, 0, .09);

    internal static bool Ratify(CrownMemory memory, double legitimacy, double mobilization, double ratification) =>
        memory.Support + .25 * (55 - legitimacy) + .12 * (mobilization - 40) + 20 * (ratification - .5) > 50;
}
