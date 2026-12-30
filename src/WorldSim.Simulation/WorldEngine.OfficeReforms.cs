using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // A chamber majority does not override a separate constitutional reviewer.
    private bool ReturnedByCourt(PlayerState state, CountryState country, OfficialMotion bill, Division vote)
    {
        if (bill.Authority != "chamber" || bill.Action is not ("tax" or "budget" or "plan" or "levy" or "reform") ||
            country.Politics is not { } politics || country.Institutions?.Government?.Charter is not { } rules ||
            country.Assembly is not { } assembly) return false;
        var members = assembly.Seats.Values.Sum();
        if (members == 0) return false;
        var yes = vote.Votes ?? 0;
        var topic = bill.Action == "reform" ? "Electoral safeguards" : bill.Action;
        if (rules.Procedure.GuardianReview)
        {
            double Draw(string phase) => RandomEventCalendar.Sample(_scenario.EventSeed, bill.Filed,
                "cabinet/court/" + phase + "/" + bill.Action, state.Id);
            var proposed = new Bill(topic, bill.Filed, null, yes, members, "Passed", 0);
            if (PoliticalMonth.ConstitutionalReview(proposed, politics.Power, yes, members, Draw("review"), Draw("mediation")) == "Returned")
                return true;
        }
        if (rules.Procedure.Assent != AssentRule.Judicial && state.Charter.Assent != "court") return false;
        var checks = country.Institutions.Practice.Axes;
        if (checks.ExecutiveChecks < 40) return false;
        if (bill.Action == "reform" && FoundingCatalog.Forms.FirstOrDefault(f => f.Id == bill.Target) is { } model &&
            model.Id != state.Office!.Leader.Form && (model.Checks < checks.ExecutiveChecks - 20 ||
            model.Liberties < checks.CivilLiberties - 20)) return true;
        // A contested levy or cut cannot evade an entrenched minority veto or double majority.
        return vote.Chambers is { } result && (result.LowerVotes < result.LowerRequired ||
            result.UpperVotes < result.UpperRequired);
    }

    private static bool Ratifiable(PlayerState state, CountryState country, OfficialMotion reform, out string objection)
    {
        var life = country.Politics;
        var model = FoundingCatalog.Forms.First(f => f.Id == reform.Target);
        var existing = country.Institutions!.Practice.Axes;
        // Amending the electoral formula, devolution or economic articles
        // does not change the legal level of civil liberties.
        var difference = model.Id == state.Office!.Leader.Form ? 0 : model.Liberties - existing.CivilLiberties;
        objection = "review";
        if (state.Charter.Assent == "court" && difference < -25 && existing.ExecutiveChecks > 50)
            return false;
        if (state.Charter.Assent == "return" && difference < -20 &&
            country.Institutions.Government?.Presidency is { } head && head.Party != state.Office!.Party)
        {
            objection = "president";
            return false;
        }
        if (state.Charter.Structure != "unitary" && (life == null ||
            life.Regions.Count(r => (r.LocalSupport ?? r.Authority) >= 45) * 2 <= life.Regions.Length))
        {
            objection = "regions";
            return false;
        }
        if (state.Charter.Ballots == "binding" && (life == null || life.Turnout < 50 ||
            .5 * country.GovernmentSupport + .3 * life.Trust + .2 * state.Office!.Leader.Popularity +
            .22 * difference < 50))
        {
            objection = "referendum";
            return false;
        }
        return true;
    }

    private WorldState Reform(WorldState world, PlayerState player, OfficialMotion motion, Division division,
        NationalTransition.Route? entry = null)
    {
        var index = _countryIndex[player.Id];
        var country = world.Countries[index];
        var office = player.Office!;
        var leader = office.Leader;
        var date = world.Date;
        var institutions = country.Institutions!;
        var government = institutions.Government!;
        var model = FoundingCatalog.Forms.First(f => f.Id == motion.Target);
        var bypass = motion.Option == "override";
        if (bypass)
        {
            var control = .37 * government.ArmyLoyalty + .31 * government.SecurityLoyalty +
                .22 * (country.Society?.Administration ?? 50) + .1 * leader.Popularity;
            var resistance = .54 * institutions.Practice.Axes.ExecutiveChecks + .24 * government.Resilience +
                .22 * (country.Politics?.Power.Legitimacy ?? 50);
            government = government with
            {
                OfficerAmbition = Math.Min(100, government.OfficerAmbition + 17),
                ArmyLoyalty = Math.Max(0, government.ArmyLoyalty - 14),
                Protest = Math.Min(100, government.Protest + 25)
            };
            country = country with
            {
                GovernmentSupport = Math.Max(0, country.GovernmentSupport - 12),
                Institutions = institutions with { Government = government }
            };
            world = world with { Countries = world.Countries.SetItem(index, country) };
            office = office with { Leader = leader with { Standing = Math.Max(0, leader.Standing - 20) } };
            player = player with { Office = office };
            if (control < resistance + 8)
            {
                world = Minute(world, player, motion, "rejected", "constitutionalCrisis");
                if (control < resistance - 15 && government.ArmyLoyalty < 42)
                    return EndTenure(world, world.PlayerStates!.Find(player.Id)!, "exile", "coup", Sanctuary(player, world));
                return world;
            }
        }

        var changesForm = model.Id != leader.Form;
        var charter = changesForm ? player.Charter with
        {
            Succession = model.Crown == "hereditary" ? "equal" : model.Crown,
            Assent = "formal",
            Chambers = model.Id is "personal" or "absolute" or "junta" ? 0 : Math.Max(1, player.Charter.Chambers),
            Terms = model.Executive == ExecutiveModel.Royal || model.Id is "personal" or "junta" ? 0 : player.Charter.Terms,
            Religion = model.Id == "clerics" ? "established" : player.Charter.Religion,
            Structure = model.Id == "rotating" ? "federal" : player.Charter.Structure
        } : player.Charter with
        {
            Autonomy = motion.Option == "regional" ? "regional" : player.Charter.Autonomy,
            Economy = motion.Option is "market" or "social" or "planned" ? motion.Option : player.Charter.Economy
        };
        var current = government.Charter ?? _scenario.Countries[index].Charter ?? player.SignedRules;
        var rules = !changesForm && current != null ? current : FoundingMarket.Law(model, charter, date, leader.Age(date));
        if (motion.Option == "regional" && rules.Structure == StateStructure.Unitary)
            rules = rules with { Structure = StateStructure.Devolved };
        if (changesForm && player.Status == "Cabinet" && current != null)
            rules = rules with { Neutrality = current.Neutrality };
        if (government.Charter?.Crown != null && rules.Crown?.Rule == government.Charter.Crown.Rule)
            rules = rules with { Crown = government.Charter.Crown };
        player = player with
        {
            OriginalCharter = player.OriginalCharter ?? player.Charter,
            Charter = charter,
            SignedRules = rules
        };
        CountryState changed;
        if (!changesForm)
            changed = CharterAmendment.Enact(country, rules, motion.Option!, date);
        else
        {
            changed = EnactCharter(country, player, model.Id, date);
            var after = changed.Institutions!.Government!;
            var fresh = after with
            {
                Crown = rules.Crown == null ? null : government.Crown ?? after.Crown,
                Presidency = null,
                Committee = null,
                College = null,
                Indirect = null,
                Influence = null,
                GoverningParty = entry?.Id == "congress" ? office.Party : null,
                PendingReform = null,
                Interrupted = null,
                Legislature = null,
                Emergency = null,
                TransitionTerm = null,
                LastCoup = entry?.Id == "coup" ? date : government.LastCoup,
                LastRevolt = entry?.Id == "uprising" ? date : government.LastRevolt,
                ArmyLoyalty = Math.Clamp(after.ArmyLoyalty + (entry?.Loyalty ?? 0), 0, 100),
                Protest = Math.Clamp(after.Protest + (entry?.Protest ?? 0), 0, 100)
            };
            changed = changed with
            {
                Assembly = null,
                ExecutiveCycle = null,
                ParliamentaryOffices = null,
                LegislativeWinner = null,
                GovernmentTerm = country.GovernmentTerm + 1,
                GovernmentSupport = Math.Clamp(country.GovernmentSupport + (entry?.Support ?? 0), 0, 100),
                Institutions = changed.Institutions with { Government = fresh }
            };
        }

        var notice = new WorldEvent($"{player.Id}/reform/{motion.Id:N}", "constitutional_change", date, player.Id,
            null, player.Name + " · " + (entry?.Title ?? "Ústavní změna"), model.Name, player.PreviousEvent);
        world = world with { Events = world.Events.Add(notice), Countries = world.Countries.SetItem(index, changed) };
        if (changesForm && office.Leader.Mandate == motion.Mandate && player.InOffice)
        {
            // A transfer from the throne to an elected premier ends a royal
            // career. The former sovereign cannot appoint himself to the cabinet.
            if (entry == null && PlayerAuthority.Model(player).Executive == ExecutiveModel.Royal && model.Executive != ExecutiveModel.Royal)
            {
                world = Minute(world, player with { PreviousEvent = notice.Id }, motion, "implemented", division.Reason, division);
                return EndTenure(world, world.PlayerStates!.Find(player.Id)!, "opposition", "transition", null);
            }
            var prior = office.Terms;
            var close = MeasureOffice(world, player.Id);
            if (!prior.IsEmpty) prior = prior.SetItem(prior.Length - 1, prior[^1] with { Departure = "reform", Closing = close });
            var party = changed.Institutions!.Government!.GoverningParty;
            office = office with
            {
                Party = party,
                Agreement = null,
                Coalition = null,
                Leader = office.Leader with
                {
                    Mandate = leader.Mandate + 1,
                    Since = date,
                    Form = model.Id,
                    GovernmentTerm = changed.GovernmentTerm,
                    Capital = entry?.Capital ?? leader.Capital,
                    Popularity = changed.GovernmentSupport,
                    LastCoup = changed.Institutions.Government.LastCoup,
                    Acceded = rules.Crown?.Acceded,
                    Elected = 0,
                    LastElection = null
                },
                Checkpoint = close,
                Terms = prior.Add(new(leader.Generation, model.Id, party, entry?.Id ?? "reform", close)),
                Interests = PlayerAuthority.Groups(world, player, changed, office.Leader, office.Interests)
            };
            if (motion.Seat is { } id && player.Seats?.FirstOrDefault(s => s.Id == id && s.Role == GovernmentMarket.Executive) is { } head)
                player = player with
                {
                    Seats = [head with { Term = changed.GovernmentTerm, Form = model.Id,
                        Party = GovernmentMarket.Party(changed, head.Role), Since = date }]
                };
            player = player with
            {
                Transition = new(entry?.Id ?? motion.Option!, leader.Form, model.Id, date, changed.GovernmentTerm, notice.Id)
            };
        }
        return Minute(world, player with { Office = office, PreviousEvent = notice.Id }, motion, "implemented", division.Reason, division);
    }

    private static bool ValidPetition(WorldState world, PlayerState player, OfficialMotion motion)
    {
        var title = world.Constitution?.Order?.Status(player.Id);
        if (title == null || title.Status == "Dissolved") return false;
        if (!title.Lost) return motion.Region == null && motion.Withdrawal == null;
        var region = motion.Region ?? player.Region;
        var area = world.Security?.Occupations?.FirstOrDefault(o => o.RegionId == region);
        if (area == null || area.Since > motion.Filed || !PlayerAuthority.MaySeekWithdrawal(world, player.Id, area))
            return false;
        // Older saves only allowed petitions for the founding district.
        return motion.Withdrawal is { } request
            ? request.Controller == area.Controller && request.BattleId == area.BattleId
            : motion.Region == null && title.Since <= motion.Filed;
    }

    private WorldState RestoreMandate(WorldState world, PlayerState player, OfficialMotion motion, Division division)
    {
        var status = world.Constitution!.Order!.Status(player.Id)!;
        var office = player.Office!;
        var host = office.Leader.Host ?? Sanctuary(player, world);
        var support = player.Diplomacy?.Positions.Count(p => p.Recognition) ?? 0;
        office = office with { NextRestoration = LimitDate(world.Date, PlayerAuthority.RestorationInterval) };
        player = player with { Office = office };
        if (host == null || support < 3)
            return Minute(world, player, motion, "failed", "isolation");
        if (status.Lost)
        {
            var control = world.Security!.Occupations!.Value.First(o => o.RegionId == (motion.Region ?? player.Region));
            if (control.Resistance < .45 && AccessModel.Affinity(_scenario, world, host, control.Controller) < 30)
                return Minute(world, player, motion, "failed", "control");
            world = world with
            {
                Security = world.Security with
                {
                    Occupations = world.Security.Occupations!.Value.Replace(control, control with { WithdrawalOn = LimitDate(world.Date, 14) })
                }
            };
            return Minute(world, player, motion, "implemented", "withdrawal", division);
        }
        var government = world.Countries[_countryIndex[player.Id]].Institutions?.Government;
        if (government == null || government.Suspended || government.ArmyLoyalty < 45 && office.Leader.Standing < 60)
            return Minute(world, player, motion, "failed", "loyalty");
        var revised = office.Leader with { Status = "opposition", Mandate = office.Leader.Mandate + 1, Host = null, Cause = "return" };
        return Minute(world, player with { Office = office with { Leader = revised } }, motion, "implemented", "return", division);
    }
}
