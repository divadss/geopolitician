using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Political orders express priorities. Routes, formation assignments and fire
// missions still require contact, capacity, supplies and a legal mandate.
internal static class GeneralStaff
{
    internal static bool Instruction(string action) => action is "posture" or "riskPolicy" or "protection" or
        "serviceFocus" or "strikePolicy" or "tempo" or "operationalReserve" or "theatre" or "warDelegation" or
        "staff" or "lossBrake" or "operationPause";

    internal static IEnumerable<NationalDecision> Agenda(CountryState country, DefenseState force,
        SecurityState state, ExecutivePowers powers, string? obstacle, DateOnly on)
    {
        var council = force.Council?.Term == country.GovernmentTerm ? force.Council : null;
        var o = council?.Orders ?? new();
        NationalDecision Choose(string action, string active, params string[] options) =>
            new(action, Power.Decide, "defence", [.. options.Append("automatic")
                .Select(s => new DecisionChoice(s) { Standing = s == active })], obstacle);
        yield return Choose("posture", o.Posture, "offensive", "attrition", "elastic", "preserve", "hold");
        yield return Choose("riskPolicy", o.Risk, "cautious", "bold");
        yield return Choose("protection", o.Protection, "population", "infrastructure");
        yield return Choose("serviceFocus", o.Branch, "land", "air", "navy");
        yield return Choose("strikePolicy", o.Bombing, "restrict", "militaryOnly", "suspendStrikes");
        yield return Choose("tempo", o.Tempo, "economize", "accelerate");
        yield return Choose("warDelegation", o.Delegation, "containment", "initiative", "consult");
        yield return Choose("staff", council?.Appointment ?? "automatic", "professional", "loyalist", "dismiss")
            with
        { Power = powers.Cabinet };
        yield return new("operationalReserve", Power.Decide, "defence",
            [new("withhold", Current: o.Reserve ?? 30, Min: 15, Max: 60) { Instruction = o.Reserve },
                new("automatic") { Standing = o.Reserve == null }], obstacle);
        yield return new("lossBrake", Power.Decide, "defence",
            [new("ceiling", Current: o.LossLimit ?? 1000, Min: 1, Max: 10000000) { Instruction = o.LossLimit },
                new("automatic") { Standing = o.LossLimit == null }], obstacle);
        var wars = state.Disputes.Where(w => w.Involves(country.Id) && w.WarSince <= on && w.PeaceOn == null &&
            w.Surrender == null && !WarStrategyCalendar.Paused(w)).ToArray();
        if (wars.Length == 0) yield break;
        yield return new("theatre", Power.Decide, "defence", [.. wars.Select(w => new DecisionChoice("concentrate",
            w.Id, Partner: w.SideOf(country.Id) == w.SideA ? w.SideB : w.SideA) { Standing = o.Theatre == w.Id }),
            new("automatic") { Standing = o.Theatre == null }], obstacle);
        yield return new("operationPause", Power.Decide, "defence",
            [new("regroup", Current: 14, Min: 1, Max: 90), new("resume") { Standing = !(o.PauseUntil > on) }], obstacle);
    }

    private static double Bounded(double value) => Math.Round(Math.Clamp(value, 0, 100), 2);

    internal static WarCouncil Establish(CountryState country, DefenseState force, DateOnly date)
    {
        var regime = country.Institutions?.Government;
        var training = force.Sustainment?.Training ?? force.Readiness / 100;
        var officers = force.Sustainment?.Officers ?? .6;
        return new(country.GovernmentTerm, date, new(), "automatic",
            Bounded(.55 * force.Readiness + 30 * officers + 15 * force.Practice),
            Bounded(45 * officers + 35 * training + .2 * force.Readiness),
            Bounded(regime?.ArmyLoyalty ?? 50), 0, Distortion: Math.Clamp(regime?.Influence?.Distortion ?? 0, 0, 1));
    }

