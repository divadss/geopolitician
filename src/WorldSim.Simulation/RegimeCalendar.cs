using System.Collections.Immutable;
using WorldSim.Core;
using static WorldSim.Core.RegimeState;

namespace WorldSim.Simulation;

internal sealed record PoliticalSignals(bool Army = true, double Contagion = 0, bool Rebellion = false,
    double RebelProgress = 0, bool RebelsWon = false, string? Invader = null, double Occupied = 0,
    bool Fighting = false, string? Sponsor = null, double Funding = 0, string? Challenger = null,
    string? Refuge = null, CivilConflict? Conflict = null, CalibrationParameters? Calibration = null, double CoupWave = 0, double Defection = 0, bool Divided = false,
    CrownDecision? SharedCrown = null, DateOnly? JointAccession = null, int Intelligence = 0,
    ImmutableArray<RegionalClaim> Claims = default, double FoodEmergency = 0, bool FoodReported = false,
    DefenseState? Force = null, IReadOnlySet<string>? Capitals = null, double WarBacklash = 0, bool Disaster = false,
    ImmutableArray<UnrestSignal> Districts = default);

internal static partial class RegimeCalendar
{
    internal static double WorkCapacity(CountryState c, string? region = null)
    {
        var (labour, loss) = ProductionConstraints(c, region, 0);
        return labour * (1 - loss);
    }

    // A contested district limits the factories and services that can operate.
    // It does not lower every worker's productivity or payroll in addition to
    // closing those facilities. A strike can still reduce the workforce.
    internal static (double Labour, double Loss) ProductionConstraints(CountryState c, string? region, double damage)
    {
        var order = c.Institutions?.Government;
        if (order == null) return (1, damage);
        var district = region == null ? null : RegionalAuthority.Find(order, region);
        var labour = order.StrikeMonths > 0 && !IndustrialRelations.General(c) ? 1 - LabourAction.LostHours(c, order) : 1;
        if (c.PublicAffairs?.Unions.FirstOrDefault(b => b.Sector == "public") is { } civil)
            labour *= 1 - .12 * IndustrialRelations.LostTime(civil, c.PublicAffairs.Reviewed ?? default);
        if (region != null && c.PublicOrder?.Districts.FirstOrDefault(x => x.Region == region) is { } local)
            labour *= 1 - local.Disruption;
        if (district == null && order.Authority == Collapse) return (.82 * labour, damage);
        return (labour, district == null ? damage : Math.Max(damage, 1 - RegionalAuthority.Operations(district)));
    }

    internal static RegimeState Opening(CountryDefinition country, DateOnly date)
    {
        var baseline = InstitutionProfiles.Opening(country);
        var a = baseline.Practice.Axes;
        var level = country.Regime;
        var form = baseline.Form;
        var authority = PoliticalMonth.Profile(country).Regime;
        if (country.Charter?.Fragmented == true) authority = Collapse;
        var system = country.Charter?.System ?? (country.ExecutiveElectionLaw != null ? Presidential :
            country.ElectionLaw?.FormsGovernment == true ? Parliamentary : baseline.Succession);
        var index = Index(a);
        // Keep the historical category at the origin. Crossing a boundary always
        // requires a change in the corresponding direction, even for outliers.
        var anchor = level switch
        {
            Closed => Math.Clamp(index, 6, 19),
            Restricted => Math.Clamp(index, 31, 44),
            Electoral => Math.Clamp(index, 56, 69),
            Liberal => Math.Clamp(index, 81, 94),
            _ => index
        };
        var (years, shifts, previous) = RegimeLegacy.Before2000(country.Id);
        if (previous != level) years = 0;
        var changes = System.Numerics.BitOperations.PopCount(shifts);
        var history = CoupHistory.Opening(country.Id);
        var strength = .38 * a.ExecutiveChecks + .28 * a.CivilianControl + .19 * a.CivilLiberties +
            15 * Math.Clamp(baseline.Capacity, 0, 1) + .4 * years - 2 * changes;
        return new(date.AddDays(-1), date, level, form, system, authority, anchor - index,
            35 + .45 * a.CivilianControl, 75 - .52 * a.CivilianControl, Math.Clamp(strength, 0, 100))
        {
            PriorYears = years,
            PriorChanges = changes,
            Window = new(shifts, previous ?? level),
            LastCoup = history.Takeover,
            InterventionAttempts = history.Attempts,
            Charter = country.Charter,
            TransitionTerm = authority == Interim ? country.Authority?.Transition : null,
            NewConstitution = authority is Collapse or Interim or Junta,
            Restoration = country.Charter?.Restoration
        };
    }

    // A certified multiparty return is evidence of electoral access. A
    // consultative poll under an unelected executive is insufficient. Neither
    // result establishes free elections, civil liberties or judicial review.
    internal static bool ContestedMandate(CountryState? state, RegimeState g, DateOnly date)
    {
        if (state?.Assembly is not { Constituent: false, Provisional: false, Ballots.Count: > 0 } chamber ||
            g.Suspended || g.Charter is not { } rules || state.Politics is not { } life ||
            state.ElectionCycle is not { SuspendedOn: null, ReviewOn: null, RerunOrderedOn: null } cycle ||
            cycle.LastElection != chamber.Election || chamber.Election > date ||
            g.Level == Closed && chamber.Election < g.Since ||
            state.NextElection == DateOnly.MaxValue || state.NextElection < date ||
            g.NewConstitution && g.Elections == null) return false;

        // A chamber can appoint the government directly. Where the chief
        // executive is elected separately, require a real second route.
        var executive = rules.Executive switch
        {
            ExecutiveModel.Parliamentary or ExecutiveModel.AssemblyPresident or ExecutiveModel.Directory => true,
            ExecutiveModel.Dual or ExecutiveModel.Presidential =>
                rules.Head == HeadSelection.Parliament && g.Indirect is { Acting: false } indirect &&
                indirect.Since <= date && indirect.Next >= date && indirect.Next < DateOnly.MaxValue ||
                rules.Head is HeadSelection.Popular or HeadSelection.Electors &&
                // A parliamentary contest cannot supply the missing choice
                // in a separately elected executive's most recent ballot.
                !(g.Presidency?.Unopposed ?? state.ExecutiveCycle?.Unopposed ?? false) &&
                (g.Presidency is { Acting: false } mandate && mandate.Since <= date &&
                    mandate.Next >= date && mandate.Next < DateOnly.MaxValue ||
                    state.ExecutiveCycle is { Officeholder.Acting: false } head &&
                    head.Officeholder.TermStarted <= date && head.NextElection >= date && head.NextElection < DateOnly.MaxValue ||
                    chamber.PresidentialResult is { Candidates: >= 2 } joint && joint.Date <= date),
            _ => false
        };
        if (!executive) return false;
        string? first = null;
        foreach (var party in life.Parties)
        {
            // A legal challenger can lose every district. Require a recorded
            // vote, not a seat. A joint candidacy counts once.
            if (!party.Admitted || party.Id == life.System.Act?.ReservedParty ||
                !ElectionField.Permitted(g, rules, party.Id, date, out var ticket) ||
                ticket == null || first == ticket) continue;
            if (!ElectionField.ReceivedVotes(chamber.Ballots, party.Id)) continue;
            if (first != null) return true;
            first = ticket;
        }
        return false;
    }

    internal static RegimeState Classify(RegimeState g, PoliticalAxes axes, DateOnly date,
        CountryState? country = null)
    {
        if (g.Suspended || g.Level is not (Closed or Restricted or Electoral or Liberal)) return g;
        var value = Index(axes) + g.Offset;
        var target = g.Level switch
        {
            Closed when value >= 27 || ContestedMandate(country, g, date) => Restricted,
            Restricted when value <= 23 && !ContestedMandate(country, g, date) => Closed,
            Restricted when value >= 52 && (!g.NewConstitution ||
                g.PartyTerms > 0 && ContestedMandate(country, g, date)) => Electoral,
            Electoral when value <= 48 => Restricted,
            Electoral when value >= 77 => Liberal,
            Liberal when value <= 73 => Electoral,
            _ => g.Level
        };
        if (target == g.Level)
            return g is { Candidate: null, CandidateMonths: 0 } ? g : g with { Candidate = null, CandidateMonths = 0 };
        var months = target == g.Candidate ? g.CandidateMonths + 1 : 1;
        if (months < 4 || date.DayNumber - g.Since.DayNumber < 180)
            return g with { Candidate = target, CandidateMonths = months };
        return g with { Level = target, Since = date, PriorYears = 0, Candidate = null, CandidateMonths = 0 };
    }

