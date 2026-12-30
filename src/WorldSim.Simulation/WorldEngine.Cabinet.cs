using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // A missed deadline is not consent. The cabinet may submit a routine
    // motion only when explicitly authorized. It follows the very same
    // approval, delay and execution process as a motion submitted in person.
    private WorldState ResolveDefault(WorldState world, PlayerState player, OfficialMotion motion)
    {
        var office = player.Office!;
        var policy = office.Policy;
        var country = world.Countries[_countryIndex[player.Id]];
        var action = motion.Action switch
        {
            "supplies" when policy.Scope == "emergency" && office.EmergencyUntil == null => "emergency",
            "supplies" => "prioritize",
            "inspection" => "audit",
            "corridor" when policy.Diplomacy == "trade" => "treaty",
            "mission" when policy.Diplomacy == "cooperation" => "treaty",
            "armistice" when policy.Peace == "ceasefire" => "peace",
            _ => null
        };
        WorldState Expired(string reason) => Minute(world, player, motion, "expired", reason);
        if (office.Leader.Mandate != motion.Mandate || !player.InOffice) return Expired("mandate");
        if (policy.Scope == "advice" || action == null || !PermitsFallback(player, motion, world))
            return Expired("signature");
        if (action == "prioritize" && motion.Act == "prioritySet") return Expired("prioritySet");
        var permission = PlayerAuthority.Powers(world, player, country).FirstOrDefault(p => p.Id == action);
        if (permission == null || permission.Obstacle != null) return Expired("unlawful");
        var cost = MotionCost(country, action, 1);
        if (action == "emergency" && (cost <= 0 || cost > FreeCash(country, office) + AvailableCredit(country, office)))
            return Expired("funds");
        var serial = new Guid(world.Date.DayNumber, (short)_countryIndex[player.Id], (short)(action switch
        {
            "emergency" => 1,
            "audit" => 2,
            "treaty" => 3,
            "peace" => 4,
            _ => 5
        }), 114, 111, 117, 116, 105, 110, 101, 1);
        var proposal = motion with
        {
            Id = serial,
            Action = action,
            Authority = permission.Authority,
            Stage = "filed",
            Origin = motion.Action,
            Target = action switch { "prioritize" => "Emergency", "treaty" or "peace" => motion.Target, _ => null },
            Option = action switch
            {
                "emergency" => motion.Target,
                "treaty" => motion.Action == "mission" ? "embassy" : "transit",
                "peace" => "truce",
                _ => null
            },
            Filed = world.Date,
            Review = LimitDate(world.Date, permission.Days),
            Value = action == "emergency" ? 1 : 0,
            Cost = cost
        };
        if (!ValidMotion(world, player, country, proposal)) return Expired("changed");
        var next = player with { Office = office with { Agenda = office.Agenda.Add(proposal) } };
        return Minute(world, next, proposal, "delegated", policy.Scope);
    }

    private WorldState CabinetMeeting(WorldState world, PlayerState player, bool monthly)
    {
        var office = player.Office!;
        var index = _countryIndex[player.Id];
        var country = world.Countries[index];
        var date = world.Date;
        if (office.EmergencyUntil <= date || !office.AdditionalRelief.IsDefaultOrEmpty && office.AdditionalRelief.Any(x => x.Until <= date))
        {
            var active = office.ReliefAt(date).ToArray();
            var primary = active.FirstOrDefault();
            office = Minuted(office with
            {
                Emergency = primary?.Kind,
                EmergencyUntil = primary?.Until,
                MonthlyEmergency = primary?.Monthly ?? 0,
                AdditionalRelief = active.Length < 2 ? default : [.. active.Skip(1)]
            },
                new(date, "emergency", "expired", "sunset", "law", "finance"));
        }
        if (office.AuditDue <= date)
        {
            var life = country.Politics;
            var checkedAmount = MotionCost(country, "audit", 0);
            var administration = Math.Max(0, AdministrationPaid(country) - office.IntelligenceSpending);
            var funded = administration >= checkedAmount && checkedAmount > 0 && life != null;
            var integrity = life?.Ministers is { Length: > 0 } ministers ? ministers.Min(m => m.Integrity) : 50;
            var corruption = life?.Power.Corruption ?? 0;
            var finding = funded && .6 * corruption + .4 * (100 - integrity) >= 55;
            // Rechecking the same accounts yields little new evidence. A full
            // year's turnover restores the value of independent confirmation.
            var last = office.LastAudit ?? office.Minutes.LastOrDefault(m => m.Action == "audit" && m.Result == "completed")?.On;
            var novelty = last == null ? 1 : Math.Clamp((date.DayNumber - last.Value.DayNumber) / 365d, 0, 1);
            var loss = finding ? -5 : funded ? 2 * novelty : 0;
            var leader = office.Leader;
            office = Minuted(office with
            {
                AuditDue = null,
                LastAudit = funded ? date : last,
                ProcurementCases = office.ProcurementCases + (finding ? 1 : 0),
                Leader = leader with { Standing = Math.Clamp(leader.Standing + loss, 0, 100) }
            }, new(date, "audit", funded ? "completed" : "failed", finding ? "conflict" : funded ? "cleared" : "funds",
                "court", "court", Cost: funded ? checkedAmount : 0));
            if (funded)
            {
                var power = life!.Power;
                country = country with
                {
                    Politics = life with
                    {
                        Power = power with { Corruption = Math.Max(0, corruption - (finding ? 4 : 0)) },
                        Trust = Math.Clamp(life.Trust + loss, 0, 100)
                    },
                    GovernmentSupport = Math.Clamp(country.GovernmentSupport + loss, 0, 100)
                };
                world = world with { Countries = world.Countries.SetItem(index, country) };
                if (finding && player.InOffice && country.Assembly is { Seats.Count: > 0 } assembly &&
                    country.GovernmentSupport < 30 && office.Party != null &&
                    assembly.Seats.GetValueOrDefault(office.Party) * 2 <= assembly.Seats.Values.Sum())
                {
                    country = country with { Assembly = assembly with { ConfidenceLostOn = date, Caretaker = true } };
                    if (player.Retired)
                        return ReplaceState(world with { Countries = world.Countries.SetItem(index, country) },
                            CloseVacancies(player with { Office = office, Seats = null }, date));
                    return EndTenure(world with { Countries = world.Countries.SetItem(index, country) },
                        player with { Office = office }, "opposition", "confidence", null);
                }
            }
        }
        if (monthly && player.InOffice)
        {
            office = PlayerAuthority.SeparatePetitionDates(office, date);
            if (office.IntelligenceStaff > 0 && (office.IntelligenceSpending > AdministrationPaid(country) ||
                country.PublicAccounts?.Law.Status == "Shutdown"))
                office = Minuted(office with { IntelligenceDirected = true, IntelligenceStaff = 0, IntelligenceSpending = 0, IntelligenceSince = null },
                    new(date, "intelligence", "suspended", "funds", "law", "finance"));
            if (player.HasExecutive && (office.NextPetition == null || office.NextPetition <= date))
            {
                var petitions = Petitions(world, player, office, country);
                if (petitions != office) office = petitions with { NextPetition = LimitDate(date, 60) };
            }
        }
        return office == player.Office ? world : ReplaceState(world, player with { Office = office });
    }

    // Staff and inspections are a subset of administration actually paid.
    // They never create an additional, unrecorded charge on the treasury.
    private static double AdministrationPaid(CountryState country) =>
        country.Budget == null || country.Budget.PaymentArrears > 0 ? 0 : Math.Max(0,
            Math.Min(country.Budget.CentralConsumption,
                country.PublicAccounts?.Months is [.., var last] ? last.Charges.Amount(BudgetChapter.Administration) : 0));

    internal static FiscalPolicy CabinetBudget(FiscalPolicy plan, CountryState government, GovernmentOffice office,
        DateOnly month, bool executive = true, double? transferBase = null, double? serviceBase = null)
    {
        if (plan.Credit is not { } market) return plan;
        var output = OutputOf(government);
        var limit = executive ? Math.Min(market.Limit, output * office.Policy.Borrowing / 100) : market.Limit;
        if (executive && office.Continuity?.Remit is { } mandate && mandate.Until > month)
            limit = Math.Min(limit, Math.Max(0, output * 12 * mandate.DebtLimit / 100 - government.Debt));
        var credit = market with
        {
            Limit = limit,
            FundLimit = Math.Max(0, market.FundLimit - (market.Limit - limit))
        };
        plan = plan with { Credit = credit };
        if (office.EmergencyUntil == null || government.PublicAccounts?.Law.Status == "Shutdown") return plan;
        var room = Math.Max(0, FreeCash(government, office) + limit - market.OpeningArrears);
        var programmes = office.ReliefAt(month).Where(x => x.Until.DayNumber - month.DayNumber > 1 && x.Monthly > 0).ToArray();
        var total = programmes.Sum(x => x.Monthly);
        if (total <= 0) return plan;
        var scale = Math.Min(1, room / total);
        var resources = transferBase ?? output;
        var indexed = serviceBase ?? resources;
        foreach (var item in programmes)
        {
            var amount = item.Monthly * scale;
            plan = item.Kind switch
            {
                "food" when resources > 0 => plan with { ExtraTransfers = plan.ExtraTransfers + amount / resources },
                "power" when resources > 0 => plan with { EnergyEquipmentShare = plan.EnergyEquipmentShare + amount / resources },
                "services" when indexed > 0 => plan with { CivilFunding = plan.CivilFunding + amount / (.20 * indexed) },
                _ => plan
            };
        }
        return plan;
    }

    private GovernmentOffice Petitions(WorldState world, PlayerState player, GovernmentOffice office, CountryState country)
    {
        var date = world.Date;
        bool Recent(string topic) => office.Minutes.Any(m => m.Action == topic &&
            date.DayNumber - m.On.DayNumber < 180);
        var war = world.Security!.Disputes.FirstOrDefault(d => d.Involves(player.Id) && d.WarSince != null && d.PeaceOn == null);
        if (war != null && office.Policy.Peace != "hold" && !Recent("armistice") && !Recent("peace"))
            return RequestReview(office, date, "armistice", "foreign", war.Id, 10);
        if (country.Politics?.Power.Corruption > 55 && office.AuditDue == null && !Recent("inspection") && !Recent("audit"))
            return RequestReview(office, date, "inspection", "court", "procurement", 22, MotionCost(country, "audit", 0));
        var need = office.Goals.Where(g => g.Status == "open" && g.Metric is "food" or "power" && g.Current < .9)
            .MinBy(g => g.Current);
        var supplies = need != null && office.EmergencyUntil == null && !Recent("supplies") && !Recent("emergency");
        if (supplies && need!.Current < .8)
            return RequestReview(office, date, "supplies", "finance", need.Metric, 14);
        var ties = player.Diplomacy!;
        var frontier = StateFrontier.Read(_scenario, world, player.Id);
        if (office.Policy.Diplomacy == "cooperation" && !Recent("mission") && !Recent("treaty"))
        {
            var mission = ties.Positions.Where(p => p.Embassy && !ties.Active("embassy", p.Country, date))
                .MaxBy(p => AccessModel.Affinity(_scenario, world, player.Id, p.Country));
            if (mission != null) return RequestReview(office, date, "mission", "foreign", mission.Country, 24);
        }
        if (office.Policy.Diplomacy == "trade" && !Recent("corridor") && !Recent("treaty"))
        {
            var contact = ties.Positions.Where(p => p.Transit && !ties.Active("transit", p.Country, date)
                    && frontier.With(p.Country)?.Passage == true)
                .MaxBy(p => AccessModel.Affinity(_scenario, world, player.Id, p.Country));
            if (contact != null) return RequestReview(office, date, "corridor", "foreign", contact.Country, 24);
        }
        if (office.Policy.Diplomacy == "security" && player.Charter.Alignment != "neutral" && !Recent("protection") &&
            !ties.Treaties.Any(t => t.Kind == "guarantee" && t.Ended == null))
        {
            var provider = ties.Positions.Where(p => p.Recognition && p.Basis != "war" && frontier.With(p.Country)?.Legal == true &&
                world.Security.Defense.Any(d => d.CountryId == p.Country && d.ActivePersonnel > 1000 && d.Readiness > 35))
                .MaxBy(p => AccessModel.Affinity(_scenario, world, player.Id, p.Country));
            if (provider != null) return RequestReview(office, date, "protection", "defence", provider.Country, 20);
        }
        if (player.FederalPartner is { } partner && !Recent("joint") &&
            world.Constitution!.Federations.All(f => !f.Members.Contains(player.Id)) &&
            ties.Positions.Any(p => p.Country == partner && p.Recognition && p.Basis != "war"))
            return RequestReview(office, date, "joint", "foreign", partner, 30);
        if (country.Institutions!.Government?.Monarchy == true && !Recent("court"))
        {
            var court = ties.Positions.Where(p => p.Recognition && p.Basis != "war" &&
                CompatibleCrowns(country, world.Countries[_countryIndex[p.Country]]))
                .MaxBy(p => AccessModel.Affinity(_scenario, world, player.Id, p.Country));
            if (court != null) return RequestReview(office, date, "court", "court", court.Country, 30);
        }
        return supplies ? RequestReview(office, date, "supplies", "finance", need!.Metric, 14) : office;
    }
}
