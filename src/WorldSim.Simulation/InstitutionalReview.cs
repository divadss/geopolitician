using WorldSim.Core;

namespace WorldSim.Simulation;

// One pass per government review. All weights are computed from the same
// settlement, never from a partially processed neighbour or a future event.
internal static class InstitutionalReview
{
    private static double Unit(double x) => Math.Clamp(x, 0, 1);
    private static double Score(double x) => Math.Clamp(x, 0, 100);

    internal static string? President(CountryState c, RegimeState? g) =>
        g?.Presidency is { Acting: true } || c.ExecutiveCycle?.Officeholder.Acting == true ? null :
        g?.Presidency?.Party ?? c.ExecutiveCycle?.Officeholder.PartyId ?? g?.Indirect?.Party;

    internal static string? Cabinet(CountryState c, RegimeState? g)
    {
        if (g?.Suspended == true) return null;
        if (g?.Charter?.Executive == ExecutiveModel.Party) return g.Committee?.Party ?? g.GoverningParty;
        if (g?.Charter?.Executive == ExecutiveModel.AssemblyPresident && g.Indirect is { } office)
            return office.Party;
        if (g?.Charter?.Executive == ExecutiveModel.Presidential)
            return President(c, g) ?? g.GoverningParty;
        if (c.Assembly?.Cabinet is { Count: > 0 } cabinet) return cabinet[0];
        if (g?.Charter?.Confidence == true && c.Assembly is { Caretaker: true }) return null;
        return g?.GoverningParty ?? c.ExecutiveCycle?.Officeholder.PartyId ?? c.LegislativeWinner?.PartyId;
    }

    private static ExecutiveRelationship Relationship(CountryState c, RegimeState g, ConstitutionalRules charter,
        string? head, string? premier)
    {
        if (g.Suspended) return ExecutiveRelationship.Suspended;
        var assembly = c.Assembly;
        if (charter.Confidence && (assembly is { Caretaker: true } or { Pending: not null } ||
            g.NewConstitution && g.PartyTerms == 0)) return ExecutiveRelationship.Interim;
        if (charter.Executive == ExecutiveModel.Directory || charter.Head == HeadSelection.Collective)
            return ExecutiveRelationship.Collective;
        if (charter.Executive == ExecutiveModel.Dual && head != null && premier != null && head != premier &&
            assembly?.Cabinet?.Contains(head) != true) return ExecutiveRelationship.Cohabitation;
        if (charter.Executive == ExecutiveModel.Presidential && head != null && assembly != null)
        {
            var backing = c.Politics?.PresidentialPact is { } pact && pact.President == head
                ? pact.Seats : assembly.Seats.GetValueOrDefault(head);
            if (backing * 2 <= PoliticalBallots.Occupied(assembly)) return ExecutiveRelationship.DividedLegislature;
        }
        if (assembly?.Cabinet?.Count > 1 || c.Politics?.PresidentialPact?.Partners.Length > 1)
            return ExecutiveRelationship.Coalition;
        return premier == null ? ExecutiveRelationship.Independent : ExecutiveRelationship.Unified;
    }

    private static InstitutionalWeights Legal(ConstitutionalRules rules, PoliticalAxes law)
    {
        var executive = rules.Executive;
        var authority = executive is ExecutiveModel.Party or ExecutiveModel.Council ? 43 :
            executive == ExecutiveModel.Royal ? 65 : rules.Confidence ? 41 : 49;
        var fraction = rules.HeadPower / 100d;
        var upper = rules.Structure switch
        {
            StateStructure.Confederation => 31,
            StateStructure.Federal => 18,
            StateStructure.Devolved => 11,
            _ => 2 + law.Decentralization * .045
        };
        return new InstitutionalWeights(authority * fraction, authority * (1 - fraction),
            rules.Confidence ? 35 : executive == ExecutiveModel.Royal ? 12 : 25,
            4 + .16 * law.ExecutiveChecks, upper,
            rules.Head == HeadSelection.Officers ? 36 : 0, executive == ExecutiveModel.Party ? 40 : 0,
            rules.Head == HeadSelection.ReligiousCouncil ? 29 : 0, 0,
            10 * Unit((law.DirectParticipation - 35) / 65) +
                (rules.Sharing is { VitalInterest: true } ? 12 : rules.Sharing is { Chiefs: not ChiefsRole.None } ? 5 : 0)).Normalized();
    }

