using WorldSim.Core;
using WorldSim.Data;

namespace WorldSim.Server;

internal static class HistoricalViews
{
    // The ledger and archived events carry the same legislative citations.
    // Present the annual appropriation without the research notes.
    internal static string BudgetReason(string reason)
    {
        const string estimate = "an estimated military component of ";
        const string approved = ", approved ";
        var estimated = reason.StartsWith("Act ", StringComparison.Ordinal);
        if (!estimated && !reason.Contains(". Annex ", StringComparison.Ordinal)) return reason;
        var marker = estimated ? estimate : approved;
        var start = reason.IndexOf(marker, StringComparison.Ordinal);
        if (start < 0) return reason;
        start += marker.Length;
        const string unit = " million";
        var end = reason.IndexOf(unit, start, StringComparison.Ordinal);
        if (end <= start) return reason;
        var amount = reason[start..(end + unit.Length)];
        return estimated ? $"Estimated annual military spending of {amount}." : $"Annual defense budget of {amount}.";
    }

    // The intervention itself has a receipt. Later national observations are
    // context, not a counterfactual estimate of the effect of one purchase.
    internal static IEnumerable<CountryObservation> OutcomeSeries(IReadOnlyList<CountryObservation> series, DateOnly day)
    {
        var baseline = series.LastOrDefault(x => x.Published <= day);
        if (baseline != null) yield return baseline;
        var after = series.Where(x => x.Published > day).ToArray();
        if (after.Length == 0) yield break;
        foreach (var row in after)
        {
            var elapsed = (row.Published.Year - day.Year) * 12 + row.Published.Month - day.Month;
            if (row == after[0] || row == after[^1] || elapsed is 3 or 6 || elapsed % 12 == 0)
                yield return row;
        }
    }

    public static object? Find(Scenario scenario, WorldState world, string territoryId)
    {
        if (scenario.History is not { } history) return null;

        if (world.Constitution?.Federations.FirstOrDefault(x => x.Id == territoryId) is { } union)
            return new
            {
                Identity = new { Status = "Federation", Administration = (string?)null, FlagStatus = "National flag" },
                Communities = CommunityViews.Federal(world, union),
                Religion = Beliefs.Distribution(FaithViews.Federal(world, union))
            };
        var country = scenario.Countries.FirstOrDefault(candidate => candidate.Id == territoryId ||
            candidate.Regions.Any(region => region.Id == territoryId));
        var successor = world.Constitution?.States.FirstOrDefault(s => s.Id == country?.Id);
        var newNation = successor != null && successor.Id == territoryId;
        // A successor's code may also name an unrelated geographic feature in
        // the opening atlas (e.g. BRT). Retain historical data for its regions only.
        var status = world.Constitution?.Order?.Status(territoryId);
        var mandate = world.Countries.FirstOrDefault(c => c.Id == territoryId)?.Mandate;
        var identity = status != null && (mandate == null || status.Lost)
            ? new TerritoryIdentity(status.Status, null, null, status.Flag, "National flag", "simulation")
            : newNation
            ? new TerritoryIdentity("Independent state", null, null, successor!.Flag, "Simulated national flag", "simulation")
            : history.Territories.GetValueOrDefault(territoryId);
        if (identity == null) return null;
        var terrain = newNation ? null : history.Terrain.GetValueOrDefault(territoryId);
        var physical = history.PhysicalAtlas?.Regions.GetValueOrDefault(territoryId);
        object identityView = new
        {
            Status = mandate?.Kind == "Autonomy" ? "Autonomy" : identity.Status,
            Administration = newNation ? null : successor?.Name ?? mandate?.Civil ?? identity.Administration,
            FlagStatus = identity.FlagStatusAt(world.Date)
        };
        var openingAdministration = newNation || status != null || mandate?.Kind == "Autonomy" ? null : Administration(history.OpeningAdministration, territoryId, world.Date);
        if (country is null) return new { identity = identityView, OpeningAdministration = openingAdministration };