    internal static DefenseState Issue(CountryState country, DefenseState force, SecurityState security,
        OfficialMotion order, DateOnly date)
    {
        var council = force.Council?.Term == country.GovernmentTerm ? force.Council : Establish(country, force, date);
        var o = council.Orders;
        var option = order.Option!;
        int? amount = option == "automatic" ? null : order.Value;
        var unauthorized = force.Governance?.CanAuthorize == false ||
            order.Action == "posture" && option == "offensive" && (CommandLaw.DefensiveOnly(country) ||
                security.Disputes.Any(w => w.Involves(country.Id) && w.WarSince != null && w.PeaceOn == null &&
                    (DeploymentAuthorization.Restricted(w, country.Id) || DeploymentAuthorization.DefenceOnly(w, country.Id))));
        if (unauthorized)
            return force with
            {
                Council = (council with { Tension = Bounded(council.Tension + 15) })
                .Record(date, "refusal", "unlawful")
            };
        var direction = order.Action switch
        {
            "posture" => o with { Posture = option },
            "riskPolicy" => o with { Risk = option },
            "protection" => o with { Protection = option },
            "serviceFocus" => o with { Branch = option },
            "tempo" => o with { Tempo = option },
            "strikePolicy" => o with { Bombing = option },
            "warDelegation" => o with { Delegation = option },
            "operationalReserve" => o with { Reserve = amount },
            "lossBrake" => o with { LossLimit = amount },
            "theatre" => o with { Theatre = order.Target, Episode = order.WarSince },
            "operationPause" => o with
            {
                PauseUntil = option == "resume" ? null :
                date.AddDays(Math.Min(order.Value, DateOnly.MaxValue.DayNumber - date.DayNumber))
            },
            _ => o
        };
        if (order.Action == "lossBrake")
            council = TrackLosses(council with
            {
                Orders = direction,
                ReportedLosses = 0,
                LastReports = null,
                LimitReached = false
            }, security.Disputes.Where(w => w.Involves(country.Id)), country.Id, true);
        if (order.Action == "staff")
        {
            var profile = Establish(country, force, date);
            council = council with
            {
                Appointment = option,
                Planning = Bounded(profile.Planning + (option switch { "professional" => 9, "loyalist" => -7, "dismiss" => -18, _ => 0 })),
                Professionalism = Bounded(profile.Professionalism + (option switch { "professional" => 7, "loyalist" => -8, "dismiss" => -12, _ => 0 })),
                Loyalty = Bounded(profile.Loyalty + (option switch { "loyalist" => 14, "dismiss" => -10, _ => 0 })),
                Tension = Bounded(council.Tension + (option == "dismiss" ? 15 : 4))
            };
        }
        council = (council with { Orders = direction, Changed = date, Met = null })
            .Record(date, order.Action, option, order.Target);
        return force with { Council = council, Command = null, Operations = null };
    }

