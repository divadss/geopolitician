using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class InterventionMarket
{
    // Keep quotes and execution aligned with WorldEngine's currency settlement.
    // A fixed exchange rate alone does not transfer the interest-rate mandate.
    public static bool CanSetPolicyRate(Scenario scenario, WorldState world, string country)
    {
        if (!ScenarioIndex.For(scenario).Countries.TryGetValue(country, out var issuer) ||
            world.Countries.FirstOrDefault(c => c.Id == country) is not { } state ||
            state.Institutions is { HasState: false } or { UsesMoney: false }) return false;
        var unit = issuer.CurrencyId;
        var external = ScenarioIndex.For(scenario).ExternalMoneyUsers;
        return !external.Contains(country) && ImportedPolicyRate(scenario, world, issuer) == null &&
            !scenario.Countries.Any(c => c.Id != country && c.CurrencyId == unit && !external.Contains(c.Id)) &&
            !PlayerProtection.ProtectedRate(scenario, world, unit);
    }

    internal static string? ImportedPolicyRate(Scenario scenario, WorldState world, CountryDefinition member)
    {
        if (ScenarioIndex.For(scenario).Currencies.GetValueOrDefault(member.CurrencyId)?.PolicyRateIssuer is { } source &&
            world.Currencies.Any(c => c.Id == source))
            return source;
        // Once a union is simulated, only its actual decisions apply. Older
        // worlds without that institution use the dated conversion calendar.
        if (world.Europe is { } union)
            return union.Countries.GetValueOrDefault(member.Id) is { EuroSince: { } since, EuroRatio: not null } &&
                since <= world.Date ? "EUR" : null;
        return scenario.History?.MonetaryCalendar?.Countries.GetValueOrDefault(member.Id)?
            .LastOrDefault(c => c.Peg != null && c.On <= world.Date)?.Peg?.Anchor;
    }

    private void Diplomacy()
    {
        var a = _country.Id;
        var b = _order.Partner!;
        if (a == b || !_world.Countries.Any(c => c.Id == b && c.Institutions?.HasState != false) ||
            _country.Institutions?.HasState == false ||
            _world.Constitution?.Federations.Any(f => f.Members.Contains(a) && f.Members.Contains(b)) == true) throw Invalid();
        if (_metric.Id == "trust")
        {
            var society = _country.Society ?? throw Invalid();
            var old = society.Relations.FirstOrDefault(r => r.Partner == b) ?? new(b, 50, 0, 0, _world.Date);
            var revised = old with { Trust = Change(old.Trust), LastContact = _world.Date };
            _country = _country with
            {
                Society = society with
                { Relations = [revised, .. society.Relations.Where(r => r.Partner != b)] }
            };
            return;
        }
        var dispute = WorldEngine.Pair(_scenario, _security, a, b);
        var opening = BilateralDiplomacy.Opening(_scenario.Security, a, b);
        var score = BilateralDiplomacy.Score(a, b, opening, dispute, _security.DiplomaticRelations);
        // Simulation drift can leave a fraction of a credit to the endpoint.
        // Accept only the cheapest whole-credit amount that reaches it.
        var raw = score.FromFirst + _delta;
        var edge = Math.CopySign(100, _delta);
        var value = Math.Abs(raw) >= 100 - 1e-10 && Math.Abs(raw - edge) < Math.Abs(_delta / _order.Credits) - 1e-10
            ? edge : Valid(raw, -100, 100);
        Record("opinion", score.FromFirst, value, "b.");
        _war = value <= -100 && score.FromFirst > -100 && !_security.Disputes.Any(d => d.Opposes(a, b));
        var relations = _security.DiplomaticRelations ?? ImmutableDictionary<string, BilateralScore>.Empty;
        var stored = string.CompareOrdinal(a, b) < 0 ? new BilateralScore(value, score.FromSecond) : new(score.FromSecond, value);
        _security = _security with { DiplomaticRelations = relations.SetItem(BilateralDiplomacy.Key(a, b), stored) };
        if (dispute != null)
        {
            var updated = dispute.SideA == a ? dispute with { AttitudeA = value } : dispute with { AttitudeB = value };
            _security = _security with { Disputes = _security.Disputes.Replace(dispute, updated) };
        }
    }

    private void Party()
    {
        var life = _country.Politics ?? throw Invalid();
        var party = life.Parties.FirstOrDefault(p => p.Id == _order.Party) ?? throw Invalid();
        if (life.Parties.Length < 2) throw Invalid();
        var index = life.Parties.IndexOf(party);
        var target = Change(party.Support, unit: "%");
        double[] Distribute(double[] values, double desired, double total = 100)
        {
            var rest = values.Where((_, i) => i != index).Sum();
            desired = Math.Clamp(desired, 0, Math.Min(100, total));
            return [.. values.Select((v, i) => i == index ? desired :
                (total - desired) * (rest > 0 ? v / rest : 1d / (values.Length - 1)))];
        }
        var support = Distribute([.. life.Parties.Select(p => p.Support)], target);
        var polls = Distribute([.. life.Parties.Select(p => p.Poll)], party.Poll + _delta);
        // Long-term bases are not a ballot. Independents, unrepresented
        // movements and the unaffiliated can leave part of the electorate
        // outside the listed bases. Do not assign that gap to rival parties.
        var bases = Distribute([.. life.Parties.Select(p => p.Base)], party.Base + _delta, life.Parties.Sum(p => p.Base));
        foreach (var (i, p) in life.Parties.Index())
            if (i != index) Record(p.Name, p.Support, support[i], "%");
        if (_country.Development is { } d)
            _country = _country with
            {
                Development = d with
                {
                    Observation = d.Observation with
                    { Parties = [.. life.Parties.Select((p, i) => new PublishedParty(p.Id, p.Name, support[i]))] }
                }
            };
        // Move the same fraction of available votes in every region. An additive
        // shift clipped at the endpoints would no longer match national support.
        var gain = target >= party.Support;
        var fraction = Math.Abs(target - party.Support) / Math.Max(1e-10, gain ? 100 - party.Support : party.Support);
        ImmutableArray<double> Shift(Constituency region)
        {
            var moved = (gain ? 100 - region.Support[index] : region.Support[index]) * fraction;
            return [.. region.Support.Select((v, i) => i == index ? Math.Clamp(v + (gain ? moved : -moved), 0, 100) :
                gain ? v * (1 - fraction) : v + moved * support[i] / (100 - target))];
        }
        var parties = life.Parties.Select((p, i) => p with { Base = bases[i], Poll = polls[i] }).ToList();
        var adjusted = PoliticalMonth.BallotWeights(_country, parties, support, life.Power, life.System);
        var detail = life.PartiesDetail;
        if (detail is { Samples.Count: > 0 })
        {
            var history = detail.Samples.ToArray();
            var sample = history[^1] with { Support = adjusted.ToDictionary(p => p.Id, p => p.Support) };
            var previous = history.Length > 1 ? history[^2] : null;
            history[^1] = sample;
            detail = detail with
            {
                Samples = history,
                Flows = PoliticalMonth.Transfers(previous, sample, adjusted),
                Changes = [.. detail.Changes.Select(x =>
                {
                    var delta = previous == null ? 0 : sample.Support.GetValueOrDefault(x.Party) - previous.Support.GetValueOrDefault(x.Party);
                    return x with { Change = delta, Other = x.Other + delta - x.Change };
                })]
            };
        }
        _country = _country with
        {
            Politics = life with
            {
                Parties = adjusted,
                PartiesDetail = detail,
                Regions = [.. life.Regions.Select(r => r.Support.Length != support.Length ? r : r with
                { Support = Shift(r) })]
            }
        };
    }

    private void National()
    {
        var key = _metric.Id;
        var c = _country;
        var e = c.EconomyReport;
        var p = c.Politics;
        var s = c.Society;
        var safe = c.Safety;
        switch (key)
        {
            case "support":
                _country = c with { GovernmentSupport = Change(c.GovernmentSupport) };
                if (c.Development is { } d) _country = _country with
                {
                    Development = d with
                    { Observation = d.Observation with { Support = _country.GovernmentSupport } }
                };
                break;
            case "debt":
                var value = Change(c.Debt, double.MaxValue, unit: "mil. " + _scenario.Countries[_index].CurrencyId);
                _country = c with { Debt = value, ForeignPrincipal = c.ForeignPrincipal?.Scale(_factor) };
                if (e != null)
                {
                    var t = e.Treasury;
                    _country = _country with
                    {
                        EconomyReport = e with
                        {
                            Treasury = t with
                            {
                                ShortBonds = t.ShortBonds * _factor,
                                MediumBonds = t.MediumBonds * _factor,
                                LongBonds = t.LongBonds * _factor,
                                ForeignHeld = t.ForeignHeld * _factor,
                                ForeignCurrency = t.ForeignCurrency * _factor,
                                FundBalance = t.FundBalance * _factor,
                                DebtRatio = t.DebtRatio * _factor,
                                ExternalPrincipal = _country.ForeignPrincipal
                            }
                        }
                    };
                    Record("Dluh / HDP", t.DebtRatio, t.DebtRatio * _factor, "share");
                }
                if (c.Development is { } dev) _country = _country with
                {
                    Development = dev with
                    { Observation = dev.Observation with { DebtUsd = dev.Observation.DebtUsd * _factor } }
                };
                break;
            case "incomeTax": _country = c with { IncomeTaxRate = Change(c.IncomeTaxRate, 1) }; break;
            case "interest":
                if (!CanSetPolicyRate(_scenario, _world, c.Id))
                    throw new InvalidOperationException("Tento stát neurčuje základní úrokovou sazbu své měny samostatně.");
                var money = ScenarioIndex.For(_scenario).Countries[c.Id].CurrencyId;
                var currency = _currencies.Single(r => r.Id == money);
                var nextRate = Change(currency.PolicyRate, 1);
                // Separate accounting slots for the same banknotes must
                // carry the new rate immediately, including before month end.
                var affected = _scenario.Countries.Where(member => ImportedPolicyRate(_scenario, _world, member) == money)
                    .Select(member => member.CurrencyId).Append(money).ToHashSet(StringComparer.Ordinal);
                _currencies = [.. _currencies.Select(unit => affected.Contains(unit.Id) ? unit with { PolicyRate = nextRate } : unit)];
                break;
            case "reserves" when e != null:
                _country = c with
                {
                    EconomyReport = e with
                    {
                        External = e.External with
                        { ReservesUsd = Change(e.External.ReservesUsd, double.MaxValue, e.External.FrozenUsd ?? 0, unit: "mil. USD") }
                    }
                };
                break;
            case "tariff" when e?.Customs is { } customs:
                if (_world.Countries.Count(r => r.EconomyReport?.Customs?.Authority == customs.Authority) != 1)
                    throw new InvalidOperationException("Jeden člen nemůže měnit sazbu celé celní unie.");
                _country = c with
                {
                    EconomyReport = e with
                    {
                        Customs = customs with
                        { PolicyAdjustment = Change(customs.PolicyAdjustment, .5, -Math.Min(customs.Manufactures, customs.Primary)) }
                    }
                };
                break;
            case "openness" when c.Institutions is { } inst:
                var practice = inst.Practice;
                _country = c with
                {
                    Institutions = inst with
                    {
                        Practice = practice with
                        {
                            Axes = practice.Axes with
                            { InternationalOpenness = Change(practice.Axes.InternationalOpenness) }
                        }
                    }
                };
                break;
            case "reputation" when c.Progress is { } progress:
                _country = c with { Progress = progress with { Reputation = Change(progress.Reputation) } };
                break;
            case "safety" when safe != null: _country = c with { Safety = safe with { SenseOfSafety = Change(safe.SenseOfSafety) } }; break;
            case "court" when safe != null: _country = c with { Safety = safe with { CourtTrust = Change(safe.CourtTrust) } }; break;
            case "police" when safe != null: _country = c with { Safety = safe with { PoliceTrust = Change(safe.PoliceTrust) } }; break;
            case "administration" when s != null: _country = c with { Society = s with { Administration = Change(s.Administration) } }; break;
            case "livingStandard" when s != null:
                var standard = Change(s.LivingStandard);
                _country = c with
                {
                    Society = s with { LivingStandard = standard, StandardShift = s.StandardShift + (standard - s.LivingStandard) }
                };
                break;
            case "businessConfidence" when s != null: _country = c with { Society = s with { BusinessConfidence = Change(s.BusinessConfidence) } }; break;
            case "mobility" when s != null: _country = c with { Society = s with { Mobility = Change(s.Mobility, 1) } }; break;
            case "consumer" when s != null:
                _country = c with { Society = s with { HouseholdConfidence = Change(s.HouseholdConfidence) } };
                break;
            case "innovation" when c.Development is { } development:
                var cost = DevelopmentModel.NextMilestoneCost(development.Milestones.Length);
                if (cost == 0) throw new InvalidOperationException("Země už dosáhla posledního technologického milníku.");
                _country = c with { Development = development with { Innovation = Change(development.Innovation / cost, 1) * cost } };
                break;
            case "skilled" when e != null:
                _country = c with
                {
                    EconomyReport = e with
                    {
                        Labour = e.Labour with
                        { SkilledShare = Change(e.Labour.SkilledShare, 1) }
                    }
                };
                break;
            case "vacancies" when e != null:
                var jobs = Change(e.Labour.Vacancies, e.Labour.Workforce, unit: "míst");
                var shift = (jobs - e.Labour.Vacancies) / e.Labour.Workforce;
                _country = c with
                {
                    EconomyReport = e with
                    {
                        Labour = e.Labour with
                        { Vacancies = jobs, HiringAdjustment = e.Labour.HiringAdjustment + shift }
                    }
                };
                break;
            default:
                var power = p?.Power ?? throw Invalid();
                power = key switch
                {
                    "stability" => power with { Stability = Change(power.Stability), StabilityShift = power.StabilityShift + _delta },
                    "loyalty" => Loyalty(power),
                    "legitimacy" => power with { Legitimacy = Change(power.Legitimacy) },
                    "media" => power with { MediaControl = Change(power.MediaControl) },
                    "competition" => power with { Competition = Change(power.Competition) },
                    "reform" => power with { ReformPressure = Change(power.ReformPressure), ReformShift = power.ReformShift + _delta },
                    "corruption" => power with { Corruption = Change(power.Corruption) },
                    _ => throw Invalid()
                };
                // Elections read de facto competition from institutional practice.
                // Keep the political report in step without rewriting the law.
                var institutions = c.Institutions;
                if (key == "competition" && institutions != null)
                {
                    var current = institutions.Practice;
                    institutions = institutions with
                    {
                        Practice = current with { Axes = current.Axes with { Competition = power.Competition } }
                    };
                }
                _country = c with { Politics = p with { Power = power }, Institutions = institutions };
                break;
        }
    }

    private PowerBalance Loyalty(PowerBalance power)
    {
        // The score is a weighted aggregate. Move its actual constituencies,
        // keeping influence and relative differences between blocs intact.
        var target = Change(power.Loyalty);
        if (power.Blocs.IsDefaultOrEmpty || power.Blocs.Sum(b => b.Influence) <= 0) throw Invalid();
        var current = power.Blocs.Sum(b => b.Influence * b.Loyalty) / power.Blocs.Sum(b => b.Influence);
        double Revised(double prior) => target == current ? prior : target > current
            ? prior + (100 - prior) * (target - current) / (100 - current)
            : prior * target / current;
        var stability = Math.Clamp(power.Stability + .41 * (target - power.Loyalty), 0, 100);
        Record("stability", power.Stability, stability, "b.");
        return power with
        {
            Loyalty = target,
            Stability = stability,
            Blocs = [.. power.Blocs.Select(b => b with { Loyalty = Math.Clamp(Revised(b.Loyalty), 0, 100) })]
        };
    }

    private void Power()
    {
        var book = _power?.Countries.GetValueOrDefault(_country.Id) ?? throw Invalid();
        if (_metric.Id == "grid")
        {
            var ids = _targets.Select(i => _definitions[i].Id).ToHashSet();
            Change(book.Regions.Where(g => ids.Contains(g.Region)).Sum(g => g.Capacity), double.MaxValue, unit: "TWh/měs.");
            book = book with
            {
                Regions = [.. book.Regions.Select(g => ids.Contains(g.Region) ? g with { Capacity = g.Capacity * _factor } : g)]
            };
        }
        else if (_metric.Id == "efficiency")
            book = book with { Efficiency = Change(book.Efficiency, 1.95, .1, "×") };
        else if (_metric.Id == "generation")
        {
            Change(book.Plants.Sum(x => x.Capacity), double.MaxValue, unit: "TWh/měs.");
            book = book with { Plants = [.. book.Plants.Select(p => p with { Capacity = p.Capacity * _factor })] };
        }
        else
        {
            var index = _metric.Id switch { "oilProduction" => 0, "gasProduction" => 1, _ => 2 };
            var fuels = book.Fuels.ToArray();
            fuels[index] = fuels[index] with { Capacity = Change(fuels[index].Capacity, fuels[index].Deposit, unit: "TWh/měs.") };
            book = book with { Fuels = fuels };
        }
        _power = _power with { Countries = new(_power.Countries) { [_country.Id] = book } };
    }
}