        var governmentId = country.Id;
        // A split keeps the monetary area, without inheriting the predecessor's
        // international commitments or national demographic profile.
        string MonetarySource(CountryDefinition member)
        {
            var id = member.Id;
            while (world.Constitution?.States.FirstOrDefault(s => s.Id == id) is { } split) id = split.Parent;
            return id;
        }
        var source = MonetarySource(country);
        var openingCurrency = history.Currencies[source];
        var datedConversion = EuropeanUnion.Conversion(history, world, source);
        var monetaryChanges = (history.MonetaryCalendar?.Countries.GetValueOrDefault(source) ?? [])
            .Where(change => change.On <= scenario.Start).ToArray();
        var simulatedCash = datedConversion?.Anchor == "EUR";
        var activeCurrency = world.Currencies.Single(currency => currency.Id == country.CurrencyId);
        // Currency boards apply to autonomous regions. Independent successors
        // use the monetary area assigned by the constitutional settlement.
        var local = governmentId == "CHN" ? EconomicHistory.Local(territoryId) : null;
        if (local != null)
        {
            var hongKong = local.Code == "HKD";
            var name = hongKong ? "Hong Kong dollar" : "Macanese pataca";
            var bank = hongKong ? "Hong Kong Monetary Authority" : "Monetary Authority of Macao";
            openingCurrency = new(local.Code, name, name, bank, "Currency board", openingCurrency.Quality,
                openingCurrency.Source, local.Code, local.UnitsPerDollar, [local.Code], MinorUnits: 2,
                Peg: hongKong ? new("USD", 7.8) : new("HKD", 1.03));
        }
        var managed = local == null && scenario.Mandate(activeCurrency.Id)?.ManagedShare != null;
        var issuer = IslandEconomy.Issuer(country.CurrencyId);
        // Keep the reporting denomination and circulating notes distinct
        // from the monetary authority and the membership of its currency area.
        var rateIssuer = ScenarioIndex.For(scenario).Currencies.GetValueOrDefault(country.CurrencyId)?.PolicyRateIssuer;
        var monetaryArea = rateIssuer ?? datedConversion?.Anchor ?? country.CurrencyId;
        var memberCountries = scenario.Countries.Where(candidate =>
            (IslandEconomy.Issuer(candidate.CurrencyId) ?? candidate.CurrencyId) == monetaryArea ||
            EuropeanUnion.Conversion(history, world, MonetarySource(candidate))?.Anchor == monetaryArea);
        var authority = datedConversion is null && rateIssuer is null ? openingCurrency.Authority :
            history.Currencies[MonetarySource(memberCountries.First(member => member.CurrencyId == monetaryArea))].Authority;
        var nationalFaith = territoryId == governmentId ? world.Countries.FirstOrDefault(c => c.Id == governmentId)?.Faith : null;
        var districtFaith = territoryId == governmentId ? null : world.Regions.FirstOrDefault(r => r.Id == territoryId)?.Faith;
        var religion = nationalFaith?.Shares ?? districtFaith?.Shares;
        var policy = history.NuclearPolicies.GetValueOrDefault(governmentId);
        var posture = world.Security?.NuclearAffairs?.Countries.GetValueOrDefault(governmentId);
        var commitments = posture?.Treaties;
        string? Status(string id) => commitments?.FirstOrDefault(item => item.Id == id)?.Status;
        var ctbt = history.Ctbt?.Parties.GetValueOrDefault(governmentId);
        var memberships = (world.Security?.Memberships ?? []).Where(item => item.EffectiveOn <= world.Date)
            .GroupBy(item => item.BodyId).ToDictionary(group => group.Key,
                group => group.GroupBy(item => item.CountryId).ToDictionary(country => country.Key, country => country.Last()));
        var datedRosters = (scenario.Security?.VotingBodies ?? []).Where(body => body.UseHistoricalMembership)
            .Select(body => OrganizationPolicy.OpeningSeats(scenario, body))
            .ToDictionary(body => body.Id);
        return new
        {
            Identity = identityView,
            OpeningAdministration = openingAdministration,
            Terrain = terrain is null ? NationalTerrain(history, country) : new
            {
                terrain.MeanElevation,
                terrain.HighlandShare,
                terrain.RuggedShare,
                terrain.TransportAccess,
                terrain.SurfaceCapacity,
                Climate = physical?.Climate?.Shares,
                LandCover = physical?.LandCover?.Shares ?? terrain.LandCover
            },
            Currency = new
            {
                Id = local?.Code ?? issuer ?? activeCurrency.Id,
                DisplayUnit = CurrencyScale.On(local?.Code ?? issuer ?? activeCurrency.Id, world.Date),
                PolicyRate = local == null ? activeCurrency.PolicyRate : world.Currencies.Single(c => c.Id == "USD").PolicyRate,
                UnitsPerDollar = local?.UnitsPerDollar ?? activeCurrency.UnitsPerDollar,
                ActiveName = issuer == null ? openingCurrency.ActiveName : openingCurrency.HistoricalName,
                Authority = authority,
                HistoricalAuthority = openingCurrency.HistoricalAuthority?.Name,
                OpeningCashIssuer = openingCurrency.OpeningCashIssuer?.Name,
                Regime = managed ? "Managed float" : datedConversion is not null || rateIssuer != null ? "Shared monetary policy" : openingCurrency.Regime,
                HistoricalRegime = !managed && datedConversion is null ? openingCurrency.HistoricalRegime : null,
                openingCurrency.HistoricalCode,
                openingCurrency.HistoricalName,
                Cash = simulatedCash ? ["EUR"] : monetaryChanges.LastOrDefault(change => change.Cash is not null)?.Cash ?? openingCurrency.Cash,
                OfficialCurrency = issuer ?? datedConversion?.Anchor ?? monetaryChanges.LastOrDefault(change => change.OfficialCurrency is not null)?.OfficialCurrency,
                PaymentsAuthority = monetaryChanges.LastOrDefault(change => change.PaymentsAuthority is not null)?.PaymentsAuthority,
                openingCurrency.Deviation,
                openingCurrency.MinorUnits,
                Peg = managed ? null : datedConversion ?? openingCurrency.Peg,
                Members = local == null ? memberCountries.Select(candidate => candidate.Name).Order(StringComparer.Ordinal) : Enumerable.Empty<string>()
            },
            Religion = religion.HasValue ? Beliefs.Distribution(religion.Value) :
                territoryId == governmentId ? history.Religions.GetValueOrDefault(governmentId)?.Shares : null,
            Communities = CommunityViews.Profile(world, territoryId),
            Faith = FaithViews.Summary(nationalFaith, districtFaith, territoryId),
            NuclearPolicy = policy == null ? null : new
            {
                policy.PublicStatus,
                OpeningPledge = policy.NoFirstUse is { } pledge && pledge.On <= world.Date &&
                    history.Sources.TryGetValue(pledge.Source, out var publication) &&
                    Uri.TryCreate(publication.Url, UriKind.Absolute, out var link) && link.Scheme == Uri.UriSchemeHttps
                    ? new { pledge.On, publication.Name, publication.Url } : null,
                Doctrine = posture?.Doctrine is { } doctrine && doctrine.Since <= world.Date ? new
                {
                    doctrine.Posture,
                    doctrine.Since,
                    doctrine.PledgeOn,
                    doctrine.BreachOn,
                    doctrine.ReviewStarted,
                    doctrine.Credibility,
                    doctrine.Statement
                } : null,
                NptStatus = Status("npt") ?? policy.NptStatus,
                policy.Confidence,
                SimulatedChanges = commitments?.Where(item => item.ChangedOn is not null)
                    .ToDictionary(item => item.Id, item => item.ChangedOn),
                CtbtStatus = history.Ctbt is null ? null : Status("ctbt") ?? ctbt?.Status ?? "No deposit recorded",
                RegionalTreaties = history.NuclearFreeZones?.Zones.Where(zone => zone.Parties.ContainsKey(governmentId))
                    .Select(zone => new { zone.Id, zone.Name, Status = Status(zone.Id) ?? zone.Parties[governmentId].Status })
            },
            Organizations = history.Organizations.SelectMany(Organization),
            Europe = territoryId == governmentId ? Europe() : null,
            Assurances = DefensePact.Current(history, world.Security).Where(assurance => assurance.Providers.Contains(governmentId) ||
                    assurance.Recipients.Contains(governmentId))
                .Select(assurance => new
                {
                    assurance.Name,
                    assurance.Kind,
                    assurance.Since,
                    Provider = assurance.Providers.Contains(governmentId),
                    Recipient = assurance.Recipients.Contains(governmentId)
                })
        };

