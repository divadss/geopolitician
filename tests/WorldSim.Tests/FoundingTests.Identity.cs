using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Theory]
    [InlineData("Č e s k o")]
    [InlineData("Сesko")]
    [InlineData("ČES-KO")]
    [InlineData("Nový \u200Bstát")]
    [InlineData("<script>")]
    [InlineData("Říše K-U-R-V-A")]
    [InlineData("SSSprávce")]
    [InlineData("admin-server")]
    [InlineData("abc\u202e")]
    [InlineData("xx")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData("abc--def")]
    [InlineData("země ")]
    public void ModerationRejectsImpersonationHiddenTextAndObfuscatedInsults(string name) =>
        Assert.Throws<InvalidOperationException>(() => StateIdentity.Name(name, ["Česko"]));

    [Fact]
    public void NormalizationPreservesDisplayAndFlagsUseOnlyVersionedDescriptors()
    {
        Assert.Equal("Nová země", StateIdentity.Name("Nova\u0301 zeme\u030C", []));
        Assert.Equal("Côte d’Ivoire", StateIdentity.Name("Côte d’Ivoire", []));
        var flag = new StateFlag("wedge", "eabe6a", "953e34", "f9f4e3");
        Assert.Equal("civic-1-wedge-EABE6A-953E34-F9F4E3", StateIdentity.Flag(flag).Symbol);
        Assert.Throws<InvalidOperationException>(() => StateIdentity.Flag(flag with { First = "url(#x)" }));
        Assert.Throws<InvalidOperationException>(() => StateIdentity.Flag(flag with { Second = "F9F4E4" }));
        Assert.Throws<InvalidOperationException>(() => StateIdentity.Flag(flag with { Pattern = "text" }));
        Assert.Throws<InvalidOperationException>(() => StateIdentity.Flag(new("bands", "000000", "ff0000", "ffcc00")));
    }
}
