using WorldSim.Core;

namespace WorldSim.Simulation;

// See docs/calibration/finance-krize.md for dates, measured rates and scenario assumptions.
// The dated observations influence risk. They never assign a balance, a default or a realized price.
internal static class FinancialCrises
{
    // Enhanced HIPC completion points. Relief is limited to inherited external claims.
    private static int Completion(string country) => country switch
    {
        "UGA" => 200005,
        "BOL" => 200106,
        "MOZ" => 200109,
        "TZA" => 200111,
        "BFA" => 200204,
        "MRT" => 200206,
        "BEN" or "MLI" => 200303,
        "GUY" => 200312,
        "NIC" => 200401,
        "ETH" or "NER" or "SEN" => 200404,
        "GHA" => 200407,
        "MDG" => 200410,
        "HND" or "RWA" or "ZMB" => 200504,
        "CMR" => 200604,
        "MWI" => 200608,
        "SLE" => 200612,
        "STP" => 200703,
        "GMB" => 200712,
        "BDI" => 200901,
        "CAF" or "HTI" => 200906,
        "AFG" or "COG" => 201001,
        "LBR" => 201006,
        "COD" => 201007,
        "GNB" or "TGO" => 201012,
        "CIV" => 201206,
        "GIN" => 201209,
        "COM" => 201212,
        "TCD" => 201504,
        _ => 0
    };

    internal static CountryState Relieve(CountryState opening, CountryState settled, DateOnly month)
    {
        if (opening.EconomyReport is not { } prior || prior.Crisis?.ReliefCooldown > 0 ||
            opening.ForeignPrincipal is not { } old || settled.ForeignPrincipal is not { } fx ||
            settled.Budget is not { DebtRelief: 0 } budget || settled.Assembly?.Caretaker == true ||
            settled.Institutions is { HasState: false } or { UsesMoney: false }) return settled;
        var debtRatio = prior.Treasury.DebtRatio;
        var completion = Completion(opening.Id) == month.Year * 100 + month.Month && debtRatio >= .25;
        if (!completion && (prior.Treasury.DistressMonths < 6 || debtRatio < .8)) return settled;

        // Same redemption order as Revalue. Neither the new issuance nor stabilization loans are eligible.
        var protectedDebt = old.FundPrincipal * old.ExchangeRate;
        var paid = Math.Max(0, budget.PrincipalRepaid - protectedDebt);
        var retained = 1 - Math.Clamp(paid / Math.Max(1e-8, opening.Debt - protectedDebt), 0, 1);
        var eligible = Math.Min((old.Principal - old.FundPrincipal) * retained, fx.Principal - fx.FundPrincipal);
        var fraction = completion ? .70 : Math.Clamp(.20 + .10 * (debtRatio - .8), .20, .50);
        var reduction = Math.Min(eligible * fraction, settled.Debt / fx.ExchangeRate);
        if (reduction <= 0) return settled;
        var relief = reduction * fx.ExchangeRate;
        return settled with
        {
            ForeignPrincipal = fx with { Principal = fx.Principal - reduction },
            Budget = budget with { DebtRelief = relief },
            Debt = settled.Debt - relief
        };
    }

    // IMF crisis start years. Months locate a shock within that year, not a calendar of outcomes.
    private static bool BankingShock(string country, int date) => date switch
    {
        200008 => country == "NIC",
        200011 => country == "TUR",
        200111 => country == "ARG",
        200207 => country == "URY",
        200305 => country == "DOM",
        200709 => country is "USA" or "GBR",
        200809 => country is "AUT" or "BEL" or "DNK" or "FRA" or "DEU" or "GRC" or "HUN" or "ISL"
            or "IRL" or "ITA" or "KAZ" or "LVA" or "LUX" or "MNG" or "NLD" or "PRT" or "RUS" or "SVN"
            or "ESP" or "SWE" or "CHE" or "UKR",
        200908 => country == "NGA",
        201107 => country == "CYP",
        201406 => country is "GNB" or "MDA" or "UKR",
        _ => false
    };

