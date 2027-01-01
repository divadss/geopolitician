using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class PoliticalDirection
{
    private static double Unit(double x) => Math.Clamp(x, 0, 1);
    private static double Move(double x, double target, double speed) => Unit(x + (target - x) * speed);

    // Radical policy preferences alone do not imply hostility to competitive elections.
    internal static PoliticalOutlook Assess(PoliticalParty party)
    {
        var p = party.Program;
        var populist = party.Organization?.Character == "Populist";
        var economic = Unit(Math.Abs(p.Market - 50) / 50);
        var national = Unit(1 - (.45 * p.Migration + .35 * p.Integration + .2 * p.Openness) / 100);
        var military = Unit(p.Defence / 100);
        var religion = Unit((55 - p.Secularism) / 55) * Unit((75 - p.Progress) / 60);
        var gap = Unit((65 - party.Credibility) / 65) * Unit((party.Leader.Ambition - 40) / 60)
            * (populist ? .24 : .12);
        var democracy = Unit(p.Liberties / 100 - gap);
        var violence = Unit((.52 - democracy) / .52) * (.28 + .36 * military + .36 * Unit(party.Cohesion / 100));
        var courts = Unit(democracy + .09 * (1 - economic) - .08 * religion);
        var press = Unit(democracy + .08 * (1 - national) - (populist ? .1 : 0));
        var revision = Unit((national - .45) / .55) * (.7 * military + .3 * (1 - democracy));
        var character = democracy < .29 && violence > .25 ? "Extremist" :
            democracy < .39 || economic > .76 || national > .82 || religion > .72 ? "Radical" :
            populist ? "Populist" : "Conventional";
        return new(democracy, national, military, economic, religion, violence, courts, press, revision, character);
    }

    internal static bool Incompatible(PoliticalParty a, PoliticalParty b)
    {
        var x = Assess(a);
        var y = Assess(b);
        return x.Character == "Extremist" && y.Democracy > .53 || y.Character == "Extremist" && x.Democracy > .53;
    }

    // Only a dual executive has two independent political programmes. A
    // ceremonial presidency cannot displace the ministry's foreign policy.
    private static ForeignAgenda? ExternalPolicy(CountryState c, GovernmentDirection? previous,
        GovernmentDirection cabinet, DateOnly date)
    {
        if (c.Institutions?.Government is not { Charter.Executive: ExecutiveModel.Dual } g) return null;
        var id = InstitutionalReview.President(c, g);
        var incumbent = id != null && id != cabinet.Party ? c.Politics!.Parties.FirstOrDefault(p => p.Id == id) : null;
        var share = incumbent == null ? 0 : g.Influence?.SecurityShare ?? Unit(.22 + .0083 * g.Charter.HeadPower);
        var p = cabinet.Platform;
        var policy = p;
        var intent = cabinet.Intent;
        var power = cabinet.Power;
        if (incumbent != null)
        {
            double Mix(double x, double y) => x + (y - x) * share;
            var head = incumbent.Program;
            var outlook = Assess(incumbent);
            policy = p with
            {
                Migration = Mix(p.Migration, head.Migration),
                Openness = Mix(p.Openness, head.Openness),
                Integration = Mix(p.Integration, head.Integration),
                Defence = Mix(p.Defence, head.Defence)
            };
            intent = intent with
            {
                Militarism = Mix(intent.Militarism, outlook.Militarism),
                Nationalism = Mix(intent.Nationalism, outlook.Nationalism),
                Revisionism = Mix(intent.Revisionism, outlook.Revisionism),
                Violence = Mix(intent.Violence, outlook.Violence)
            };
            var legitimacy = (g.Influence?.Trust.Head ?? c.Politics!.Power.Legitimacy) / 100;
            power = Unit(Mix(power, .32 + .60 * legitimacy) * (1 - .24 * (g.Influence?.Friction ?? 0)));
        }
        var same = previous?.External is { } prior && prior.Head == id && previous.Party == cabinet.Party &&
            previous.Term == cabinet.Term;
        var distance = same ? previous!.ForeignDistance : (previous?.ForeignPolicy.Distance(policy) ?? 0) / 100;
        return new(id, same ? previous!.ForeignSince : date, policy, intent, distance, power);
    }

    internal static CountryState Close(CountryState c, DateOnly date, int seed, ImmutableArray<WorldEvent>.Builder events,
        bool hasMilitary = false)
    {
        var life = c.Politics!;
        var old = life.Direction;
        var incumbent = PoliticalMonth.IncumbentId(c);
        var lead = life.Parties.FirstOrDefault(p => p.Id == incumbent);
        var institutions = c.Institutions!;
        var axes = institutions.Practice.Axes;
        var assembly = c.Assembly;
        var g = institutions.Government;
        if (lead == null || !lead.Admitted || g?.Suspended == true)
            return c with { Politics = life with { Direction = null } };
        var p = lead.Program;
        var intent = Assess(lead);
        var change = old == null || old.Term != c.GovernmentTerm || old.Party != lead.Id;
        var since = change ? date : old!.Since;
        var distance = change ? (old?.Platform.Distance(p) ?? 0) / 100 : old!.Distance;
        var seats = assembly?.Seats;
        var total = Math.Max(1, seats?.Values.Sum() ?? 0);
        var share = seats == null ? life.Power.Loyalty / 100 : seats.GetValueOrDefault(lead.Id) / (double)total;
        var partners = life.Parties.Where(x => x.Id != lead.Id && (assembly?.Cabinet?.Contains(x.Id) == true ||
            life.PresidentialPact?.Partners.Contains(x.Id) == true)).ToArray();
        var coalition = share + partners.Sum(x => seats?.GetValueOrDefault(x.Id) ?? 0) / (double)total;
        bool Pivotal(PoliticalParty x) => share <= .5 && seats?.GetValueOrDefault(x.Id) > 0 &&
            coalition - seats.GetValueOrDefault(x.Id) / (double)total <= .5;
        var veto = intent.Democracy < .44 && partners.Any(x => Pivotal(x) &&
            (Incompatible(lead, x) || x.Program.Liberties > p.Liberties + 24));
        var economicVeto = partners.Any(x => Pivotal(x) && Math.Abs(x.Program.Market - p.Market) > 48);
        var interim = assembly is { Caretaker: true } or { Pending: not null } or { Provisional: true };
        var power = interim ? 0 : Unit((.25 + .75 * Unit((coalition - .25) / .42)) *
            (.6 + .4 * lead.Cohesion / 100) * (.55 + .45 * share / Math.Max(.01, coalition)) * (veto ? .32 : 1));
        if (g?.Influence is { } distribution)
        {
            var legal = distribution.Legal;
            var actual = distribution.Actual;
            var impediment = Unit((actual.Courts - legal.Courts + actual.Regions - legal.Regions) / 60);
            power *= 1 - .20 * distribution.Friction - .15 * impediment;
        }
        var mandate = old != null && date.DayNumber - since.DayNumber < 100 && distance > .025;
        var hostility = Unit((.44 - intent.Democracy) / .35);
        var checks = Unit((axes.ExecutiveChecks + axes.CivilLiberties + (g?.Resilience ?? 50)) / 300);
        var room = Unit((axes.CivilLiberties + axes.Competition + axes.ExecutiveChecks - 300 * intent.Democracy) / 95);
        var pressure = veto ? 0 : Unit(room * hostility * power * (1.22 - .8 * checks) * (mandate ? 1.28 : 1));
        // Independent regional and judicial power can delay executive capture.
        // Already captured institutions cannot exercise their nominal veto.
        if (g?.Influence is { } oversight && pressure > 0)
        {
            var resistanceToCapture = Unit((oversight.Actual.Courts * oversight.Trust.Courts +
                oversight.Actual.Regions * oversight.Trust.Regions) / 2600);
            pressure *= 1 - .30 * resistanceToCapture;
        }
        // A renewed mandate restarts the legislative calendar. People
        // appointed under an uninterrupted governing party remain in post.
        var retained = old != null && old.Party == lead.Id &&
            (!change || Incumbency.Months(c, lead.Id, date) > 0) ? old.Appointments : 0;
        var appointments = Move(retained, power, .025 + .065 * pressure);
        var inherited = old?.Capture ?? 0;
        var recovery = Unit((intent.Democracy - .49) / .35) * power * Unit(inherited * 8);
        var capture = Unit(inherited + (1 - inherited) * pressure * (.025 + .032 * appointments) - recovery * .042);
        var economic = Unit((intent.EconomicRadicalism - .55) / .45) * power * (veto || economicVeto ? 0 : 1);
        var left = p.Market < 50;
        var shock = change ? Unit(distance * (pressure * 1.8 + economic * (1.2 - .75 * checks))) : old!.MarketShock * .76;
        var controls = Move(old?.Controls ?? 0, left ? economic : 0, .085);
        var bank = Move(old?.BankPressure ?? 0, Unit(pressure + (left ? .45 : .1) * economic), .065);
        var polarization = Move(old?.Polarization ?? 0, Unit(pressure + .35 * economic + (mandate ? distance : 0) +
            .45 * capture + Math.Max(0, (g?.Protest ?? 0) - 25) / 180), .125);
        var militias = Move(old?.Militias ?? 0, intent.Violence * polarization * (1.15 - axes.CivilianControl / 125), .08);
        var resistance = polarization * Unit((axes.Decentralization - p.Devolution + 20) / 80);
        var crisis = polarization > .55 && axes.ExecutiveChecks < 42 && (g?.Protest > 38 || life.Power.Stability < 38)
            ? (old?.CrisisMonths ?? 0) + 1 : Math.Max(0, (old?.CrisisMonths ?? 0) - 2);
        var draft = old?.Draft;
        if (hasMilitary && power > .48 && !veto && date.DayNumber - since.DayNumber >= 100 &&
            RandomEventCalendar.Sample(seed, date, "service reform", c.Id) < .11 * power)
        {
            if (intent.Militarism > .82) draft = true;
            if (intent.Militarism < .18) draft = false;
        }
        var direction = new GovernmentDirection(lead.Id, c.GovernmentTerm, since, p, intent, distance, power, veto,
            pressure, recovery, appointments, capture, shock, controls, bank, polarization, militias, resistance, crisis, draft);
        if (g?.Charter?.Executive == ExecutiveModel.Dual)
            direction = direction with { External = ExternalPolicy(c, old, direction, date) };
        void Report(string title) => events.Add(new($"{date:yyyyMMdd}/mandate/{c.Id}/{title}", "political_crisis",
            date, c.Id, null, title, life.Power.Regime, null));
        if (change && shock > .13) Report("Markets react to government programme");
        if (draft != old?.Draft) Report(draft == true ? "Conscription introduced" : "Conscription ended");
        if (militias >= .25 && !(old?.Militias >= .25)) Report("Paramilitary groups mobilize");
        if (capture >= .32 && inherited < .32)
        {
            Report("Civil service purge");
            if (c.Society is { } society)
                c = c with { Society = society with { Administration = Math.Max(0, society.Administration - 5 * pressure) } };
        }
        if (capture < .05 && inherited >= .05 && recovery > 0) Report("Institutional safeguards restored");

        var parties = life.Parties;
        if (polarization > .35 && date.Month == 1)
            parties = [.. parties.Select(x => x == lead || partners.Contains(x) || x.Program.Liberties > 55 ? x :
                x with { Program = x.Program with { Liberties = Math.Max(0, x.Program.Liberties - 5 * polarization * intent.Violence) } })];
        var regions = life.Regions;
        if (resistance > .05)
            regions = [.. regions.Select(r => r.Council == lead.Name ? r : r with { Authority = Math.Max(0, r.Authority - resistance) })];
        life = life with
        {
            Direction = direction,
            Parties = parties,
            Regions = regions,
            Power = life.Power with { MediaControl = Math.Clamp(life.Power.MediaControl + pressure * (1 - intent.Press) - recovery, 0, 100) }
        };
        // Preserve cooperatives, commons and any ongoing constitutional transition.
        if (institutions.Transition == null && (economic > 0 || pressure > 0 || recovery > 0))
        {
            OwnershipShares Transfer(OwnershipShares shares)
            {
                var shift = (left ? shares.Private : -shares.Public) * economic * .009;
                return shares with { Private = shares.Private - shift, Public = shares.Public + shift };
            }
            InstitutionRules Reform(InstitutionRules r)
            {
                var a = r.Axes;
                var e = a.Economic;
                return r with
                {
                    Ownership = new(Transfer(r.Ownership.Industry), Transfer(r.Ownership.Services)),
                    Axes = a with
                    {
                        Secularity = Math.Max(0, a.Secularity - pressure * intent.Fundamentalism * .68),
                        Economic = e with
                        {
                            PropertyRights = Math.Clamp(e.PropertyRights + .3 * recovery - .32 * pressure - .35 * economic * (1 - checks), 0, 100),
                            Choice = Math.Clamp(e.Choice + (left ? -.4 : .22) * economic, 0, 100)
                        }
                    }
                };
            }
            institutions = institutions with { Practice = Reform(institutions.Practice), Laws = Reform(institutions.Laws) };
        }
        return c with { Politics = life, Institutions = institutions };
    }
}