    internal static InstitutionalAuthority Evaluate(CountryState c, InstitutionState institutions,
        RegimeState g, PoliticalSignals signals)
    {
        var life = c.Politics!;
        var power = life.Power;
        var charter = g.Charter ?? CharterDraft.Recover(g);
        var a = institutions.Practice.Axes;
        var old = g.Influence;
        var head = g.Suspended || charter.Crown != null || charter.Head is HeadSelection.ReligiousCouncil
            or HeadSelection.Officers or HeadSelection.Collective ? null :
            charter.Executive == ExecutiveModel.AssemblyPresident ? Cabinet(c, g) :
            President(c, g) ?? (charter.Executive == ExecutiveModel.Party ? g.GoverningParty : null);
        var premier = Cabinet(c, g);
        var relation = Relationship(c, g, charter, head, premier);
        var months = old?.Relationship == relation && old.HeadParty == head && old.CabinetParty == premier
            ? old.Months + 1 : 1;
        var law = Legal(charter, institutions.Laws.Axes);
        var checks = a.ExecutiveChecks / 100;
        var openness = a.Competition / 100;
        var capture = life.Direction?.Capture ?? 0;
        var regional = life.Regions.IsEmpty ? 0 : life.Regions.Average(r => r.Authority);
        var capital = c.EconomyReport is { } e && e.Industries.Any() ? e.Industries.Average(i => i.Concentration) : 0;
        var corruption = power.Corruption / 100;
        var industry = capital * (.25 + .75 * institutions.Practice.Ownership.Industry.Private);
        var interests = power.Interests;
        var concentration = industry * (1 + corruption + power.Patronage / 100) + (interests?.Capture ?? 0);
        var fragmented = g.Authority == RegimeState.Collapse;
        var partyState = g.Authority == "Single-party state" || charter.Executive == ExecutiveModel.Party;
        var personal = g.Committee?.Basis is LeadershipBasis.Personal or LeadershipBasis.Family ||
            g.Authority is "Personalist rule" or "Dynastic personalism";
        var interim = relation == ExecutiveRelationship.Interim;
        var seated = !g.Suspended && c.Assembly != null && !(g.NewConstitution && g.PartyTerms == 0);
        var trust = new InstitutionalWeights(
            Score(.58 * power.Legitimacy + .24 * power.Approval + .18 * g.Resilience - .12 * g.Protest),
            Score(.45 * power.Approval + .35 * life.Trust + .20 * c.GovernmentSupport - (interim ? 8 : 0)),
            seated ? Score(.30 * life.Turnout + .35 * life.Trust + .35 * a.Competition - g.ElectoralBias) : 0,
            Score(.36 * life.Trust + .40 * a.ExecutiveChecks + .24 * (100 - power.Corruption) - 25 * capture),
            Score(.52 * regional + .28 * life.Trust + .20 * a.Decentralization),
            signals.Army ? Score(.38 * g.ArmyLoyalty + .32 * power.Approval + .30 * a.CivilianControl) : 0,
            Score(.57 * power.Loyalty + .43 * power.Legitimacy),
            Score(.54 * (100 - a.Secularity) + .46 * life.Trust),
            Score(.56 * (100 - power.Corruption) + .44 * life.Memory),
            Score(.44 * regional + .30 * life.Turnout + .26 * life.Trust));
        if (old != null && old.Relationship != ExecutiveRelationship.Suspended && !g.Suspended)
            trust = old.Trust.Towards(trust, .18);
        var executive = (.58 + trust.Head / 130) * (1 + .55 * capture + (personal ? .9 : 0));
        var deFacto = new InstitutionalWeights(
            g.Suspended ? 0 : law.Head * executive + (personal ? 20 : 0),
            fragmented ? 2 : law.Cabinet * (.55 + trust.Cabinet / 115) * (interim || g.Military ? .52 : 1),
            seated ? law.Parliament * (.18 + .52 * openness + .30 * checks) * (.58 + trust.Parliament / 130) : 0,
            law.Courts * (.15 + checks * .85) * (1 - .68 * capture) * (g.Suspended ? .26 : 1),
            fragmented ? 45 : law.Regions * (.3 + .7 * a.Decentralization / 70) * (.45 + regional / 125),
            !signals.Army ? 0 : g.Military ? 62 : (1 + 29 * Math.Pow(1 - Unit(a.CivilianControl / 100), 2)) *
                (.62 + g.OfficerAmbition / 125 + (signals.Fighting || signals.Rebellion ? .35 : 0)),
            (partyState ? 39 : 1 + .085 * power.Patronage * (1 - openness)) * (.5 + power.Loyalty / 125),
            law.Clergy + 14 * Math.Pow(1 - Unit(a.Secularity / 100), 2),
            1 + 12 * concentration * (1 - .54 * checks),
            fragmented ? 33 : (law.Communities + 2 + .06 * g.Organization) * (.15 + .85 * openness)
        ).Normalized();
        if (g.Committee is { } committee && !g.Suspended)
        {
            var leadership = deFacto.Head + deFacto.Party;
            var shareOfPower = committee.Vacancy > 0 ? 0 :
                Unit((.18 + .0075 * committee.Concentration) * (committee.JointOffice ? 1 : .76));
            deFacto = deFacto with { Head = leadership * shareOfPower, Party = leadership * (1 - shareOfPower) };
        }
        if (g.Crown is { Regency: not Regency.None } throne && charter.Crown != null && !g.Suspended)
        {
            var delegated = deFacto.Head * (throne.Regency is Regency.Disputed or Regency.Interregnum ? .95 : .8);
            deFacto = deFacto with
            {
                Head = deFacto.Head - delegated,
                Cabinet = deFacto.Cabinet + delegated * (seated ? .75 : 1),
                Parliament = deFacto.Parliament + (seated ? .25 * delegated : 0)
            };
        }
        var emergency = g.Emergency?.Applies(g.Reviewed) == true && !g.Suspended;
        var abuse = emergency && g.Emergency!.Outcome == EmergencyOutcome.Overridden;
        if (emergency)
        {
            var transfer = deFacto.Parliament * (abuse ? .40 : .16);
            var headShare = charter.SovereignExecutive || charter.Executive == ExecutiveModel.Presidential ? 1 :
                charter.Executive == ExecutiveModel.Dual ? .5 : 0;
            deFacto = deFacto with
            {
                Parliament = deFacto.Parliament - transfer,
                Head = deFacto.Head + transfer * headShare,
                Cabinet = deFacto.Cabinet + transfer * (1 - headShare)
            };
            if (abuse)
                trust = trust with { Cabinet = Score(trust.Cabinet - 2), Head = Score(trust.Head - 2 * headShare) };
        }
        var difference = 0d;
        if (relation == ExecutiveRelationship.Cohabitation &&
            life.Parties.FirstOrDefault(x => x.Id == head) is { } president &&
            life.Parties.FirstOrDefault(x => x.Id == premier) is { } cabinet)
            difference = president.Program.Distance(cabinet.Program);
        var friction = relation switch
        {
            ExecutiveRelationship.Cohabitation => Unit(.18 + difference / 65),
            ExecutiveRelationship.DividedLegislature => Unit(.25 + .5 * (life.PresidentialPact?.Pressure / 100 ?? 0)),
            ExecutiveRelationship.Collective when g.College != null => .8 * (1 - g.College.Consensus / 100),
            ExecutiveRelationship.Interim => .62,
            _ => 0
        };
        var share = charter.Executive == ExecutiveModel.Dual ?
            Unit(.22 + .83 * deFacto.Head / Math.Max(1, deFacto.Head + deFacto.Cabinet)) :
            charter.Executive is ExecutiveModel.Presidential or ExecutiveModel.Royal ? 1 : 0;
        if (g.Crown is { Regency: not Regency.None } && charter.SovereignExecutive) share *= .2;
        var distortion = Unit(.34 * power.MediaControl / 100 + .26 * corruption + .23 * (1 - checks) +
            .17 * (1 - openness) - .10 * g.Resilience / 100);
        if (g.Committee is { } bureau)
        {
            if (bureau.Vacancy > 0) share = 0;
            distortion = Unit(distortion + .0013 * bureau.Concentration +
                (bureau.LastPurge is { } on && g.Reviewed < on.AddMonths(24) ? .13 : 0));
        }
        if (abuse) distortion = Unit(distortion + .12);
        var capacity = Unit(.27 + .34 * power.Stability / 100 + .24 * (c.Society?.Administration ?? 50) / 100 +
            .15 * (1 - checks) - .26 * friction - .13 * distortion);
        if (g.Committee is { Vacancy: > 0 }) capacity *= .55;
        return new(law, deFacto, trust, relation, months, head, premier, friction, share, capacity, distortion);
    }
}
