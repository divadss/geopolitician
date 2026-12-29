using WorldSim.Core;

namespace WorldSim.Simulation;

// A convention is an institutional bargain, not a replay of the starting election catalog.
internal static class CharterDraft
{
    internal static RegimeState Founding(CountryState parent, DateOnly independence, int regions,
        FoundingMandate? local = null)
    {
        var practice = parent.Institutions!.Practice.Axes;
        var previous = parent.Institutions.Government;
        var strength = Math.Clamp(.45 * practice.ExecutiveChecks + .35 * practice.CivilianControl +
            .2 * (parent.Society?.Administration ?? 50), 0, 100);
        var rules = new ConstitutionalRules(ExecutiveModel.Transitional, HeadSelection.Appointment, 35,
            regions > 1 && practice.Decentralization > 55 ? StateStructure.Devolved : StateStructure.Unitary);
        var level = practice.Competition < 27 ? RegimeState.Closed : RegimeState.Restricted;
        var approval = local?.Approval ?? 50;
        var alignment = local?.Alignment ?? 0;
        // A garrison that joined the new authority by choice has a stronger
        // stake in it, but its officers also carry greater political weight.
        var loyalty = .20 * (previous?.ArmyLoyalty ?? 45) + .36 * approval + .24 * practice.CivilianControl +
            .20 * (50 + 50 * alignment);
        var ambition = .35 * (previous?.OfficerAmbition ?? 45) + .40 * (100 - practice.CivilianControl) +
            .25 * (40 + 60 * alignment);
        return new(independence, independence, level, rules.Form, rules.System, RegimeState.Interim,
            0, loyalty, ambition, strength)
        {
            FoundingApproval = local?.Approval,
            SecurityLoyalty = .5 * approval + .5 * strength,
            NewConstitution = true,
            Charter = rules,
            Cooldown = 6,
            History = [new(independence, "Founding convention convened", level, rules.Form, RegimeState.Interim)]
        };
    }

    // Existing saves may contain an elected post-revolution government but no
    // charter. Infer its rules from that settlement, never from its predecessor.
    internal static ConstitutionalRules Recover(RegimeState government)
    {
        var seat = government.System switch
        {
            RegimeState.Dual => ExecutiveModel.Dual,
            RegimeState.Presidential when !government.Monarchy => ExecutiveModel.Presidential,
            _ when government.Authority == "Single-party state" => ExecutiveModel.Party,
            _ when government.Authority == "Theocracy" => ExecutiveModel.Council,
            _ when government.Level == RegimeState.Closed && !government.Suspended => ExecutiveModel.Presidential,
            _ => ExecutiveModel.Parliamentary
        };
        var head = government.Monarchy ? HeadSelection.Hereditary : seat switch
        {
            ExecutiveModel.Party => HeadSelection.PartyCongress,
            ExecutiveModel.Council => HeadSelection.ReligiousCouncil,
            ExecutiveModel.Presidential or ExecutiveModel.Dual => HeadSelection.Popular,
            _ => HeadSelection.Parliament
        };
        return new(seat, head, seat == ExecutiveModel.Parliamentary ? 10 : seat == ExecutiveModel.Dual ? 45 : 72,
            Crown: government.Monarchy ? new(SuccessionLaw.FamilyCouncil, 50) : null);
    }

    // Half the initial opening comes from the safeguards in the text.
    // The rest depends on the means of implementing them. Keep constitutional
    // and practical rights separate even during an unrelated reform.
    internal static double Implementation(CountryState country, RegimeState government)
    {
        var administration = country.Society?.Administration ?? government.Resilience;
        var reach = .5 * administration + .25 * government.Resilience + .25 * (100 - country.Politics!.Power.MediaControl);
        return .5 + .5 * Math.Clamp(reach / 100, 0, 1) * Math.Clamp(1 - government.RivalControl / 100, 0, 1);
    }

    internal static PoliticalAxes Enforce(CountryState country, RegimeState g, PoliticalAxes practice, PoliticalAxes law)
    {
        var agenda = country.Politics?.Direction;
        if (g.Suspended || g.Military || g.SuppressedParty != null || g.ElectoralBias >= 8 ||
            agenda is { Pressure: > 0 } or { Intent.Democracy: < .44 }) return practice;
        var reach = 2 * Implementation(country, g) - 1;
        var rate = .10 * reach * (1 - g.ElectoralBias / 8) * (1 - (agenda?.Capture ?? 0));
        double Apply(double actual, double enacted) => actual + Math.Min(1, rate * Math.Max(0, enacted - actual));
        return practice with
        {
            Competition = Apply(practice.Competition, law.Competition),
            CivilLiberties = Apply(practice.CivilLiberties, law.CivilLiberties),
            ExecutiveChecks = Apply(practice.ExecutiveChecks, law.ExecutiveChecks),
            CivilianControl = Apply(practice.CivilianControl, law.CivilianControl)
        };
    }

