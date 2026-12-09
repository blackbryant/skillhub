using System.Reflection;
using System.Text.RegularExpressions;
using SkillHub.Domain;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Domain.Registry;

// T009：錯誤碼唯一、003 碼與 contracts/error-codes.md 一致
public class RegistryErrorCodesTests
{
    private static IReadOnlyList<string> AllCodes() =>
        typeof(ErrorCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .Where(v => v.StartsWith("SH-", StringComparison.Ordinal))
            .ToList();

    [Fact]
    public void All_codes_are_unique()
    {
        var codes = AllCodes();

        Assert.Equal(codes.Count, codes.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Registry_codes_match_contract()
    {
        var contract = File.ReadAllText(RepoPaths.Combine("specs", "003-registry-ci-gate", "contracts", "error-codes.md"));
        var documented = Regex.Matches(contract, @"\| (SH-[EW]3[0-9]{2}) \|")
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);
        var defined = AllCodes().Where(c => Regex.IsMatch(c, "^SH-[EW]3[0-9]{2}$")).ToHashSet(StringComparer.Ordinal);

        Assert.NotEmpty(documented);
        Assert.Equal(documented.Order(StringComparer.Ordinal), defined.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Registry_codes_use_the_3xx_range_only() =>
        Assert.All(
            new[] { ErrorCodes.SecretDetected, ErrorCodes.DangerousCommand, ErrorCodes.CheckIncomplete, ErrorCodes.ExceptionUsed, ErrorCodes.ProtectedFileChanged, ErrorCodes.RegistryUsageError, ErrorCodes.RegistryInternalError },
            c => Assert.Matches("^SH-[EW]3[0-9]{2}$", c));
}
