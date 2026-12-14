using SkillHub.Cli;
using SkillHub.Domain;

namespace SkillHub.UnitTests.Cli;

// 004 T006：結束碼 1–9 與 contracts/error-codes.md §3 一致；多錯誤時的優先順序 70>4>3>9>8>5>7>2>1>6
public class InstallerExitCodesTests
{
    [Theory]
    [InlineData("SH-E001", 1)]
    [InlineData("SH-E007", 1)]
    [InlineData("SH-E002", 2)]
    [InlineData("SH-E003", 3)]
    [InlineData("SH-E017", 3)]
    [InlineData("SH-E004", 4)]
    [InlineData("SH-E005", 5)]
    [InlineData("SH-E010", 5)]
    [InlineData("SH-E011", 5)]
    [InlineData("SH-E006", 6)]
    [InlineData("SH-E008", 7)]
    [InlineData("SH-E009", 7)]
    [InlineData("SH-E012", 7)]
    [InlineData("SH-E013", 7)]
    [InlineData("SH-E014", 8)]
    [InlineData("SH-E015", 8)]
    [InlineData("SH-E016", 8)]
    [InlineData("SH-E018", 9)]
    [InlineData("SH-E019", 9)]
    [InlineData("SH-E199", 70)]
    public void Each_installer_error_maps_to_its_exit_code(string code, int exit) =>
        Assert.Equal(exit, ExitCodes.ForInstallerCode(code));

    [Fact]
    public void Every_installer_error_code_has_an_exit_code()
    {
        for (var n = 1; n <= 19; n++)
        {
            Assert.NotNull(ExitCodes.ForInstallerCode($"SH-E{n:000}"));
        }
    }

    [Fact]
    public void Warnings_and_other_features_do_not_map() =>
        Assert.All(new[] { "SH-W001", "SH-E101", ErrorCodes.ConversionWriteFailed }, c => Assert.Null(ExitCodes.ForInstallerCode(c)));

    [Fact]
    public void Priority_order_is_fixed() =>
        Assert.Equal([70, 4, 3, 9, 8, 5, 7, 2, 1, 6], ExitCodes.InstallerPriority);

    [Theory]
    [InlineData(new[] { 6, 1 }, 1)]
    [InlineData(new[] { 1, 2 }, 2)]
    [InlineData(new[] { 2, 7 }, 7)]
    [InlineData(new[] { 7, 5 }, 5)]
    [InlineData(new[] { 5, 8 }, 8)]
    [InlineData(new[] { 8, 9 }, 9)]
    [InlineData(new[] { 9, 3 }, 3)]
    [InlineData(new[] { 3, 4 }, 4)]
    [InlineData(new[] { 4, 70 }, 70)]
    [InlineData(new[] { 6, 6, 0 }, 6)]
    [InlineData(new int[0], 0)]
    [InlineData(new[] { 0 }, 0)]
    public void Select_picks_the_highest_priority(int[] codes, int expected) =>
        Assert.Equal(expected, ExitCodes.Select(codes));

    [Fact]
    public void Select_for_codes_ignores_warnings() =>
        Assert.Equal(4, ExitCodes.SelectForCodes(["SH-W004", "SH-E006", "SH-E004", "SH-E002"]));
}