    private static bool CurrencyShock(string country, int date) => date switch
    {
        200006 => country is "GHA" or "IRN" or "SRB" or "UZB",
        200102 => country == "TUR",
        200106 => country is "MMR" or "SUR",
        200201 => country == "ARG",
        200206 => country is "URY" or "PRY" or "LBY" or "VEN",
        200306 => country is "DOM" or "GMB" or "HTI" or "ZWE",
        200406 => country == "MDG",
        200506 => country == "GIN",
        200706 => country == "MMR",
        200810 => country is "ISL" or "SYC" or "TKM",
        200906 => country is "BLR" or "COD" or "GHA" or "UKR" or "ZMB",
        201006 => country == "VEN",
        201206 => country is "MWI" or "MMR" or "SDN",
        201306 => country is "ARG" or "IRN",
        201406 => country is "GHA" or "RUS" or "UKR",
        201506 => country is "AGO" or "AZE" or "BLR" or "BRA" or "KAZ" or "LSO" or "MOZ" or "NAM"
            or "ZAF" or "SWZ" or "TJK" or "ZMB",
        201606 => country is "COD" or "EGY" or "NGA" or "SUR",
        _ => false
    };

    internal static FinancialCrisis? Close(CountryState country, DateOnly month, TreasuryReport treasury,
        FinancialSystem finance, ExternalAccounts external, FundingConditions funding, double quote,
        double monthlyInflation, bool ownCurrency)
    {
        var old = country.EconomyReport?.Crisis;
        var date = month.Year * 100 + month.Month;
        var balance = country.Banking?.Balance;
        var npl = balance?.NonperformingShare ?? 0;
        var defaulted = treasury.DistressMonths >= 3;
        var bank = .80 * (old?.BankingStress ?? 0);
        if (balance is { Loans: > 0 })
        {
            if (BankingShock(country.Id, date))
                bank = Math.Max(bank, .48 + .23 * funding.Vulnerability + .32 * npl + .15 * finance.ForeignRisk);
            if (balance.Equity < 0 || (npl > .20 && country.Banking!.LiquidityConstrained))
                bank = Math.Max(bank, .5 + npl);
        }
        bank = bank < .02 ? 0 : Math.Min(1, bank);

        var scarcity = external.ImportsUsd > 0 ? Math.Max(0, 1 - external.ReservesUsd / (2 * external.ImportsUsd)) : 0;
        var pressure = .78 * (old?.CurrencyStress ?? 0);
        if (CurrencyShock(country.Id, date))
            pressure = Math.Max(pressure, .50 + .18 * scarcity + .22 * bank + .10 * (1 - external.Credibility));
        if (scarcity > .75 && external.ExchangePressure > .10 && (defaulted || bank > .45))
            pressure = Math.Max(pressure, .45 + .35 * scarcity + .20 * bank);
        var collapse = defaulted && scarcity > .8 && external.Credibility < .35 && funding.Stress > .65;
        var zimbabwe = country.Id == "ZWE" && date is >= 200701 and <= 200810 &&
            (external.Independence < .5 || scarcity > .5 || defaulted);
        if (collapse || zimbabwe) pressure = 1;
        pressure = !ownCurrency || pressure < .02 ? 0 : Math.Min(1, pressure);
        var controls = Math.Max(0, (country.Access?.ExchangePremium ?? 1) - 1);
        var premium = Math.Max(controls, pressure * (.08 + scarcity + .55 * (1 - external.Credibility)));
        var multiplier = (old?.PriceMultiplier ?? 1) * (1 + (old?.PriceImpulse ?? 0));
        // A guarded nominal level keeps very long games finite without reversing prior price rises.
        var impulse = ownCurrency && (collapse || zimbabwe) ? Math.Clamp(10_000 / multiplier - 1, 0, .66) : 0;
        if (ownCurrency && country.EconomyReport?.Petroleum is { } oil)
        {
            premium = Math.Max(premium, oil.ExchangeControls * (.19 + scarcity + oil.Stress + oil.Leakage));
            var passThrough = oil.MoneyPressure * (.045 + .81 * Math.Pow(oil.Stress, 4)) * (1 - .35 * oil.Dollarization);
            impulse = Math.Max(impulse, Math.Clamp(Math.Min(passThrough, 10_000 / multiplier - 1), 0, .66));
        }
        var relief = country.Budget?.DebtRelief ?? 0;
        var cooldown = relief > 0 ? 120 : Math.Max(0, (old?.ReliefCooldown ?? 0) - 1);
        var hyper = monthlyInflation >= .50;
        if (bank == 0 && pressure == 0 && premium == 0 && impulse == 0 && multiplier == 1 && cooldown == 0 &&
            treasury.Restructured == 0 && !hyper) return null;
        return new(bank, pressure, premium, quote * (1 + premium), monthlyInflation, hyper,
            relief, treasury.Restructured, cooldown, multiplier, impulse);
    }
}
