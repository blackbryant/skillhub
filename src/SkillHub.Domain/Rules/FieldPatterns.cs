using System.Text.RegularExpressions;

namespace SkillHub.Domain.Rules;

/// <summary>research R6 的欄位格式。只用 [0-9]，不用 \d，避免接受全形或其他 Unicode 數字。</summary>
public static class FieldPatterns
{
    public const int NameMaxLength = 64;
    public const int DescriptionMaxLength = 200;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);
    private const RegexOptions Options = RegexOptions.CultureInvariant;

    private static readonly Regex Name = new("^[a-z0-9]+(-[a-z0-9]+)*$", Options, Timeout);

    // semver.org 官方 SemVer 2.0.0 regex（\d 改為 [0-9]）
    private static readonly Regex SemVer = new(
        @"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)" +
        @"(?:-((?:0|[1-9][0-9]*|[0-9]*[a-zA-Z-][0-9a-zA-Z-]*)(?:\.(?:0|[1-9][0-9]*|[0-9]*[a-zA-Z-][0-9a-zA-Z-]*))*))?" +
        @"(?:\+([0-9a-zA-Z-]+(?:\.[0-9a-zA-Z-]+)*))?$",
        Options,
        Timeout);

    private static readonly Regex Owner = new("^@[A-Za-z0-9](?:[A-Za-z0-9-]{0,38})/[A-Za-z0-9][A-Za-z0-9._-]{0,99}$", Options, Timeout);

    private static readonly Regex PersonalAccount = new("^@[A-Za-z0-9][A-Za-z0-9-]*$", Options, Timeout);

    private static readonly Regex MinCliVersion = new(@"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(\.(0|[1-9][0-9]*))?$", Options, Timeout);

    public static bool IsValidName(string value) => value.Length is >= 1 and <= NameMaxLength && Name.IsMatch(value);

    public static bool IsValidVersion(string value) => SemVer.IsMatch(value);

    public static bool IsValidOwner(string value) => Owner.IsMatch(value);

    /// <summary>看起來是個人帳號（<c>@alice</c>，沒有 <c>/團隊</c>）。</summary>
    public static bool IsPersonalAccount(string value) => PersonalAccount.IsMatch(value);

    public static bool IsValidMinCliVersion(string value) => MinCliVersion.IsMatch(value);

    /// <summary>以 Unicode code point 計數（research R6）。</summary>
    public static int CodePointLength(string value) => value.EnumerateRunes().Count();
}