        object? Europe()
        {
            if (world.Europe is not { } eu || !eu.Countries.TryGetValue(governmentId, out var participant)) return null;
            var members = eu.Countries.Where(p => p.Value.Member).Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
            var observations = world.Countries.Where(c => members.Contains(c.Id)).Select(c => c.Development?.Observation).ToArray();
            var complete = observations.Length > 0 && observations.All(o => o != null);
            var funds = eu.Settlement?.Accounts.GetValueOrDefault(governmentId);
            return new
            {
                participant.Stage,
                participant.Since,
                participant.Member,
                participant.SingleMarket,
                participant.Schengen,
                participant.Euro,
                participant.EuroSince,
                participant.Alignment,
                participant.Support,
                participant.CouncilVotes,
                participant.ParliamentSeats,
                participant.Decision,
                Customs = participant.Member ? "EU customs union" : eu.Dissolved != null ? null :
                    participant.ExitAgreement ? "EU trade agreement" : participant.Stage == EuropeanStage.Former ? null :
                    participant.EeaPartner ? "European Economic Area" :
                    history.Europe?.CustomsPartners.Contains(governmentId) == true ? "Industrial customs union" :
                    history.Europe?.EuropeAgreements.Contains(governmentId) == true ? "Europe Agreement" : null,
                Members = members.Order(StringComparer.Ordinal),
                eu.Cohesion,
                eu.Dissolved,
                Population = complete ? observations.Sum(o => o!.Population) : (long?)null,
                MonthlyOutputUsd = complete ? observations.Sum(o => o!.NominalOutputUsd) : (double?)null,
                CouncilTotal = eu.Countries.Values.Sum(p => p.CouncilVotes),
                ParliamentTotal = eu.Countries.Values.Sum(p => p.ParliamentSeats),
                eu.ParliamentElected,
                eu.TradeVote,
                Funds = funds,
                Month = eu.Settlement?.Month,
                TotalPaid = eu.Settlement?.Paid
            };
        }

