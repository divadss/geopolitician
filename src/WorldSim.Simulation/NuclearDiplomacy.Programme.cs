using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class NuclearDiplomacy
{
    // Do not mutate the scenario's participant list. Replays, successors and
    // older checkpoints derive custodians from their own confirmed balance.
    private static IEnumerable<string> Holders(NuclearAffairs affairs) => affairs.Countries.Values
        .Where(p => p.Doctrine?.Inventory != null).Select(p => p.CountryId).Order(StringComparer.Ordinal);

    private static double ProgrammeCost(DefenseState force, NuclearPosition position)
    {
        if (position.Programme is not { } programme) return 0;
        var operating = force.Composition?.Services.Sum(s => s.Operations ?? 0) ?? 0;
        var free = operating - (force.Travel?.LastMonth.Total ?? 0) - (force.DeploymentSupply?.LastMonthSpending ?? 0);
        // Existing custody, treaties and relief have priority.
        return Math.Clamp(programme.Spending, 0, Math.Max(0, free - operating * .09));
    }

    internal NuclearPosition Programme(NuclearPosition position, CountryState government, DefenseState force,
        SecurityState state, DateOnly on, double rate, ImmutableArray<WorldEvent>.Builder events,
        CivilNuclear? sector = null)
    {
        var id = position.CountryId;
        var old = position.Programme;
        if (old?.Reviewed >= on) return position;
        var mandate = old?.Policy ?? "automatic";
        var policy = position.Doctrine;
        var pressure = (old?.Pressure ?? 0) * .976;
        var months = old?.FundedMonths ?? 0;
        var renewed = old?.Renewed ?? 0;
        var added = old?.Added ?? 0;
        var withdrawn = old?.Withdrawn ?? 0;
        var cost = 0d;
        var scrutiny = (old?.Scrutiny ?? 0) * .94;
        var mineral = government.Progress?.Minerals.FirstOrDefault(m => m.Mineral == "Uranium");
        var delivery = mineral?.Processing is { DefenceDemand: > 0 } allocation
            ? Math.Clamp(allocation.DefenceDelivered / allocation.DefenceDemand, 0, 1)
            : mineral is { Demand: > 0 } ? mineral.Coverage : mineral?.Inventory > 0 ? 1 : 0;
        var access = old is { RequiredMonths: > 0 } ? .75 * old.MaterialAccess + .25 * delivery : delivery;
        var capability = sector == null ? .75 : Math.Min(sector.Expertise, sector.Staffing);
        var industry = MaterialMarket.MilitarySupply(government);
        var required = (int)Math.Round(84 + 48 * (.75 - capability) + 24 * Math.Max(0, .9 - industry));
        var support = position.DisarmamentSupport / 100;
        var authority = government.Institutions is { HasState: true, UsesMoney: true } &&
            government.Assembly?.Caretaker != true && !Fragmented(government) && force.Governance?.CanAuthorize != false;
        if (!authority || force.ActivePersonnel is not > 0 || force.ApprovedMonthlyBudget is not > 0)
            return old == null ? position : Finish("Suspended");
        var risk = 0d;
        foreach (var war in state.Disputes)
        {
            if (war.PeaceOn != null || war.DomesticOpposition != null || !war.Involves(id)) continue;
            var rival = war.SideA == id ? war.SideB : war.SideA;
            var other = state.NuclearAffairs?.Countries.GetValueOrDefault(rival);
            var hostility = Math.Max(0, -Math.Min(war.AttitudeA, war.AttitudeB)) / 100;
            if (war.WarSince <= on) hostility = 1;
            var tension = hostility * (other?.Doctrine?.Reserve > 0 ? 1 : .65);
            risk = Math.Max(risk, tension + .2 * (other?.Programme?.Pressure ?? 0));
        }
        var deter = Math.Max(0, risk - .5 * position.AssuranceConfidence);
        var operating = force.Composition?.Services.Sum(s => s.Operations ?? 0) ?? 0;
        var constrained = position.Treaties.Any(t => t.Id.StartsWith("accord-", StringComparison.Ordinal) && Binding(t));
        if (mandate == "freeze") return Finish("Suspended");
        if (policy?.Inventory == null)
        {
            var bound = position.Treaties.Any(t => t.Id == "npt" && Binding(t));
            var political = mandate == "strategic" || deter >= .55 && support < .61 &&
                position.Posture != "Seek agreements" && (months > 0 || old?.Status == "Inputs" || Roll(id, "programme", on) < .02);
            if (mandate == "reduce" || !political || bound || force.Industry is not { Domestic: > 0 } || operating / rate < 4)
            {
                if (old == null) return position;
                months = Math.Max(0, months - 1);
                return Finish(bound ? "Treaty" : "Suspended");
            }
            var share = .045 * (1.35 - .5 * capability);
            cost = Fund(share);
            if (cost < .9 * operating * share) return Finish("Suspended");
            scrutiny = Math.Min(1, scrutiny + .12);
            pressure = Math.Max(pressure, .5 + .45 * scrutiny);
            if (scrutiny >= .65 && old?.Scrutiny is not >= .65)
                Announce("review", "International review of strategic programme");
            if (access < .55 || industry < .5 || capability < .32)
            {
                cost *= .25;
                return Finish("Inputs");
            }
            if (++months == 1) Announce("opened", "Strategic programme authorised");
            pressure = Math.Max(pressure, .85);
            if (months >= required && _countries.TryGetValue(id, out var home))
            {
                var occupied = ArmyFormations.Controllers(state);
                var site = home.Regions.FirstOrDefault(r => r.Population > 1 && occupied.GetValueOrDefault(r.Id, id) == id &&
                    !(state.Administration ?? []).Any(a => a.RegionId == r.Id && a.Sovereign != null && a.Sovereign != id));
                if (site == null) return Finish("Suspended");
                policy = SetInventory(new("Last resort", on, 0, .35, ReviewedOn: on),
                    new WarheadInventory(0, [new(site.Id, 1)], AsOf: on) { Produced = 1 });
                added++;
                months = 0;
                pressure = 1;
                Announce("entry", "A new nuclear power emerges");
                return Finish("Established");
            }
            return Finish("Programme");
        }
        if (policy.Reserve == 0) return Finish("Disarmed");
        if (policy.Inventory.Stores.All(s => s.Blocked || s.Available == 0)) return Finish("Suspended");
        var reduce = mandate == "reduce" || mandate == "automatic" && policy.Reserve > 1000 && deter < .75;
        var enlarge = !reduce && !constrained && policy.InspectionMonths == 0 &&
            capability >= .32 && access >= .55 && industry >= .5 &&
            (mandate == "strategic" || deter >= .5 && support < .7 && policy.Reserve < 500);
        if (enlarge) scrutiny = Math.Min(1, scrutiny + .06);
        cost = Fund((enlarge ? .032 : .012) * (1.2 - .25 * capability));
        if (cost <= 0 || cost < operating * .01) return Finish("Suspended");
        months++;
        if (months % 12 == 0)
        {
            var inventory = policy.Inventory;
            var count = Math.Min(policy.Available, Math.Max(1, (int)Math.Floor(policy.Reserve * .025)));
            if (reduce && policy.InspectionMonths == 0)
            {
                policy = Withdraw(policy, count, on, dismantle: true);
                withdrawn += count;
                if (policy.Reserve == 0) policy = policy with { Posture = "Disarmed", Since = on };
                Announce("drawdown", "Strategic reserve reduced");
            }
            else
            {
                var growth = enlarge ? Math.Min(Math.Max(1, (int)Math.Ceiling(policy.Reserve * .05)),
                    (int)Math.Min(25, 12 * cost / rate)) : 0;
                count = (int)Math.Floor(count * Math.Min(access, industry) + 1e-8);
                policy = Renew(policy, inventory, count, growth, on);
                renewed += count;
                added += growth;
                if (growth > 0)
                {
                    pressure = Math.Max(pressure, .46);
                    Announce("expansion", "Strategic reserve expanded");
                }
            }
        }
        return Finish(policy.Reserve == 0 ? "Disarmed" : reduce ? "Reduction" : enlarge ? "Expansion" : "Renewal");

        double Fund(double share) => ProgrammeCost(force, position with
        {
            Programme = new(mandate, "", 0, share * operating, 0, 0, 0, 0, on)
        });

        void Announce(string type, string title) => events.Add(new($"programme-{id}-{on:yyyyMM}-{type}",
            "nuclear_programme_" + type, on, id, null, title, "Government decision on the strategic reserve.", null));

        NuclearPosition Finish(string status) => position with
        {
            Programme = new(mandate, status, months, cost, renewed, added, withdrawn, pressure, on)
            { RequiredMonths = policy?.Inventory == null ? required : 12, MaterialAccess = access, Scrutiny = scrutiny },
            Doctrine = policy,
            ApprovalChange = position.ApprovalChange - (pressure + scrutiny) * support * .08
        };
    }

    internal static NuclearDoctrine Renew(NuclearDoctrine policy, WarheadInventory inventory, int replaced, int growth, DateOnly on)
    {
        if (growth < 0 || replaced < 0 || replaced > policy.Available) throw new ArgumentOutOfRangeException(nameof(replaced));
        var site = inventory.Stores.First(s => !s.Blocked && s.Available > 0);
        return SetInventory(policy with { Retired = checked(policy.Retired + replaced) }, inventory with
        {
            AsOf = on,
            Produced = checked(inventory.Produced + replaced + growth),
            Stores = inventory.Stores.Replace(site, site with { Available = checked(site.Available + growth) })
        });
    }
}