    internal static CountryState Review(CountryDefinition def, CountryState c, PoliticalSignals signals,
        DateOnly date, int seed, ImmutableArray<WorldEvent>.Builder events)
    {
        if (c.Institutions is not { HasState: true } institutions || c.Politics == null ||
            institutions.Government?.Reviewed >= date) return c;
        return new ReviewMonth(def, c, signals, date, seed, events).Run();
    }

    private sealed partial class ReviewMonth(CountryDefinition def, CountryState country, PoliticalSignals input,
        DateOnly date, int seed, ImmutableArray<WorldEvent>.Builder events)
    {
        private ImmutableArray<LocalGovernment> distribution;
        private RegimeState g = country.Institutions!.Government ?? Opening(def, date);
        private readonly CalibrationParameters parameters = input.Calibration ?? CalibrationParameters.Default;
        private readonly PowerBalance power = country.Politics!.Power;
        private InstitutionState institutions = country.Institutions!;
        private PoliticalAxes Axes => institutions.Practice.Axes;
        private CountryState result = null!;
        private bool replaced;
        private bool decision;
        private double strain;
        private double Draw(string key) => RandomEventCalendar.Sample(seed, date, "constitution/" + key, country.Id);
        private static double Clamp(double x) => Math.Clamp(x, 0, 100);
        private static double Move(double x, double y, double rate) => Clamp(x + rate * (y - x));

        private void Record(string reason, string type = "political_crisis", CouncilAgreement? agreement = null)
        {
            var change = new RegimeChange(date, reason, g.Level, g.Form, g.Authority) { CouncilVote = agreement };
            var history = g.History.Add(change);
            if (history.Length > 120) history = history.RemoveAt(0);
            g = g with { History = history };
            events.Add(new($"{date:yyyyMMdd}/constitution/{country.Id}/{type}/{reason}", type, date,
                country.Id, null, reason, g.Level, null));
        }

        // Political measures must not be erased by a concurrent fiscal or
        // decentralisation reform. Preserve its other targets and elapsed time.
        private void Amend(Func<PoliticalAxes, PoliticalAxes> adjust, Func<PoliticalAxes, PoliticalAxes>? practice = null)
        {
            InstitutionRules Apply(InstitutionRules r) => r with { Axes = adjust(r.Axes) };
            InstitutionRules Implement(InstitutionRules r) => r with { Axes = (practice ?? adjust)(r.Axes) };
            institutions = institutions with
            {
                Practice = Implement(institutions.Practice),
                Laws = Apply(institutions.Laws),
                Transition = institutions.Transition is { } t ? t with
                {
                    StartingPractice = Implement(t.StartingPractice),
                    Target = Apply(t.Target),
                    PracticeTarget = t.PracticeTarget == null && practice == null ? null : Implement(t.PracticeTarget ?? t.Target)
                } : null
            };
        }

        private void Shift(double contest, double rights, double checks, double civilian = 0)
        {
            Amend(a => a with
            {
                Competition = Clamp(a.Competition + contest),
                CivilLiberties = Clamp(a.CivilLiberties + rights),
                ExecutiveChecks = Clamp(a.ExecutiveChecks + checks),
                CivilianControl = Clamp(a.CivilianControl + civilian)
            });
        }

        public CountryState Run()
        {
            result = country;
            if (g.FoundingApproval != null && (g.Authority != Interim || g.Since.AddYears(2) <= date))
                g = g with { FoundingApproval = null };
            var first = country.Institutions!.Government == null;
            if (!first && (g.Window == null || date.Year != g.Reviewed.Year))
                g = RegimeContinuity.Advance(g, country.Id, date);
            // Upgrade old opening snapshots without undoing an intervening revolution.
            if (!first && g.Charter == null && !g.NewConstitution && def.Charter is { } openingCharter)
                g = g with
                {
                    Charter = openingCharter,
                    Restoration = openingCharter.Restoration,
                    System = openingCharter.System,
                    Form = InstitutionProfiles.Opening(def).Form,
                    Level = g.Level == "Constitutional monarchy" ? def.Regime : g.Level
                };
            if (g.Charter == null && g.NewConstitution)
                g = g with { Charter = CharterDraft.Recover(g) };
            if (g.Interrupted != null && !CharterReturn.Valid(g, date)) g = g with { Interrupted = null };
            var original = g;
            if (first && g.Suspended)
                result = result with
                {
                    NextElection = DateOnly.MaxValue,
                    ExecutiveCycle = null,
                    ElectionCycle = null,
                    Assembly = g.Authority == Junta ? null : result.Assembly
                };
            g = g with
            {
                Reviewed = date,
                Cooldown = Math.Max(0, g.Cooldown - 1),
                EmergencyMonths = g.Suspended ? g.EmergencyMonths + 1 : 0
            };
            ReviewPublicOrder();
            UpdatePressures();
            ApplyMandate();
            var charter = power.CharterAdopted;
            var delegation = g.Charter?.DelegationMandate == true && !g.NewConstitution && !g.Suspended &&
                def.ElectionLaw == null && def.ExecutiveElectionLaw == null && country.ElectionCycle == null &&
                country.ExecutiveCycle == null && country.NextElection == DateOnly.MaxValue;
            var drafting = delegation || country.Institutions!.Statutes?.RoyalInitiative == true && charter == null && !g.NewConstitution;
            if (charter == date)
            {
                if (g.Charter?.Executive != ExecutiveModel.Parliamentary)
                    g = RoyalReform.Enact(g, Axes, date);
                Record("Royal charter enacted", "constitutional_change");
            }
            else if (!first)
            {
                CivilAuthority();
                if (!decision) Intervention();
                if (!decision) Streets();
                if (!decision && delegation) LocalMandate();
                if (!decision && g.Suspended) Transition();
                if (!decision && !g.Suspended && !drafting)
                {
                    ReviewSafeguards();
                    Institutions();
                }
            }
            if (!decision && !drafting)
            {
                var old = g.Level;
                g = Classify(g, Axes, date, result);
                if (old != g.Level)
                {
                    if (g.Democracy && g.Monarchy)
                    {
                        if (g.Form == "Monarchy" && g.Authority.Contains("monarchy", StringComparison.OrdinalIgnoreCase))
                            g = g with
                            {
                                Form = "Constitutional monarchy",
                                Authority = "Constitutional monarchy",
                                System = Parliamentary,
                                Charter = g.Charter is { } monarchy
                                    ? monarchy with { Executive = ExecutiveModel.Parliamentary, HeadPower = Math.Min(22, monarchy.HeadPower) } : null
                            };
                        if (result.NextElection == DateOnly.MaxValue && result.ExecutiveCycle == null) LaunchElections();
                        g = g with { SuppressedParty = null };
                    }
                    else if (g.Democracy)
                    {
                        if (g.Military || result.NextElection == DateOnly.MaxValue && result.ExecutiveCycle == null)
                            LaunchElections();
                        g = g with { Authority = Civil, SuppressedParty = null };
                    }
                    else if (!g.Democracy && g.Authority is Liberal or Electoral or Civil or Restricted)
                        g = g with
                        {
                            Authority = g.Level != Closed ? Restricted :
                                g.PermitsElections(result) ? Civil : "Personalist rule"
                        };
                    if (old == Closed && g.Level == Restricted && result.NextElection == DateOnly.MaxValue &&
                        result.ExecutiveCycle == null) LaunchElections();
                    if (g.NewConstitution && !g.PermitsElections())
                    {
                        g = g with { Presidency = null };
                        result = result with
                        {
                            NextElection = DateOnly.MaxValue,
                            ElectionCycle = null,
                            Assembly = result.Assembly is { } assembly ? assembly with
                            {
                                Pending = null,
                                Premier = null,
                                Nomination = null,
                                PresidentialResult = null,
                                Investiture = null,
                                Formation = null,
                                EarlyVote = null,
                                Censure = null,
                                UpperInvestiture = null,
                                PriorCensure = false,
                                AppointedOn = null,
                                Confidence = null
                            } : null
                        };
                    }
                    Record("Change in political rights", "regime_transition");
                }
            }
            if (!decision && !drafting && country.DeploymentMandate == null) TerritorialAmendment();
            Throne(original, drafting);
            Committee();
            Participation();
            if (g.Authority == Collapse || g.Rival != null || !input.Claims.IsDefaultOrEmpty ||
                input.Conflict is { ResolvedOn: null } || !g.Districts.IsDefaultOrEmpty)
            {
                var districts = !distribution.IsDefault && !replaced ? distribution :
                    RegionalAuthority.Allocate(result, g, input, date);
                if (districts.IsEmpty && !g.Districts.IsDefaultOrEmpty)
                    Record("Central services restored", "civil_authority");
                else if (!districts.IsEmpty && g.Districts.IsDefaultOrEmpty)
                    Record("Regional authorities assumed local services", "civil_authority");
                g = g with { Districts = districts };
            }
            if (!replaced && !drafting) Investiture();
            if (!replaced && !drafting) Legislature();
            if (!replaced) EmergencyPowers();
            var life = result.Politics!;
            var balance = life.Power;
            var authority = g.Authority;
            if (authority is Liberal or Electoral or Restricted && g.Level is Liberal or Electoral or Restricted)
                authority = g.Level;
            g = g with
            {
                Authority = authority,
                PriorYears = g.Since == original.Since ? g.PriorYears : 0,
                CivilianSince = RegimeContinuity.CivilianControl(g, date)
            };
            var changed = original.Authority != authority || replaced || charter == date;
            var pillar = changed ? authority switch
            {
                Junta => "Officer council",
                Interim => CivilTransition.Interim,
                Civil => Civil,
                Liberal or Electoral => "Elected government",
                _ => authority
            } : balance.Pillar;
            balance = balance with
            {
                Regime = authority,
                Pillar = pillar,
                Competition = Axes.Competition,
                MediaControl = Math.Max(balance.MediaControl, g.ElectoralBias * 2),
                Contest = changed ? null : balance.Contest
            };
            var influence = InstitutionalReview.Evaluate(result, institutions, g, input);
            if (!first && !replaced && g.Influence?.Relationship != influence.Relationship)
            {
                if (influence.Relationship == ExecutiveRelationship.Cohabitation)
                    Record("Cohabitation began", "constitutional_change");
                else if (g.Influence?.Relationship == ExecutiveRelationship.Cohabitation)
                    Record("Cohabitation ended", "constitutional_change");
            }
            g = g with { Influence = influence };
            if (g.StrikeMonths > 0)
                result = result with
                {
                    GovernmentSupport = Clamp(result.GovernmentSupport -
                    .4 - 1.1 * LabourAction.Reach(result, g.Organization))
                };
            var directives = result.Directives;
            if (directives?.UnrestOnce != null)
            {
                directives = directives with { UnrestOnce = null };
                if (directives == new DomesticOrders(directives.Term)) directives = null;
            }
            return result with
            {
                PublicOrder = publicOrder,
                Directives = directives,
                Institutions = institutions with
                {
                    Government = g,
                    Statutes = g.NewConstitution && !g.Suspended && (replaced || !original.NewConstitution || g.Elections != original.Elections)
                        ? (institutions.Statutes ?? new Statutes()) with
                        {
                            Ballot = g.Elections?.Ballot,
                            PendingBallot = null,
                            RoyalInitiative = false,
                            Council = g.Charter?.Executive == ExecutiveModel.Directory,
                            Rotation = g.Charter?.Executive == ExecutiveModel.Directory,
                            Proposal = null,
                            Introduced = null
                        } : institutions.Statutes
                },
                Politics = life with { Power = balance, Agreement = g.Suspended ? authority : life.Agreement }
            };
        }

        private void ApplyMandate()
        {
            if (g.Suspended || g.Military || country.Politics?.Direction is not { } d) return;
            if ((d.Veto || d.Recovery > .08) && g.Programme == "Executive consolidation")
            {
                HaltReform(repeal: institutions.Transition == null && ReformReview.Repudiated(country, g));
            }
            if (d.Pressure <= 0 && d.Recovery <= 0) return;
            var emergency = g.Protest > 50 || power.CrisisMonths >= 2;
            var control = d.Pressure * (.68 + .48 * d.Appointments) * (emergency ? 1.24 : 1);
            var restore = d.Recovery;
            var bias = Math.Clamp(g.ElectoralBias + .43 * control - .92 * restore, 0, 32);
            if (bias >= 3 && g.ElectoralBias < 3) Record("Electoral commission independence weakened");
            if (bias >= 7 && g.ElectoralBias < 7) Record("Partisan electoral rules");
            if (control > .5 && d.Appointments > .25 && d.Capture < .32 && Draw("staff purge") < .08 &&
                country.Politics.Parties.FirstOrDefault(p => p.Id == d.Party) is { } ruling &&
                country.Politics.Ministers.Any(m => m.Party != ruling.Name))
            {
                result = result with
                {
                    Politics = country.Politics with
                    {
                        Ministers = [.. country.Politics.Ministers.Select(m => m.Party == ruling.Name ? m :
                        m with { Party = ruling.Name, Skill = Math.Max(0, m.Skill - 10) })]
                    }
                };
                Record("Cabinet purge");
            }
            if (d.Capture >= .32 && d.Pressure > .2 && g.System == Presidential &&
                Axes.ExecutiveChecks < 55 && !g.UnlimitedTerms && Draw("term limits") < .08 * control)
            {
                g = g with { UnlimitedTerms = true };
                Record("Presidential term limits lifted");
            }
            if (d.Capture > .25 && d.Pressure > .2 && Axes.CivilLiberties < 48 && g.SuppressedParty == null &&
                country.Politics.Parties.Count(p => p.Admitted) >= 3 && Draw("opposition restrictions") < .09 * control)
            {
                var rival = country.Politics.Parties.Where(p => p.Admitted && p.Id != d.Party &&
                    country.Assembly?.Cabinet?.Contains(p.Id) != true).MaxBy(p => p.Support);
                if (rival != null)
                {
                    g = g with { SuppressedParty = rival.Id };
                    Record("Opposition party banned");
                }
            }
            g = ElectoralSafeguards.SetBias(g, bias) with
            {
                SuppressedParty = restore > .1 && bias < 5 ? null : g.SuppressedParty,
                UnlimitedTerms = g.UnlimitedTerms && !(restore > .1 && Axes.ExecutiveChecks > 55),
                SecurityLoyalty = Clamp(g.SecurityLoyalty + .38 * control - .2 * restore),
                OfficerAmbition = Clamp(g.OfficerAmbition + .32 * control * d.Intent.Militarism - .22 * restore)
            };
            // A formal constitutional programme already changes these same axes this month.
            if (g.Programme != null) return;
            Shift(.78 * restore - .63 * control, .9 * restore - control * (1 - d.Intent.Press),
                restore - 1.12 * control * (1 - d.Intent.Courts), .32 * restore - .52 * control * d.Intent.Militarism);
        }

        private void EmergencyPowers()
        {
            var old = g.Emergency;
            if (old == null && EmergencyProtocol.Threat(input, g, power) == null) return;
            var order = EmergencyProtocol.Review(result, g, input, date,
                old is { Ended: null } && old.Expires <= date ? Draw("emergency override") : 1);
            if (order == old) return;
            g = g with { Emergency = order };
            if (order == null) return;
            if (order.Outcome == EmergencyOutcome.Overridden && old?.Outcome != order.Outcome)
            {
                // Continuing without authority damages checks beyond the life
                // of the decree. Ordinary relief changes no constitutional law.
                Shift(-.4, -1.6, -1.2);
                result = result with { GovernmentSupport = Clamp(result.GovernmentSupport - 2) };
            }
            Record(order.Outcome switch
            {
                EmergencyOutcome.Declared when order.Declared == date => "State of emergency declared",
                EmergencyOutcome.Renewed when order.Renewals != old?.Renewals => "Emergency mandate renewed",
                EmergencyOutcome.Overridden when old?.Outcome != order.Outcome => "Emergency continued without consent",
                EmergencyOutcome.Lifted => "Emergency measures lifted",
                EmergencyOutcome.Refused => "Emergency renewal rejected",
                EmergencyOutcome.Annulled => "Emergency decree annulled",
                EmergencyOutcome.TermLimit => "Emergency mandate expired",
                EmergencyOutcome.Superseded => "Emergency mandate superseded",
                _ => "Emergency priorities changed"
            }, "emergency_review");
        }

        private void UpdatePressures()
        {
            var a = Axes;
            var fiscal = Math.Clamp((country.Budget?.PaymentArrears ?? 0) / Math.Max(1, country.Budget?.Revenue ?? 0), 0, 1);
            var distress = Math.Clamp((country.Development?.Pressure?.Severity ?? 0) + .18 * (country.EconomyReport?.Links?.LivingPressure ?? 0), 0, 1);
            var risk = Math.Clamp(country.Society?.Civic?.Risk ?? 0, 0, 1);
            var discontent = Math.Max(0, 55 - country.GovernmentSupport);
            var backsliding = Math.Max(0, power.MediaControl - 50);
            var election = country.ElectionCycle?.LastElection >= date.AddMonths(-2) ||
                country.ExecutiveCycle?.LastElection >= date.AddMonths(-2) ||
                country.Assembly is { Constituent: false } elected && elected.Election >= date.AddMonths(-2);
            if (election && (g.LastFraud == null || g.LastFraud < date.AddMonths(-4)))
            {
                if (g.ElectoralBias >= 8 || country.ElectionCycle?.RerunOrderedOn != null ||
                    Draw("fraud") < Math.Max(0, 60 - a.ExecutiveChecks) * .0015)
                {
                    g = g with { LastFraud = date };
                    Record("Disputed election");
                }
            }
            var exposure = country.Exposure;
            var rebellion = RegionalAuthority.RebellionExposure(country.Politics!.Regions, input);
            strain = Clamp(.52 * discontent + input.WarBacklash + (exposure?.ConfidenceLoss ?? 0) +
                8 * (exposure?.MigrationPressure ?? 0) + 22 * (exposure?.Withdrawal ?? 0) -
                rebellion * 12 * (exposure?.ForeignShield ?? 0) + 19 * distress + 20 * risk + 17 * fiscal + 6 * input.Contagion +
                15 * rebellion + (g.LastFraud >= date.AddMonths(-5) ? 27 : 0) +
                Math.Min(18, 2 * power.CrisisMonths) + 22 * input.Occupied + Math.Min(8, input.Funding * 12));
            var officer = power.Blocs.FirstOrDefault(b => b.Name == "Senior officers");
            var police = power.Blocs.FirstOrDefault(b => b.Name == "Security services");
            var age = RegimeContinuity.Maturity(g, date);
            var legacy = 15 * MilitaryIntervention.Legacy(g, date, 10);
            var resilience = Move(g.Resilience, .32 * a.ExecutiveChecks + .31 * a.CivilianControl +
                .22 * (country.Society?.Administration ?? 50) + 15 * age - legacy - 2 * g.PriorChanges, .025);
            var army = Move(g.ArmyLoyalty, 16 + .34 * (officer?.Loyalty ?? power.Loyalty) +
                .38 * a.CivilianControl + .18 * power.Legitimacy - .47 * strain - 12 * fiscal - 22 * input.Defection, .16);
            var security = Move(g.SecurityLoyalty, 22 + .48 * (police?.Loyalty ?? power.Loyalty) +
                .27 * power.Legitimacy + .12 * backsliding - .55 * strain, .18);
            var ambition = Move(g.OfficerAmbition, 57 - .48 * a.CivilianControl + .3 * (officer?.Ambition ?? 45)
                + .25 * strain + legacy, .12);
            // Discontent and the ability to organize in public are different.
            // A loyal security apparatus can disrupt coordination, not remove
            // hardship or sympathy for a protest within the armed forces.
            var obstruction = Math.Clamp((power.MediaControl - 55) / 45, 0, 1) *
                (1 - a.CivilLiberties / 100) * Math.Clamp((security +
                    (g.Committee?.Surveillance ?? input.Intelligence)) / 130, 0, 1);
            var civic = Move(g.Organization, .25 * a.CivilLiberties + .14 * a.Competition +
                (.6 * strain + .18 * g.Protest) * (1 - .68 * obstruction) + 4 * input.Contagion + 5 * risk, .14);
            var dissent = country.Politics?.Direction is { } d ? 29 * d.Polarization + 17 * d.Resistance +
                (election && d.FirstHundred(date) ? 45 * d.Distance * d.Pressure : 0) : 0;
            var protest = Move(g.Protest, .19 * (publicOrder?.Radicalization ?? 0) + dissent + strain * 1.27 + .42 * civic - 13 + 5 * input.Contagion, parameters.ProtestResponse);
            var mass = protest >= 51 && civic >= 36;
            var strike = country.PublicAffairs is { Unions.Length: > 0 } ? IndustrialRelations.General(country) :
                mass && Draw("general strike") < LabourAction.Probability(country, g, protest, civic, date);
            if (mass && g.MobilizedMonths == 0) Record("Organized demonstrations");
            if (strike && g.StrikeMonths == 0) Record("General strike");
            g = g with
            {
                Protest = protest,
                Organization = civic,
                StrikeMonths = strike ? g.StrikeMonths + 1 : 0,
                LastStrikeEnd = !strike && g.StrikeMonths > 0 ? date : g.LastStrikeEnd,
                MobilizedMonths = mass ? g.MobilizedMonths + 1 : 0,
                ArmyLoyalty = army,
                SecurityLoyalty = security,
                OfficerAmbition = ambition,
                Resilience = resilience
            };
        }

        private void Replace(string authority, string level, string reason, bool exile, bool transferred = false,
            bool firstMandate = false, CouncilAgreement? agreement = null, ElectionSettlement? restored = null)
        {
            var former = g.Authority;
            if (exile && !g.Suspended)
                g = g with
                {
                    FormerAuthority = former,
                    FormerLevel = g.Level,
                    ExileHost = input.Refuge,
                    Exile = PoliticalMonth.IncumbentId(country) ?? former
                };
            var junta = authority == Junta;
            var vacant = authority == Collapse;
            var interim = authority == Interim || authority == Occupation;
            var election = !junta && !vacant && !interim;
            var target = junta ? 12 : vacant ? 4 : interim ? 35 : level == Liberal ? 86 : level == Electoral ? 64 : level == Closed ? 16 : 39;
            // Lifting a ban takes effect in law immediately. A former
            // caretaker needs functioning agencies, access to the territory
            // and independent channels to make new rights effective.
            var implementation = firstMandate ? CharterDraft.Implementation(country, g) : 1;
            PoliticalAxes Change(PoliticalAxes a, double share) => a with
            {
                Competition = share == 1 ? target : Move(a.Competition, target, share),
                CivilLiberties = Move(a.CivilLiberties, target, .72 * share),
                ExecutiveChecks = Move(a.ExecutiveChecks, target, .75 * share),
                CivilianControl = junta ? 12 : vacant ? 4 : !election ? 38 :
                    Move(a.CivilianControl, Math.Max(55, a.CivilianControl), share)
            };
            Amend(a => Change(a, 1), firstMandate ? a => Change(a, implementation) : null);
            // Restoration of a civil administration is not itself a
            // multiparty election. A new democratic charter still needs
            // a confirmed competitive mandate under the new law.
            if (authority == Interim && g.Level == Closed) level = Closed;
            else if (firstMandate) level = Restricted;
            g = g with
            {
                Authority = authority,
                Level = level,
                Offset = firstMandate ? 0 : target - Index(Axes),
                Since = date,
                PriorYears = 0,
                NewConstitution = true,
                EmergencyMonths = 0,
                Emergency = null,
                Candidate = null,
                CandidateMonths = 0,
                Programme = null,
                PendingReform = null,
                Interrupted = null,
                ReformMonths = 0,
                Cooldown = MilitaryIntervention.AfterTransfer,
                PartyTerms = 0,
                GoverningParty = null,
                Presidency = null,
                Elections = null,
                Influence = null,
                Committee = null,
                College = null,
                Vetting = null,
                Registration = null,
                Indirect = null,
                Legislature = null,
                SecurityLoyalty = junta ? 69 : 48,
                ArmyLoyalty = junta ? 68 : 46,
                SuppressedParty = null,
                UnlimitedTerms = junta,
                ElectoralBias = junta ? 24 : 0,
                Petition = null,
                RivalControl = vacant ? g.RivalControl : g.Rival == null ? 0 : Math.Min(42, 100 - g.RivalControl),
                Recognition = exile || g.Exile != null ? 100 - g.Recognition : 0,
                TransitionTerm = null,
                Polling = null,
                CalmMonths = 0,
                NegotiationMonths = 0,
                Protest = g.Protest * .55,
                MobilizedMonths = 0,
                StrikeMonths = 0,
                LastStrikeEnd = null
            };
            decision = replaced = true;
            var life = country.Politics!;
            var term = country.GovernmentTerm + (transferred ? 0 : 1);
            result = country with
            {
                GovernmentTerm = term,
                GovernmentSupport = Clamp(40 + .18 * power.Legitimacy - (vacant ? 20 : 0)),
                NationalOffice = transferred ? country.NationalOffice : new(null, date, authority),
                ExecutiveCycle = null,
                ParliamentaryOffices = null,
                LegislativeWinner = null,
                NextElection = DateOnly.MaxValue,
                ElectionCycle = null,
                Assembly = country.Assembly is { Constituent: false } chamber ? chamber with
                {
                    Cabinet = [],
                    Pending = null,
                    Premier = null,
                    Nomination = null,
                    PresidentialResult = null,
                    Investiture = null,
                    EarlyVote = null,
                    Censure = null,
                    UpperInvestiture = null,
                    PriorCensure = false,
                    AppointedOn = null,
                    Formation = null,
                    Confidence = null,
                    ConfidenceLostOn = null,
                    Caretaker = true,
                    OutgoingSince = null,
                    Ballots = null
                } : null,
                Politics = life with
                {
                    Agreement = authority,
                    Term = term,
                    Ministers = [],
                    Direction = null,
                    PartiesDetail = PoliticalMonth.TerminateCabinet(life.PartiesDetail, date, term, authority),
                    PresidentialPact = null,
                    Power = power with
                    {
                        Leader = power.Leader with { Name = authority, Age = 50, Health = 80 },
                        CrisisMonths = 0,
                        Legitimacy = junta ? 36 : 52
                    }
                }
            };
            if (election && level != Closed) LaunchElections(firstMandate, restored);
            Record(reason, "regime_transition", agreement);
        }

        private void LaunchElections(bool firstMandate = false, ElectionSettlement? restored = null)
        {
            var rules = g.Charter;
            if (rules == null || rules.Executive is ExecutiveModel.Party or ExecutiveModel.Council or
                ExecutiveModel.Transitional or ExecutiveModel.Royal)
                rules = CharterDraft.Negotiate(country, g, Axes, g.Monarchy, false, Draw);
            var settlement = restored ?? CharterDraft.Elections(country, rules, Axes, Draw);
            g = g with
            {
                NewConstitution = true,
                SuppressedParty = null,
                System = rules.System,
                Form = rules.Form,
                Charter = rules,
                Elections = firstMandate ? settlement with { FoundingCharter = date } : settlement,
                Petition = null,
                TransitionTerm = null,
                Polling = null,
                Committee = null,
                College = null,
                Vetting = null,
                Registration = null,
                Presidency = null,
                Indirect = null,
                Legislature = null,
                PartyTerms = 0,
                GoverningParty = null
            };
            var months = country.Assembly is null or { Constituent: true } ? 6 : g.Protest >= 60 ? 4 : 3;
            result = result with
            {
                NextElection = date.AddMonths(months),
                ElectionCycle = new(date, settlement.TermYears),
                ExecutiveCycle = null,
                ParliamentaryOffices = null,
                Assembly = result.Assembly is { Constituent: false } chamber ? chamber with
                {
                    Cabinet = [],
                    Caretaker = true,
                    OutgoingSince = null,
                    Confidence = null,
                    Pending = null,
                    Premier = null,
                    Nomination = null,
                    PresidentialResult = null,
                    Investiture = null,
                    EarlyVote = null,
                    Censure = null,
                    UpperInvestiture = null,
                    PriorCensure = false,
                    AppointedOn = null,
                    Formation = null,
                    ConfidenceLostOn = null,
                    Provisional = false,
                    Ballots = null
                } : null
            };
        }

        private void CivilAuthority()
        {
            var war = input.Conflict;
            if (war?.TransferOn == date)
            {
                Replace(Interim, Restricted, "Interim administration", true, true);
                return;
            }
            if (war?.RestorationOn == date)
            {
                Restore(true);
                return;
            }
            if (war?.ResolvedOn == date && country.NationalOffice?.Affiliation == CivilTransition.Civilian)
            {
                g = g with { Authority = Civil, EmergencyMonths = 0, Since = date };
                LaunchElections();
                Record("Civil authority restored", "regime_transition");
                decision = true;
                return;
            }
            var control = input.Rebellion ? Math.Max(input.RebelProgress,
                Move(g.RivalControl, 25 + strain * .6 + Math.Min(12, input.Funding * 8), .28)) :
                Math.Max(0, g.RivalControl - (input.Invader != null ? 1 : 4));
            if (input.Rebellion && country.Exposure is { } support)
                control = Clamp(control + 25 * support.Withdrawal - 16 * support.ForeignShield);
            // Territorial reach limits national claims. Winning one local battle
            // cannot by itself depose the government of the whole country.
            var victory = input.RebelsWon;
            if (!input.Claims.IsDefaultOrEmpty || war is { ResolvedOn: null, Regions.Length: > 0 })
            {
                distribution = RegionalAuthority.Allocate(country, g, input, date);
                var presence = RegionalAuthority.Control(distribution, country.Politics!.Regions);
                var organized = input.Divided || input.Challenger == null ? presence :
                    RegionalAuthority.Control(distribution, country.Politics.Regions, input.Challenger);
                control = input.Rebellion ? Math.Clamp(control, organized, Math.Min(100, organized + 8)) : presence;
                victory &= organized >= 50;
            }
            var rival = control >= 20 ? (input.Rebellion ? input.Challenger : war?.Opposition) ?? g.Rival ??
                "Regional opposition" : null;
            var recognition = Move(g.Recognition, rival == null ? (g.ExileHost != null ? 38 : 0) : .72 * control +
                (input.Sponsor != null ? 18 : 0) + (100 - power.Legitimacy) * .17, .24);
            g = g with
            {
                Rival = rival,
                RivalControl = control,
                Recognition = recognition,
                SponsoredParty = input.Funding > 0 && !input.Rebellion ? input.Challenger : null,
                Sponsor = input.Funding > 0 || input.Occupied > 0 ? input.Sponsor ?? input.Invader : null
            };
            if (rival != null && country.Institutions!.Government?.Rival == null)
                Record("Rival administration formed");
            if (g.Cooldown > 0 && !victory && input.Occupied < .7) return;
            if (input.Occupied >= .45 && input.Invader != null && g.Authority != Occupation &&
                (input.Occupied >= .7 || power.Stability < 45 || input.Fighting))
            {
                Replace(Occupation, Closed, "Foreign occupation", true);
                return;
            }
            if (input.Divided && control >= 60 && power.Stability < 38 && g.Authority != Collapse)
            {
                Replace(Collapse, Closed, "Rival administrations", true);
                return;
            }
            if (!input.Divided && (victory || input.Rebellion && control >= 72 && (recognition >= 43 || power.Stability < 34)) &&
                (g.Authority != Interim || g.GoverningParty != input.Challenger))
            {
                if (g.Exile != null && input.Invader == null && g.FormerAuthority != null && g.Authority != Collapse &&
                    (input.Challenger == g.Exile || g.Rival == g.Exile))
                    Restore(false);
                else
                {
                    Replace(Interim, Restricted, "Insurgent victory", true);
                    g = g with { GoverningParty = input.Challenger, Rival = g.Exile };
                }
            }
            else if (g.Authority != Collapse && (input.Rebellion || input.Fighting) &&
                control + input.Occupied * 100 >= 42 && power.Stability < 31 &&
                (country.Society?.Administration ?? 50) < 40 && strain > 33)
                Replace(Collapse, Closed, "Central authority collapsed", true);
        }

        private void Restore(bool transferred)
        {
            var former = g.FormerAuthority ?? PoliticalMonth.Profile(def).Regime;
            var party = g.Exile;
            Replace(former, g.FormerLevel ?? def.Regime, "Government returned from exile", false, transferred);
            g = g with
            {
                Exile = null,
                ExileHost = null,
                FormerAuthority = null,
                FormerLevel = null,
                GoverningParty = party,
                RivalControl = 10,
                Rival = null
            };
        }

        private void Intervention()
        {
            if (MilitaryIntervention.Blocked(g, date) || g.Authority is Collapse or Occupation) return;
            var internalVictory = MilitaryIntervention.CoerciveSuccession(power.Contest) &&
                country.Politics!.History.Any(h => h.Date == date && h.Kind == "Succession");
            var priorRisk = MilitaryIntervention.Networks(g.InterventionAttempts, date);
            var internalSecurity = internalVictory && power.Contest?.Winner == "Security services";
            if (!input.Army || internalSecurity)
            {
                if (g.Suspended || country.Safety is not { PoliceFte: >= 1 } police) return;
                var risk = SecurityIntervention.Attempt(g, input, police.PoliceFte, strain, priorRisk, parameters.CoupRisk);
                if (!internalSecurity && (risk <= 0 || Draw("putsch") >= risk)) return;
                var defeated = !internalSecurity && Draw("security headquarters") >=
                    SecurityIntervention.Success(g, input, strain, parameters.CoupSuccess);
                g = g with { InterventionAttempts = MilitaryIntervention.Include(g.InterventionAttempts, date, InterventionOrigin.Security) };
                if (defeated)
                {
                    g = g with { Cooldown = MilitaryIntervention.AfterDefeat, SecurityLoyalty = Clamp(g.SecurityLoyalty + 12) };
                    Shift(-2, -3, -2);
                    Record(SecurityIntervention.Defeat, "failed_coup");
                    return;
                }
                // A caretaker takes office. No units are created and no
                // officers' council is manufactured in an unarmed state.
                Replace(Interim, Restricted, SecurityIntervention.Takeover, true);
                g = g with { LastCoup = date };
                return;
            }
            var capture = country.Politics?.Direction is { } direction ? direction.Pressure * direction.Capture : 0;
            var chance = MilitaryIntervention.Attempt(g, input, date, strain, priorRisk, capture, parameters.CoupRisk);
            var attempt = internalVictory ? InterventionOrigin.Command :
                chance.Total > 0 ? chance.Select(Draw("putsch")) : null;
            if (attempt is not { } origin) return;
            var dissidents = origin == InterventionOrigin.Dissidents;
            var cohesion = power.Blocs.FirstOrDefault(b => b.Name == "Senior officers")?.Cohesion ?? 50;
            var access = MilitaryIntervention.Access(def, input, date);
            var success = MilitaryIntervention.Success(g, input, strain, parameters.CoupSuccess, cohesion, access, dissidents);
            g = g with
            {
                Cooldown = MilitaryIntervention.AfterDefeat,
                InterventionAttempts = MilitaryIntervention.Include(g.InterventionAttempts, date, origin)
            };
            if (!internalVictory && Draw("garrison") >= success)
            {
                // Suppression strengthens the winning command. Defeating
                // a smaller faction need not remove senior commanders.
                g = g with
                {
                    ArmyLoyalty = Clamp(g.ArmyLoyalty + (dissidents ? 6 : 12)),
                    OfficerAmbition = Clamp(g.OfficerAmbition - (dissidents ? 3 : 10))
                };
                Shift(-2, -3, -2, 4);
                Record("Coup attempt defeated", "failed_coup");
                return;
            }
            var interrupted = CharterReturn.Suspend(def, country, g, date);
            var repeat = g.Military;
            Replace(Junta, Closed, repeat ? "Rival officers seized power" : "Military coup", true);
            g = g with { LastCoup = date, Interrupted = interrupted };
        }

        private void Streets()
        {
            if (g.Cooldown > 0 || g.Authority is Occupation or Collapse or Interim) return;
            var national = g.MobilizedMonths >= 3;
            var early = g.MobilizedMonths > 0 && (Orders?.UnrestOnce != null || g.Protest >= 75);
            if (!national && !early && (input.Districts.IsDefaultOrEmpty ||
                !input.Districts.Any(r => r.Acute) || publicOrder?.Last?.On > date.AddMonths(-3))) return;
            if (RespondToUnrest(!national && !early) || !national) return;
            var defection = input.Army && g.ArmyLoyalty < 46 && Draw("defection") < (60 - g.ArmyLoyalty) / 530;
            if (defection)
            {
                g = g with { SecurityLoyalty = Clamp(g.SecurityLoyalty - 20), RivalControl = Clamp(g.RivalControl + 12) };
                Record("Military defections");
            }
            if (g.Democracy && g.Resilience > 58 && !defection && result.ElectionCycle != null)
            {
                if (g.StrikeMonths >= 2 &&
                    LegislativeConsent.MayDissolve(result, date, result.Assembly?.ConfidenceLostOn != null) &&
                    CallElection(3))
                    Record("Early elections after protests");
                return;
            }
            var pressure = (.28 * (publicOrder?.Radicalization ?? 0) + g.Protest + g.Organization + 8 * Math.Min(3, g.StrikeMonths) -
                g.SecurityLoyalty - .62 * g.ArmyLoyalty - .48 * g.Resilience) / 1200;
            if (!defection && Draw("resignation") >= Math.Clamp(pressure, 0, .7)) return;
            var flight = defection || g.SecurityLoyalty < 34;
            Replace(Interim, Restricted, flight ? "Government fled" : "Government resigned", flight);
            g = g with { LastRevolt = date, GoverningParty = input.Challenger };
            Record("Revolutionary government formed", "revolution");
        }

        private bool SecureAccess => input.Occupied < .1 && !input.Fighting && !input.Divided &&
            !input.Rebellion && g.RivalControl < 35;
        private bool Quiet => SecureAccess && g.Protest < 50;

        private void LocalMandate()
        {
            // An appointed advisory council cannot ratify a settlement on
            // behalf of the electorate. A local convention still has to meet.
            g = g with { CalmMonths = Quiet ? g.CalmMonths + 1 : 0 };
            if (g.CalmMonths < 6 || g.Cooldown > 0 || institutions.Transition != null ||
                country.Society is not { Administration: >= 25 } civil || CharterDraft.Delegates(country.Politics!) == 0)
                return;
            var chance = .10 + .001 * (civil.Administration + power.Legitimacy);
            if (Draw("local delegation") >= chance) return;
            Replace(Interim, Restricted, "Local self-government negotiations opened", false);
            g = g with { Cooldown = 6, Charter = g.Charter! with { DelegationMandate = false } };
            result = result with { Assembly = null };
        }

        private void RebuildAdministration()
        {
            if (g.CalmMonths < 6 || g.Cooldown > 0 || g.StrikeMonths > 0 ||
                country.Society is not { Administration: >= CivilSettlement.Capacity } civil) return;
            for (var i = g.History.Length - 1; i >= 0; i--)
            {
                var prior = g.History[i];
                if (prior.Date < g.Since || date.DayNumber - prior.Date.DayNumber >= 90) break;
                if (prior.CouncilVote != null) return;
            }
            if (Draw("regional conference") >= .04 + .0015 * (civil.Administration + g.Organization)) return;
            if (distribution.IsDefault) distribution = RegionalAuthority.Allocate(country, g, input, date);
            var agreement = RegionalAuthority.Reassemble(country, g, distribution, Draw);
            if (agreement == null) return;
            if (agreement.Passed)
                Replace(Interim, Restricted, "Central administration restored", false, agreement: agreement);
            else Record("Regional councils withheld consent", "civil_authority", agreement);
        }

        private void Transition()
        {
            var contested = input.Conflict is { TransferOn: not null, ResolvedOn: null, RestorationOn: null } &&
                g.EmergencyMonths < 36;
            // Deliberation does not require the streets to be empty. It does
            // require sustained access, an organized constituency and a
            // working administration. Armed conflict breaks that continuity.
            var access = g.Authority == Interim && !contested && SecureAccess &&
                (g.Protest < 50 || g.Organization >= 36) &&
                (country.Society?.Administration ?? 50) >= CivilSettlement.Capacity;
            g = g with
            {
                CalmMonths = Quiet && !contested ? g.CalmMonths + 1 : 0,
                NegotiationMonths = access ? Math.Min(CivilSettlement.AccessMonths, g.NegotiationMonths + 1) : 0
            };
            if (g.Polling != null || g.Authority == Interim && g.EmergencyMonths >= 12) PollingAccess();
            if (g.Authority == Collapse)
            {
                RebuildAdministration();
                return;
            }
            if (g.Authority == Occupation)
            {
                if (input.Occupied > .15 || input.Fighting) return;
                if (g.Exile != null && Draw("restoration") < .15 + g.Recognition / 200)
                    Restore(false);
                else Replace(Interim, Restricted, "Occupation ended", false);
                return;
            }
            if (contested) return;
            if (g.Authority == Junta)
            {
                // Civilian pressure shortens military rule. A divided officer corps
                // can instead displace the council, restarting the transition.
                MilitaryWithdrawal();
                return;
            }
            var stage = CivilSettlement.Stage(country, g);
            if (stage is ProvisionalStage.Waiting or ProvisionalStage.Mandate or ProvisionalStage.Protests or
                ProvisionalStage.Insecure or ProvisionalStage.Capacity or ProvisionalStage.Strike) return;
            var mediation = stage == ProvisionalStage.Negotiating;
            var chance = CivilSettlement.ProposalChance(g,
                mediation ? .03 + .0008 * g.Organization + .0006 * power.Legitimacy : .20);
            if (country.Assembly is null or { Constituent: true })
            {
                // In the absence of a parliament, negotiate a conference first.
                // Do not import a later assembly from the historical calendar.
                if (country.Assembly == null)
                {
                    if (Draw("convention") >= chance) return;
                    var size = CharterDraft.Delegates(country.Politics!);
                    if (size == 0) return;
                    result = result with
                    {
                        Assembly = new(date, ImmutableDictionary<string, int>.Empty.Add("delegates", size),
                            Chamber: "Constituent assembly")
                        { Constituent = true }
                    };
                    Record("Constituent assembly convened", "legislature_convened");
                    return;
                }
                // A first draft takes three months. Renewed fighting interrupts
                // the vote. After a rejection the blocs must agree to try again.
                var opening = country.Assembly.Election;
                if (opening > date.AddMonths(-3) ||
                    (mediation || g.LastConvention >= opening) && Draw("convention") >= chance) return;
            }
            else if (Draw("convention") >= chance) return;
            Convention();
        }

        private double CharterSupport()
        {
            var mediated = g.Suspended && g.CalmMonths < 4;
            var support = .40 * power.ReformPressure + .24 * g.Organization + .22 * g.Resilience +
                .14 * country.GovernmentSupport + 28 * (Draw("charter support") - .5) + (g.Suspended ? 19 + Math.Min(8, g.EmergencyMonths / 4) : 0);
            // Demands for a new settlement need not imply agreement with
            // the text. An organized protest cannot ratify it for the voters.
            if (mediated) support -= .18 * Math.Max(0, g.Protest - 50);
            return support;
        }

        private void Convention(double organized = 0)
        {
            var a = Axes;
            var royal = g.Monarchy;
            var current = g.Charter?.Structure ?? StateStructure.Unitary;
            var target = CharterRatification.Proposal(current, country.Politics!, a.Decentralization);
            var civic = Franchise(g.Charter);
            var mediated = g.Suspended && g.CalmMonths < 4;
            var referendum = mediated || CharterRatification.RequiresElectorate(country) ||
                CharterRatification.RequiresVote(civic, current, target) ||
                a.DirectParticipation > 45 || Draw("ratification") < .45;
            // Sponsors can organize the campaign, not cast the vote.
            // Count only capacity beyond the existing civic networks.
            var support = CharterSupport() + .24 * Math.Max(0, 100 * organized - g.Organization);
            g = g with { LastConvention = date, Cooldown = g.Suspended ? 6 : 12 };
            if (country.Assembly is { Constituent: true } delegates && PoliticalBallots.Occupied(delegates) > 0)
                support += Math.Clamp((power.Legitimacy - 45) * .12, -4, 5);
            var ratification = CharterRatification.Count(country, current, target, civic, referendum, support, date, Draw);
            g = g with { LastRatification = ratification };
            if (!ratification.Passed)
            {
                Record("Draft constitution rejected");
                return;
            }
            var religious = a.Secularity < 25 && a.CivilLiberties < 42 &&
                Draw("clerical") < .22 && !royal;
            var abolish = royal && (g.LastRevolt != null || power.Legitimacy < 38 || Draw("crown") < .18);
            // Restoration requires a separate public mandate. A constitutional
            // convention alone cannot install a claimant or rejoin a personal union.
            var restoration = false;
            if (!royal && !religious && referendum && g.Restoration is { } memory &&
                CrownCalendar.Propose(memory, date, Draw("restoration proposal")))
            {
                restoration = CrownCalendar.Ratify(memory, power.Legitimacy, g.Organization, Draw("restoration vote"));
                g = g with { Restoration = memory with { LastBallot = date } };
                if (!restoration) Record("Royal restoration rejected", "constitutional_change");
            }
            var rules = CharterDraft.Negotiate(country, g, a, royal && !abolish || restoration, religious, Draw)
                with
            { Structure = target };
            if (civic != null && target != current)
                rules = rules with
                {
                    Civic = civic with
                    {
                        DoubleMajority = civic.DoubleMajority || CharterRatification.Federal(target)
                    }
                };
            if (restoration)
            {
                var law = g.Restoration!.Law;
                rules = rules with
                {
                    Head = law == SuccessionLaw.Elective ? HeadSelection.RoyalElection : HeadSelection.Hereditary,
                    Crown = new(law, 32 + (int)(Draw("restored court") * 34), Acceded: date)
                };
            }
            var democratic = !religious && ((ratification.Support ?? support) >= 54 || g.Democracy || royal || restoration);
            ApplyTerritory(current, rules);
            g = g with { Form = rules.Form, System = rules.System, Charter = rules };
            Replace(religious ? "Theocracy" : rules.Crown != null ? "Constitutional monarchy" : Civil,
                religious ? Closed : g.Level == Liberal ? Liberal : democratic ? Electoral : Restricted,
                "Constitution adopted", false, firstMandate: democratic && !g.Democracy);
            g = g with { Exile = null, ExileHost = null, FormerLevel = null, FormerAuthority = null, LastConvention = date };
            Record(referendum ? "Constitutional referendum passed" : "Constituent assembly ratified charter",
                "constitutional_change");
            if (abolish) Record("Monarchy abolished", "constitutional_change");
            if (restoration) Record("Monarchy restored by referendum", "constitutional_change");
        }

        private void Institutions()
        {
            if (institutions.Transition != null || g.Cooldown > 0 || country.DeploymentMandate != null) return;
            if (g.Military && Draw("civilian talks") < .006 + power.ReformPressure * .00012)
            {
                Replace(Interim, Restricted, "Negotiated civilian transition", false);
                return;
            }
            if (g.Programme == null)
            {
                var royal = g.Monarchy && g.Form != "Elective monarchy";
                if (g.LastConvention == null || g.LastConvention < date.AddYears(-6))
                {
                    var ordinary = power.CrisisMonths >= 4 || royal && !g.Democracy ||
                        power.ReformPressure > 55 && (!g.Democracy || g.MobilizedMonths >= 3);
                    var initiative = SecureAccess && g.Level == Closed ?
                        InstitutionalPressure.CharterInitiative(country, g, power, date) : 0;
                    var chance = (ordinary ? royal ? .0025 : .00065 : 0) +
                        parameters.ReformRisk * .022 * initiative;
                    if (chance > 0 && Draw("convention") < chance)
                    {
                        Convention(initiative);
                        return;
                    }
                }
                // Recently changed, competitive systems are most exposed to counter-reforms.
                var contested = RegimeContinuity.Contested(g, date);
                var openingRate = g.Level switch
                {
                    Closed => .0013,
                    Restricted => .0048 * contested,
                    Electoral => .00125,
                    _ => 0
                };
                var open = parameters.ReformRisk * openingRate *
                    (.32 + power.ReformPressure / 60 + g.Protest / 55 + .35 * input.Contagion);
                var incumbent = PoliticalMonth.IncumbentId(country);
                var leader = country.Politics!.Parties.FirstOrDefault(p => p.Id == incumbent);
                var dominance = leader?.Support ?? 0;
                // An established liberal system has more independent checks
                // to lose. Even a consolidation that weakens some of them
                // need not end elections. Closing the last channels of
                // competition is less common than weakening oversight.
                var erosionRate = g.Level switch
                {
                    Restricted => .002,
                    Electoral => .0057 * contested,
                    Liberal => .0062,
                    _ => 0
                };
                var erosion = parameters.ReformRisk * erosionRate *
                    Math.Clamp((102 - g.Resilience) / 55, .05, 1.6) *
                    (.5 + dominance / 80 + strain / 65 + Math.Max(0, 50 - (leader?.Program.Liberties ?? 50)) / 65);
                var climate = InstitutionalPressure.Assess(country, g, power, leader, date, contested, strain);
                open *= climate.Opening;
                erosion *= climate.Consolidation;
                if (country.Politics.Direction is { } agenda)
                {
                    erosion = agenda.Veto || agenda.Recovery > .05 ? 0 : erosion + .023 * agenda.Pressure;
                    open = open * (1 - agenda.Pressure) + .02 * agenda.Recovery;
                }
                // An opening needs either a governing constituency or sustained public pressure.
                // Keep negotiated restorations and mobilized opposition viable even under a hostile cabinet.
                var support = country.Politics.Direction is { } cabinet
                    ? Math.Clamp((cabinet.Intent.Democracy - .45) * 3, 0, 1) * cabinet.Power : 0;
                var mobilization = Math.Clamp((g.Protest + .5 * power.ReformPressure - 35) / 42, 0, 1);
                if (!(country.Politics.Direction?.Recovery > .05))
                    open *= .48 + .52 * Math.Max(support, mobilization);
                if (g.Committee is { } committee)
                {
                    open *= Math.Clamp(1 + .65 * committee.Agenda - .0025 * committee.Concentration, .28, 1.65);
                    erosion *= Math.Clamp(1 - .45 * committee.Agenda, .55, 1.45);
                }
                // A new majority can restore courts and freedoms even
                // where candidates already have full access to the ballot.
                var renewal = InstitutionalPressure.ReformMandate(country, g, date);
                open += parameters.ReformRisk * .032 * renewal;
                erosion *= 1 - .75 * renewal;
                if (openingRate == 0 ||
                    Axes is { Competition: >= 95, CivilLiberties: >= 95, ExecutiveChecks: >= 95 }) open = 0;
                if (erosionRate == 0) erosion = 0;
                var roll = Draw("constitutional programme");
                if (roll < open)
                {
                    g = g with { Programme = "Political opening", PendingReform = null, ReformMonths = 0 };
                    Record("Political opening");
                }
                else if (roll < open + erosion)
                {
                    g = g with { Programme = "Executive consolidation", PendingReform = null, ReformMonths = 0 };
                    Record("Executive consolidation");
                }
                else return;
            }
            var month = g.ReformMonths + 1;
            var opening = g.Programme == "Political opening";
            // An administrative interruption stops the remaining steps.
            // A successful institutional veto can also annul enacted clauses.
            var resistance = (opening ? g.OfficerAmbition : g.Resilience) / 3700;
            var challenge = month >= 5 ? Draw("reform veto") : 1;
            var successor = ReformReview.Repudiated(country, g);
            if (successor || challenge < .008 + resistance)
            {
                HaltReform(repeal: successor || challenge < resistance);
                return;
            }
            var prior = g;
            var before = institutions;
            if (opening)
            {
                Shift(1.16, 1, 1.1, .6);
                g = ElectoralSafeguards.SetBias(g, g.ElectoralBias - 1.5) with
                {
                    UnlimitedTerms = month < 10 && g.UnlimitedTerms,
                    SuppressedParty = null
                };
                if (month == 12 && !g.Democracy && (power.ReformPressure > 45 || g.Protest > 25) &&
                    Draw("negotiated exit") < .35)
                {
                    Replace(Interim, Restricted, "Negotiated transfer to opposition", false);
                    g = g with { GoverningParty = input.Challenger };
                    return;
                }
            }
            else
            {
                var scale = country.Politics?.Direction is { Pressure: > 0 }
                    ? Math.Clamp(1.25 - .009 * g.Resilience, .48, 1) : 1;
                Shift(-1.04 * scale, -1.1 * scale, -1.35 * scale, -.36 * scale);
                if (month == 3) Record("Judicial independence weakened");
                if (month == 6) Record("Media restrictions");
                if (month >= 6) g = ElectoralSafeguards.SetBias(g, g.ElectoralBias + parameters.ElectionBias * scale);
                if (month == 10 && g.System == Presidential && Axes.ExecutiveChecks < 55 && !g.UnlimitedTerms)
                {
                    g = g with { UnlimitedTerms = true };
                    Record("Presidential term limits lifted");
                }
                if (month == 13 && Axes.CivilLiberties < 48 && g.SuppressedParty == null &&
                    country.Politics!.Parties.Count(p => p.Admitted) >= 3)
                {
                    var opponent = country.Politics.Parties.Where(p => p.Admitted &&
                        p.Id != PoliticalMonth.IncumbentId(country) && country.Assembly?.Cabinet?.Contains(p.Id) != true)
                        .MaxBy(p => p.Support);
                    if (opponent != null)
                    {
                        g = g with { SuppressedParty = opponent.Id };
                        Record("Opposition party banned");
                    }
                }
            }
            var package = ReformReview.Accumulate(country, prior, g, before, institutions);
            if (month < 19)
            {
                g = g with { ReformMonths = month, PendingReform = package };
                return;
            }
            var appeal = ReformReview.Appeal(result, g, Axes, package, date);
            g = g with { Programme = null, ReformMonths = 0, PendingReform = appeal, Cooldown = 18 };
            if (appeal != null) Record("Constitutional restrictions challenged");
        }
    }
}
