using System.Reflection;
using System.Text.RegularExpressions;
using SkillHub.Domain;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Domain;

// 004 T006：SH-E001–E019、SH-W001–W014 存在、在 SH-E0xx／SH-W0xx、與 contracts/error-codes.md 一致，且與其他功能不重複
public class InstallerErrorCodesTests
{
    private static IReadOnlyList<(string Name, string Code)> AllCodes() =>
        typeof(ErrorCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (f.Name, Code: (string)f.GetRawConstantValue()!))
            .Where(x => x.Code.StartsWith("SH-", StringComparison.Ordinal))
            .ToList();

    private static IReadOnlyList<string> InstallerCodes() =>
        AllCodes().Where(c => c.Name.StartsWith("Install", StringComparison.Ordinal)).Select(c => c.Code).ToList();

    [Fact]
    public void Installer_defines_e001_to_e019_and_w001_to_w014()
    {
        var expected = Enumerable.Range(1, 19).Select(n => $"SH-E{n:000}").Concat(Enumerable.Range(1, 14).Select(n => $"SH-W{n:000}"));

        Assert.Equal(expected.Order(StringComparer.Ordinal), InstallerCodes().Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Installer_codes_use_the_0xx_range_only() =>
        Assert.All(InstallerCodes(), c => Assert.Matches("^SH-[EW]0[0-9]{2}$", c));

    [Fact]
    public void Only_the_installer_uses_the_0xx_range() =>
        Assert.All(AllCodes().Where(c => Regex.IsMatch(c.Code, "^SH-[EW]0")), c => Assert.StartsWith("Install", c.Name, StringComparison.Ordinal));

    [Fact]
    public void All_codes_remain_unique()
    {
        var codes = AllCodes().Select(c => c.Code).ToList();

        Assert.Equal(codes.Count, codes.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Codes_match_contract_tables()
    {
        var contract = File.ReadAllText(RepoPaths.Combine("specs", "004-cli-installer", "contracts", "error-codes.md"));
        var documented = Regex.Matches(contract, @"^\| (SH-[EW]0[0-9]{2}) \|", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(documented.Order(StringComparer.Ordinal), InstallerCodes().Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("SH-E1")]
    [InlineData("SH-E2")]
    [InlineData("SH-E3")]
    [InlineData("SH-W1")]
    [InlineData("SH-W2")]
    [InlineData("SH-W3")]
    public void Installer_codes_do_not_collide_with_other_feature_ranges(string otherPrefix) =>
        Assert.DoesNotContain(InstallerCodes(), c => c.StartsWith(otherPrefix, StringComparison.Ordinal));
}