        object? Settlement(string body)
        {
            var state = world.Countries.FirstOrDefault(c => c.Id == governmentId);
            if (state?.EconomyReport is not { } economy || world.Organizations == null) return null;
            var sent = state.Progress?.Finance.Programs.Where(p => p.Organization == body).ToArray() ?? [];
            var received = world.Countries.SelectMany(c => c.Progress?.Finance.Programs ?? [])
                .Where(p => p.Organization == body && p.Recipient == governmentId).ToArray();
            var oil = body == "OPEC" ? world.Power?.Countries.GetValueOrDefault(governmentId) : null;
            var fund = body == "IMF" ? economy.Treasury : null;
            if (sent.Length + received.Length == 0 && oil == null && fund == null && body != "ASEAN") return null;
            return new
            {
                economy.Month,
                GrantsPaid = sent.Sum(p => p.GrantUsd),
                GrantsReceived = received.Sum(p => p.GrantUsd),
                Lent = sent.Sum(p => p.DisbursedUsd),
                Receivable = sent.Sum(p => p.OutstandingUsd),
                Borrowed = received.Sum(p => p.DisbursedUsd),
                Outstanding = received.Sum(p => p.OutstandingUsd),
                ServicePaid = received.Sum(p => p.InterestUsd + p.PrincipalUsd),
                ServiceReceived = sent.Sum(p => p.InterestUsd + p.PrincipalUsd),
                Projects = received.Select(p => p.Purpose).Distinct(),
                FundDraw = fund?.FundDraw,
                FundBalance = fund?.FundBalance,
                Currency = activeCurrency.Id,
                Quota = oil?.Quota,
                Production = oil?.Fuels[0].Production,
                Reduction = body == "ASEAN" ? OrganizationPolicy.AseanReduction(scenario.Start, economy.Month) : (double?)null
            };
        }

