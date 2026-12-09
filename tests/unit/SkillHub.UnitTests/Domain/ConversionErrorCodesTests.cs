using System.Reflection;
using System.Text.RegularExpressions;
using SkillHub.Domain;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Domain;

// 002 T006：002 碼唯一、在 SH-E21x／SH-W21x、與 contracts/error-codes.md 一致
public class ConversionErrorCodesTests
{
    /// <summary>12-07 版定義後保留不用（contracts/error-codes.md），不得被定義或重用。</summary>
    private const string ReservedW212 = "SH-W212";

    private static IReadOnlyList<string> AllCodes() =>
        typeof(ErrorCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .Where(v => v.StartsWith("SH-", StringComparison.Ordinal))
            .ToList();

    private static readonly string[] ConversionCodes =
    [
        ErrorCodes.ConversionTargetUnsupported,
        ErrorCodes.ConversionDuplicateName,
        ErrorCodes.ConversionAutoExecSyntax,
        ErrorCodes.ConversionMarkerConflict,
        ErrorCodes.ConversionOutputPathRejected,
        ErrorCodes.ConversionWriteFailed,
        ErrorCodes.ConversionScriptUnreadable,
        ErrorCodes.ConversionClaudeSubstitution,
        ErrorCodes.ConversionClaudeAllowedTools,
        ErrorCodes.ConversionCodexScriptsNotInAgentsMd,
        ErrorCodes.ConversionAgentsMdTooLarge,
        ErrorCodes.ConversionAntigravityPreloadLimit,
    ];

    [Fact]
    public void All_codes_are_unique()
    {
        var codes = AllCodes();

        Assert.Equal(codes.Count, codes.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Conversion_codes_use_the_21x_range_only() =>
        Assert.All(ConversionCodes, c => Assert.Matches("^SH-[EW]21[0-9]$", c));

    [Fact]
    public void Conversion_codes_match_contract()
    {
        var contract = File.ReadAllText(RepoPaths.Combine("specs", "002-format-converter", "contracts", "error-codes.md"));
        var section = contract[..contract.IndexOf("## 與 12-07 版的差異", StringComparison.Ordinal)];
        var documented = Regex.Matches(section, @"^\| (SH-[EW]21[0-9]) \|", RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value)
            .Where(c => c != ReservedW212)
            .ToHashSet(StringComparer.Ordinal);
        var defined = AllCodes().Where(c => Regex.IsMatch(c, "^SH-[EW]21[0-9]$")).ToHashSet(StringComparer.Ordinal);

        Assert.NotEmpty(documented);
        Assert.Equal(documented.Order(StringComparer.Ordinal), defined.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Reserved_w212_is_not_defined() =>
        Assert.DoesNotContain(ReservedW212, AllCodes());

    [Fact]
    public void Does_not_reuse_web_ui_reserved_codes()
    {
        var webReserved = Enumerable.Range(201, 9).Select(n => $"SH-E{n}").Append("SH-E299");

        Assert.DoesNotContain(ConversionCodes, webReserved.Contains);
    }
}