    internal static ConstitutionalRules Negotiate(CountryState country, RegimeState government,
        PoliticalAxes axes, bool preserveCrown, bool religious, Func<string, double> draw)
    {
        var life = country.Politics!;
        var economicRegions = life.Regions.Length;
        var previous = government.Charter;
        var structure = previous?.Structure ?? StateStructure.Unitary;
        var parties = life.Parties;
        var leading = parties.Length == 0 ? 0 : parties.Max(p => p.Support);
        var local = axes.Decentralization;
        var effectiveChecks = .60 * axes.ExecutiveChecks + .40 * government.Resilience;
        var president = .42 * leading + .28 * (100 - effectiveChecks) + .20 * life.Power.Loyalty +
            .10 * (government.System is RegimeState.Presidential or RegimeState.Dual ? 100 : 0);
        var compromise = 24 * (draw("division of powers") - .5);
        var executive = president + compromise;
        var model = religious ? ExecutiveModel.Council : preserveCrown ? ExecutiveModel.Parliamentary :
            economicRegions > 1 && local > 65 && leading < 30 && draw("collegial pact") < .28 ? ExecutiveModel.Directory :
            executive < 38 && economicRegions < 6 && draw("assembly mandate") < .35 ? ExecutiveModel.AssemblyPresident :
            executive < 42 ? ExecutiveModel.Parliamentary : executive < 55 ? ExecutiveModel.Dual : ExecutiveModel.Presidential;
        var head = religious ? HeadSelection.ReligiousCouncil :
            preserveCrown ? previous?.Head is HeadSelection.RoyalElection or HeadSelection.JointPrinces
                ? previous.Head : HeadSelection.Hereditary :
            model switch
            {
                ExecutiveModel.Directory => HeadSelection.Collective,
                ExecutiveModel.Presidential or ExecutiveModel.Dual => HeadSelection.Popular,
                _ => HeadSelection.Parliament
            };
        var strength = model switch
        {
            ExecutiveModel.Parliamentary => Math.Clamp(executive / 4, 3, 24),
            ExecutiveModel.Directory => 6,
            ExecutiveModel.Dual => Math.Clamp(executive, 28, 62),
            ExecutiveModel.AssemblyPresident => 55,
            _ => Math.Clamp(executive + 12, 60, 90)
        };
        var parliamentary = model is ExecutiveModel.Parliamentary or ExecutiveModel.Dual;
        var replace = parliamentary && effectiveChecks > 55 && draw("constructive confidence") < .30;
        var investiture = !parliamentary ? (InvestitureRule?)null :
            replace || effectiveChecks <= 35 ? InvestitureRule.Absolute :
            draw("confidence requirement") switch
            {
                < .20 => InvestitureRule.NoMajorityAgainst,
                < .50 => InvestitureRule.Cast,
                < .65 => InvestitureRule.Present,
                _ => InvestitureRule.Absolute
            };
        var consent = religious ? AssentRule.Formal :
            model == ExecutiveModel.Presidential ? effectiveChecks > 65 ? AssentRule.ThreeFifths : AssentRule.TwoThirds :
            model == ExecutiveModel.Dual ? AssentRule.Majority :
            effectiveChecks > 65 && head == HeadSelection.Parliament ? AssentRule.Judicial : AssentRule.Formal;
        var formation = parliamentary && previous?.Executive == model ? previous.Articles?.Formation : null;
        // Preserve the appointment clause only for a compatible office. A
        // new dual executive can also negotiate a president-nominated cabinet.
        var ministry = previous?.Executive == model && previous.Head == head ?
            previous.Articles?.Ministry : null;
        var retainedMinistry = ministry != null;
        if (ministry != null)
        {
            investiture = previous!.Procedure.Investiture;
            replace = previous.Procedure.Constructive;
        }
        else if (model == ExecutiveModel.Dual && !replace && formation == null &&
            draw("presidential nomination") < Math.Clamp((strength - 25) / 45, .2, .75))
        {
            ministry = new(CensureRule.Majority, 14, Dismissible: effectiveChecks < 60,
                OnPresidency: true, OnLegislature: effectiveChecks >= 50, MajorityNominee: effectiveChecks >= 55);
            if (effectiveChecks < 40) investiture = InvestitureRule.NoInitialVote;
        }
        var dissolution = retainedMinistry ? previous!.Procedure.Dissolution :
            !parliamentary ? DissolutionRule.Fixed :
            formation != null && previous?.Articles?.Dissolution is { } retained ? retained :
            replace || effectiveChecks > 58 ? DissolutionRule.FailedConfidence : DissolutionRule.Discretionary;
        // Preserve guarantees for communities even if the new presidency
        // is single-member. A collective term may begin only with a new vote.
        var sharing = previous?.Sharing;
        if (sharing != null)
            sharing = sharing.Members > 0 && head != HeadSelection.Collective
                ? sharing with { Members = 0, Since = null, RotationMonths = 0, Direct = false }
                : sharing with { Since = null };
        if (head == HeadSelection.Collective && sharing is { Members: 0 })
            sharing = sharing with { Members = sharing.Groups?.Length ?? 7, RotationMonths = Math.Min(12, sharing.TermMonths) };
        return new ConstitutionalRules(model, head, (int)Math.Round(strength), structure,
            preserveCrown ? previous?.Crown ?? new(SuccessionLaw.FamilyCouncil, 50) : null)
        {
            Representation = ministry is { Chambers: not MinistryChambers.Assembly } &&
                previous?.Representation is { Upper: > 0 } chambers ? new(Upper: chambers.Upper) : null,
            Sharing = sharing,
            Neutrality = previous?.Neutrality ?? NeutralityRule.None,
            Civic = previous?.Civic,
            Articles = new(Assent: consent, Dissolution: dissolution, Constructive: replace,
                AppropriationMonths: model == ExecutiveModel.Presidential && effectiveChecks >= 55 &&
                    draw("appropriation limits") < .25 ? 2 : null,
                GuardianReview: religious, NegativeConfidence: investiture == InvestitureRule.NoMajorityAgainst,
                Deployment: model == ExecutiveModel.Directory || religious ? WarApproval.Council :
                    effectiveChecks > 62 ? WarApproval.Prior : effectiveChecks < 25 ? WarApproval.Executive : WarApproval.Review)
            {
                Investiture = investiture,
                Formation = formation,
                Ministry = ministry,
                DissolutionInterval = formation == null && !retainedMinistry ? null : previous?.Articles?.DissolutionInterval,
                Limits = parliamentary && previous?.Executive == model && previous.Head == head ?
                    previous.Articles?.Limits : null,
                ElectionDays = parliamentary ? previous?.Articles?.ElectionDays : null,
                EarlyVote = !parliamentary || dissolution == DissolutionRule.Fixed ? null : previous?.Articles?.EarlyVote ??
                    (effectiveChecks > 55 && draw("parliamentary dissolution vote") < .22
                        ? effectiveChecks > 75 ? EarlyVoteRule.TwoThirds : EarlyVoteRule.ThreeFifths
                        : (EarlyVoteRule?)null)
            }
        };
    }