        IEnumerable<object> Organization(HistoricalOrganization organization)
        {
            var seats = datedRosters.GetValueOrDefault(organization.Id)?.Seats
                .Where(seat => seat.IsHeld(world.Date)).ToDictionary(seat => seat.CountryId);
            var charter = history.Assurances.FirstOrDefault(t => t.Procedure?.Body == organization.Id);
            var alliance = charter == null ? null : world.Security?.DefensePacts?.FirstOrDefault(p => p.Id == charter.Source);
            var frozen = alliance?.Review?.Suspensions.FirstOrDefault(s => s.Country == governmentId && s.Since <= world.Date);
            var left = alliance?.Changes.LastOrDefault(c => c.CountryId == governmentId && c.On <= world.Date && !c.Joined);
            var european = organization.Id == "EU" ? world.Europe : null;
            var bloc = world.Blocs?.FirstOrDefault(b => b.Id == organization.Id && b.Id != "EU");
            var suspension = world.Organizations?.Suspensions.FirstOrDefault(a => a.Body == organization.Id && a.Country == governmentId);
            var active = OrganizationPolicy.Active(organization.Id);
            var former = bloc?.Former.Contains(governmentId) == true || left != null && alliance?.Party(governmentId) == false;
            var baseline = european?.Countries.Where(p => p.Value.Member).Select(p => p.Key)
                ?? alliance?.Members.Concat((alliance.Review?.Suspensions ?? []).Where(s => s.Since <= world.Date).Select(s => s.Country))
                ?? bloc?.Members.AsEnumerable()
                ?? (seats is null ? organization.Members.AsEnumerable() : seats.Keys);
            var negotiated = OrganizationPolicy.Negotiated(scenario, organization.Id);
            if (negotiated && seats == null)
                baseline = baseline.Where(id => !(organization.MemberSince?.GetValueOrDefault(id) > scenario.Start));
            var updates = memberships.GetValueOrDefault(organization.Id);
            var membership = updates?.GetValueOrDefault(governmentId);
            var restriction = organization.Restrictions?.GetValueOrDefault(governmentId);
            if (!baseline.Contains(governmentId) && restriction is null && membership is null && !former) yield break;

            var count = baseline.Count() + (organization.OtherMembers?.Count ?? 0);
            if (organization.Id == "UN" && organization.OtherMembers?.ContainsKey("Yugoslavia") == true &&
                updates?.GetValueOrDefault("SRB")?.Status == MembershipStatus.Member) count--;
            count += updates?.Values.Sum(item => (item.Status is MembershipStatus.Member or MembershipStatus.Suspended ? 1 : 0) -
                (baseline.Contains(item.CountryId) ? 1 : 0)) ?? 0;
            var councilSeat = organization.Id == "UN" ? scenario.Security?.VotingBodies?.FirstOrDefault(body => body.Id == "unsc")
                ?.EligibleSeats(world.Date, world.Security?.Memberships ?? []).FirstOrDefault(seat => seat.CountryId == governmentId) : null;
            yield return new
            {
                organization.Id,
                Name = organization.Id == "OAU" && world.Organizations?.AfricanUnion != null ? "African Union" : organization.Name,
                Governance = organization.Id == "OAU" && world.Organizations?.AfricanUnion != null ? null : organization.Governance,
                Active = active,
                Settlement = active ? Settlement(organization.Id) : null,
                Actions = world.Organizations?.Actions.Where(a => a.Body == organization.Id && a.On <= world.Date &&
                    (a.Country == governmentId || a.Country == "*" && !former)) ?? [],
                AgreementPartner = organization.Id == "EFTA" && !former ? world.Organizations?.EftaPartner : null,
                AgreementOn = organization.Id == "EFTA" && !former ? world.Organizations?.AgreementOn : null,
                SuccessorSince = organization.Id == "OAU" ? world.Organizations?.AfricanUnion : null,
                MemberCount = count,
                MemberSince = european?.Countries.GetValueOrDefault(governmentId)?.Admitted ??
                    alliance?.Changes.LastOrDefault(c => c.CountryId == governmentId && c.Joined)?.On ?? membership?.AdmittedOn ??
                    bloc?.Treaty?.Sessions.LastOrDefault(s => s.Motion == "Accession" && s.Sponsor == governmentId &&
                        s.Stage == "Accepted" && s.Reviewed <= world.Date)?.Reviewed ??
                    (organization.MemberSince?.TryGetValue(governmentId, out var since) == true && (!negotiated || since <= scenario.Start) ? since :
                        !organization.Members.Contains(governmentId) ? seats?.GetValueOrDefault(governmentId)?.From : null),
                ParticipationStatus = former ? (bloc?.Dissolved != null || alliance?.DissolvedOn != null ? "Dissolved" : "Former member") :
                    suspension != null || frozen != null ? "Suspended" : membership?.Status.ToString() ?? restriction?.Status,
                ParticipationStatusSince = former ? bloc?.Dissolved ?? left?.On :
                    suspension?.On ?? frozen?.Since ?? membership?.EffectiveOn ?? restriction?.Since,
                OpeningTies = OpeningOrganizationTies.Participants(organization, scenario.Start).Contains(governmentId)
                    ? new { Weight = OpeningOrganizationTies.Weight(organization.Id), OpeningOrganizationTies.Limit } : null,
                CouncilSeat = councilSeat == null ? null : councilSeat.Permanent ? "Permanent" : "Elected",
                BlocCohesion = former || !active || suspension != null ? null : bloc?.Cohesion,
                PactCredibility = alliance?.Credibility,
                ProgramMonths = organization.Id == "IMF"
                    ? world.Countries.FirstOrDefault(c => c.Id == governmentId)?.EconomyReport?.Treasury.ProgramMonths : null,
                Flag = history.Territories.GetValueOrDefault(organization.Id)?.Flag
            };
        }
    }

