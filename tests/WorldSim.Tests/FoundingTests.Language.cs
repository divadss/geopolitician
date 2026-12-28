using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Fact]
    public void LanguagePolicyUsesLocalDemandAndSettledCivilServicesOnly()
    {
        var world = Presidential.Value;
        var state = world.PlayerStates!.States[0];
        var country = world.Countries[^1];
        var ledger = country.PublicAccounts!;
        var month = February.Value.Countries.First(c => c.Id == state.Parent).PublicAccounts!.Months[^1];
        var chapter = (int)BudgetChapter.Administration;
        var typical = ledger.Law.Original.Amount(BudgetChapter.Administration) / 12;
        Assert.True(typical > 0);
        var charges = month.Charges with
        {
            Chapters = month.Charges.Chapters.SetItem(chapter, new Ministry(0, typical, 0, 0))
        };
        var closed = month with { First = world.Date, Last = world.Date.AddDays(25), Charges = charges };
        var budget = country.Budget! with { PaymentArrears = 0, PublicConsumption = typical };
        var active = country with { Budget = budget, PublicAccounts = ledger with { Months = [closed] } };
        var multilingual = state with { Charter = state.Charter with { Languages = "multiple" }, LanguageDemand = 1 };
        Assert.Null(WorldEngine.LanguageServices(multilingual, country));
        Assert.Null(WorldEngine.LanguageServices(multilingual with { LanguageDemand = 0 }, active));
        Assert.Null(WorldEngine.LanguageServices(state with { LanguageDemand = 1 }, active));
        var paid = WorldEngine.LanguageServices(multilingual, active)!;
        Assert.Equal("funded", paid.Status);
        Assert.Equal(2, paid.Reception, 7);
        var shortfall = active with { Budget = budget with { PublicConsumption = typical / 2 } };
        Assert.Equal("partial", WorldEngine.LanguageServices(multilingual, shortfall)!.Status);
        var unpaid = active with { Budget = budget with { PaymentArrears = 10 } };
        Assert.Equal(-2, WorldEngine.LanguageServices(multilingual, unpaid)!.Reception);
        var monolingual = multilingual with { Charter = multilingual.Charter with { Languages = "single" } };
        Assert.True(WorldEngine.LanguageServices(monolingual, active)!.Reception < 0);
        Assert.Equal(0, WorldEngine.ServiceDemand("NO-OBSERVATION", null));
        var record = HistoricalInterest.World2000.First(h => h.Language is > 0 and < 1);
        Assert.InRange(WorldEngine.ServiceDemand(record.Region, null), double.Epsilon, 1);
    }
}