    // Keep a high-water mark per campaign. Revisions, a separate peace or a new
    // declaration by the same adversary must not cancel losses already counted.
    internal static WarCouncil TrackLosses(WarCouncil council, IEnumerable<DisputeState> wars, string id, bool initial = false)
    {
        if (council.Orders.LossLimit == null) return council;
        var last = council.LastReports ?? ImmutableDictionary<string, long>.Empty;
        var losses = council.ReportedLosses;
        foreach (var war in wars)
        {
            if (WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, id, true)?.Briefing is not { } report) continue;
            var key = FormattableString.Invariant($"{war.Id}/{war.WarSince?.DayNumber}");
            var previous = last.GetValueOrDefault(key);
            if (report.Reported <= previous) continue;
            if (!initial) losses += report.Reported - previous;
            last = last.SetItem(key, report.Reported);
        }
        return last == council.LastReports ? council : council with { ReportedLosses = losses, LastReports = last };
    }

    internal static bool Holding(WarCouncil? council, DateOnly date) => council != null &&
        (council.Orders.PauseUntil > date || council.LimitReached || council.Response is "fallback" or "resupply" ||
         council.Orders.Posture is "hold" or "elastic" or "preserve");

    internal static double Tempo(WarCouncil? council, DateOnly date)
    {
        if (council == null) return 1;
        if (Holding(council, date)) return council.Orders.Posture switch
        {
            "preserve" => .42, "elastic" => .72, "hold" => .54, _ => .6
        };
        return Math.Clamp(1 + (council.Orders.Tempo switch { "economize" => -.18, "accelerate" => .14, _ => 0 }) +
            (council.Orders.Posture switch { "offensive" => .14, "attrition" => -.08, _ => 0 }) +
            (council.Orders.Risk switch { "bold" => .1, "cautious" => -.1, _ => 0 }) +
            (council.Response == "exploit" ? .08 : 0), .6, 1.32);
    }

    internal static bool StrikeAllowed(WarCouncil? council, DateOnly date, bool home, StrikeTarget? target = null)
    {
        if (council == null) return true;
        if (!home && Holding(council, date)) return false;
        return council.Orders.Bombing switch
        {
            "suspendStrikes" => false,
            "restrict" => home && target is StrikeTarget.FieldArmy or StrikeTarget.Column or StrikeTarget.Fleet or StrikeTarget.Landing,
            "militaryOnly" => target is not (null or StrikeTarget.Port or StrikeTarget.Pier or StrikeTarget.TransportLink or StrikeTarget.Airfield),
            _ => council.Orders.Protection != "population" || target != null
        };
    }

    internal static WorldState Review(WorldState world)
    {
        if (world.Security is not { } security) return world;
        var active = security.Disputes.Where(w => w.WarSince <= world.Date && w.PeaceOn == null)
            .SelectMany(w => w.Members().Where(m => m.On <= world.Date).Select(m => m.CountryId)
                .Append(w.SideA).Append(w.SideB).Distinct().Where(id => w.Involves(id)).Select(id => (id, w)))
            .ToLookup(pair => pair.id, pair => pair.w);
        if (active.Count == 0 && !security.Defense.Any(f => f.Council != null || f.Orders?.ReservePercent > 0 || f.Assembly != null)) return world;
        var countries = world.Countries.ToDictionary(c => c.Id);
        var revised = security.Defense.ToBuilder();
        var polities = world.Countries;
        var date = world.Date;
        foreach (var (i, force) in security.Defense.Index())
        {
            var id = force.CountryId;
            if (!countries.TryGetValue(id, out var country)) continue;
            var old = force.Council;
            var council = old?.Term == country.GovernmentTerm ? old : null;
            var wars = active[id];
            var attacked = wars.Any(w => w.DomesticOpposition == null && w.Initiator != null &&
                w.Initiator != id && (id == w.SideA || id == w.SideB));
            if (CommandLaw.Profile(country) is { } law && (force.Reserves > 0 || force.MobilizedPersonnel > 0) &&
                (force.Orders?.ReservePercent > 0 || force.Orders?.ReservePercent == null &&
                    (active.Contains(id) || force.Assembly != null)))
            {
                council ??= Establish(country, force, date);
                var previous = council.Callup;
                var urgentCall = attacked && previous is { Permitted: false } && council.Emergency == null &&
                    law.Mobilization.EmergencyDays > 0;
                if (urgentCall || DeploymentAuthorization.Due(country, previous, date) ||
                    !attacked && previous?.Status == ConsentStatus.Provisional)
                {
                    var authorization = DeploymentAuthorization.Decide(country, null, date, DeploymentMission.Mobilization,
                        urgentCall ? null : previous, crisis: attacked);
                    council = (council with { Callup = authorization }).Record(date, "mobilization",
                        authorization?.Status == ConsentStatus.Provisional ? "provisional" :
                        authorization?.Permitted == true ? "approved" : "denied");
                }
            }
            else if (council?.Callup != null) council = council with { Callup = null };
            if (!active.Contains(id))
            {
                if (council != null && (council.Response != null || council.Orders.Theatre != null ||
                    council.Orders.PauseUntil != null || council.LimitReached || council.LastReports != null || council.Emergency != null))
                    council = council with
                    {
                        Response = null,
                        Advice = null,
                        Met = null,
                        LimitReached = false,
                        ReportedLosses = 0,
                        LastReports = null,
                        Emergency = null,
                        Orders = council.Orders with { Theatre = null, Episode = null, PauseUntil = null }
                    };
                if (old != council) revised[i] = force with { Council = council, Command = null, Operations = null };
                continue;
            }
            council ??= Establish(country, force, date);
            var emergency = council.Emergency;
            if (!attacked) emergency = null;
            else if (DeploymentAuthorization.Due(country, emergency, date))
                emergency = DeploymentAuthorization.Decide(country, null, date, DeploymentMission.WarEmergency,
                    emergency, crisis: true);
            if (emergency != council.Emergency)
                council = (council with { Emergency = emergency }).Record(date, "warState",
                    emergency == null ? "ended" : emergency.Status == ConsentStatus.Provisional ? "provisional" :
                    emergency.Permitted ? "approved" : "denied");
            var o = council.Orders;
            if (o.PauseUntil <= date)
                council = (council with { Orders = o = o with { PauseUntil = null } }).Record(date, "operationPause", "resume");
            if (o.Theatre != null && !wars.Any(w => w.Id == o.Theatre && w.WarSince == o.Episode))
                council = council with { Orders = o = o with { Theatre = null, Episode = null } };
            var danger = wars.Any(w => w.Battles.Any(b => b.ClosedOn == null && b.Administrator == id &&
                b.Line != null && (w.SideOf(id) == w.SideA ? b.Line.Left : b.Line.Right) is
            { Isolation: >= 5 } or { Delivery: < .25, Engaged: > 0 }));
            council = TrackLosses(council, wars, id);
            var hit = council.LimitReached || o.LossLimit is { } ceiling && council.ReportedLosses >= ceiling;
            var margin = .45 * force.Readiness + 35 * (force.Stores?.Availability ?? .7) +
                20 * (force.Sustainment?.Officers ?? .6);
            var interval = (int)Math.Clamp(4 + margin / 7 - Math.Max(0, wars.Count() - 1), 3, 17);
            var due = council.Met == null || date.DayNumber - council.Met.Value.DayNumber >= interval;
            var priorityChanged = old?.Orders.Theatre != o.Theatre || old?.Orders.PauseUntil != o.PauseUntil;
            if (!due && !hit && !danger && !priorityChanged && council.Response != "fallback")
            {
                if (old != council) revised[i] = force with { Council = council };
                continue;
            }
            var insufficient = margin < (council.Response == "resupply" ? 51 : 45) || force.Stores?.Availability < .3 || force.Readiness < 30;
            var strained = country.Budget?.PaymentArrears > 0 || country.BudgetBalance < -2 * force.ApprovedMonthlyBudget;
            var service = IntelligenceCalendar.Service(security, id);
            var quality = service?.MilitaryQuality ?? service?.Quality ?? 0;
            var advice = new StaffAdvice(danger ? "fallback" : insufficient ? "resupply" : "hold",
                hit || strained ? "talks" : "containment", strained ? "economize" : "sustain",
                quality < 50 ? "cautious" : "recon");
            var response = hit ? "lossBrake" : o.Delegation == "consult" ? "consult" :
                danger ? "fallback" : insufficient && o.Delegation != "initiative" ||
                strained && o.Delegation == "containment" ? "resupply" :
                o.Delegation == "initiative" && !insufficient && quality >= 60 && force.Readiness > 75 &&
                    !CommandLaw.DefensiveOnly(country) && o.Posture == "offensive" ? "exploit" : "monitor";
            var changed = response != (council.Response ?? "monitor") || priorityChanged;
            if (!due && !changed)
            {
                if (old != council) revised[i] = force with { Council = council };
                continue;
            }
            var conflict = (danger || insufficient) && (o.Posture == "offensive" || o.Tempo == "accelerate");
            var tension = Bounded(council.Tension + (conflict ? 9 : -3) + (danger && hit ? 6 : 0));
            var regime = country.Institutions?.Government;
            var loyalty = Bounded(.85 * council.Loyalty + .15 * (regime?.ArmyLoyalty ?? 50) - tension / 40);
            if (due && regime != null && tension >= 45 && (hit || danger) && loyalty < 55)
            {
                // Feed the normal intervention process. The council cannot order a coup.
                polities = polities.Replace(country, country with
                {
                    Institutions = country.Institutions! with
                    { Government = regime with { ArmyLoyalty = Math.Max(0, regime.ArmyLoyalty - tension / 40) } }
                });
            }
            council = council with
            {
                Met = date,
                Advice = advice,
                Response = response,
                Tension = tension,
                Loyalty = loyalty,
                LimitReached = hit,
                Distortion = Math.Clamp((regime?.Influence?.Distortion ?? 0) + tension / 400, 0, 1)
            };
            council = council.Record(date, "meeting", response, o.Theatre);
            if (conflict) council = council.Record(date, "objection", "unfeasible", o.Theatre);
            revised[i] = force with
            {
                Council = council,
                Command = changed ? null : force.Command,
                Operations = changed ? null : force.Operations
            };
        }
        return world with { Countries = polities, Security = security with { Defense = revised.MoveToImmutable() } };
    }
}