    private static object? Administration(OpeningAdministrationCatalog? catalog, string territoryId, DateOnly date)
    {
        if (catalog is null) return null;
        var entries = catalog.Cases.Where(item => item.DisplayFor.Contains(territoryId)).ToArray();
        if (entries.Length == 0) return null;
        return new
        {
            catalog.Opening,
            Cases = entries.Select(item => new
            {
                item.Id,
                item.Title,
                item.GeographicScope,
                CivilAreas = item.CivilAreas?.At(date),
                Evidence = item.Evidence.Select(record => new
                {
                    record.Title,
                    Detail = record.Detail.Replace("are estimated to cover", "cover", StringComparison.Ordinal)
                        .Replace("a consistent estimate for", "a comparable figure for", StringComparison.Ordinal),
                    record.On,
                    record.Locator,
                    Source = catalog.Sources[record.Source].Name,
                    SourceUrl = catalog.Sources[record.Source].Url
                })
            })
        };
    }

    private static object NationalTerrain(HistoricalWorld history, CountryDefinition country)
    {
        var area = country.Regions.Sum(region => region.AreaKm2);
        double Average(Func<TerrainProfile, double> metric) =>
            country.Regions.Sum(region => region.AreaKm2 * metric(history.Terrain[region.Id])) / area;
        IReadOnlyDictionary<string, double>? Composition(Func<RegionDefinition, IReadOnlyDictionary<string, double>?> shares)
        {
            var totals = new Dictionary<string, double>(StringComparer.Ordinal);
            var sampledArea = 0d;
            foreach (var region in country.Regions)
            {
                if (shares(region) is not { } composition) continue;
                sampledArea += region.AreaKm2;
                foreach (var (name, share) in composition)
                    totals[name] = totals.GetValueOrDefault(name) + share * region.AreaKm2;
            }
            return sampledArea > 0 ? totals.ToDictionary(pair => pair.Key, pair => pair.Value / sampledArea, StringComparer.Ordinal) : null;
        }
        return new
        {
            MeanElevation = Average(terrain => terrain.MeanElevation),
            HighlandShare = Average(terrain => terrain.HighlandShare),
            RuggedShare = Average(terrain => terrain.RuggedShare),
            TransportAccess = Average(terrain => terrain.TransportAccess),
            SurfaceCapacity = Average(terrain => terrain.SurfaceCapacity),
            Climate = Composition(region => history.PhysicalAtlas?.Regions.GetValueOrDefault(region.Id)?.Climate?.Shares),
            LandCover = Composition(region => history.PhysicalAtlas?.Regions.GetValueOrDefault(region.Id)?.LandCover?.Shares ??
                history.Terrain[region.Id].LandCover)
        };
    }
}