    // A provisional conference has no mandate to decide the size of
    // the next legislature. Both draw separately on the current electorate.
    internal static int Delegates(PoliticalLife life)
    {
        var electorate = life.Regions.Sum(r => (double)r.Eligible);
        if (electorate <= 0) return 0;
        return (int)Math.Min(electorate, Math.Clamp(Math.Round(Math.Cbrt(electorate)), 15, 750));
    }

    internal static ElectionSettlement Elections(CountryState country, ConstitutionalRules charter,
        PoliticalAxes axes, Func<string, double> draw)
    {
        var life = country.Politics!;
        // When a former commission comprised just a few appointees, use the
        // cube root rule for the first popular chamber instead of copying it.
        var oldSize = country.Assembly?.OrdinarySize(null) ?? 0;
        var representative = country.Assembly?.Constituent != true && oldSize >= 10 && life.System.Method is not ("Internal appointment" or
            "Non-competitive selection" or "Appointed commission");
        var size = representative ? oldSize : Math.Max(1, Delegates(life));
        var leading = life.Parties.Length == 0 ? 0 : life.Parties.Max(p => p.Support);
        var coalition = life.Parties.Count(p => p.Support >= 8);
        var concentration = .63 * leading + .37 * (100 - axes.ExecutiveChecks);
        var term = concentration < 32 && draw("short legislative term") < .40 ? 3 :
            concentration + 14 * draw("legislative term") >= 57 ? 5 : 4;
        var headTerm = Math.Clamp(term + (draw("executive term") < .6 ? 1 : 0), 4, 6);
        var limit = axes.ExecutiveChecks > 72 && draw("term limit") < .25 ? 1 : 2;
        var districts = life.Regions.Length > 1 && axes.Decentralization > 40;
        var method = districts && concentration > 57 ? "Plurality" :
            districts && coalition >= 3 && draw("district compromise") < .55 ? "Mixed compensatory" :
            coalition >= 4 ? "Sainte-Laguë" : "D’Hondt";
        var threshold = method == "Plurality" ? 0 : concentration < 33 ? 2 : concentration > 55 ? 5 : 3;
        var upper = charter.Structure is StateStructure.Federal or StateStructure.Confederation && life.Regions.Length > 1
            ? Math.Clamp(2 * life.Regions.Length, 6, Math.Max(6, size / 2)) : 0;
        if (charter.Representation is { Upper: > 0 } both) upper = both.Upper;
        return new(term, headTerm, limit, new ElectoralAct(method, size, threshold, Upper: upper));
    }
}
