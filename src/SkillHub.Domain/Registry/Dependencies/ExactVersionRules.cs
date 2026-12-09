using System.Text.RegularExpressions;

namespace SkillHub.Domain.Registry.Dependencies;

/// <summary>FR-006「確定版本」（research R9）：npm 只接受精確 SemVer；NuGet 接受 <c>1.2.3</c> 與 <c>[1.2.3]</c>。</summary>
public static class ExactVersionRules
{
    private static readonly Regex NuGetVersion = new(
        @"^[0-9]+(\.[0-9]+){1,3}(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?(\+[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>確定版本就回傳版本字串，否則 null。</summary>
    public static string? Npm(string? text)
    {
        if (text is null)
        {
            return null;
        }

        var version = SemVersion.TryParse(text);
        return version is null ? null : text;
    }

    public static string? NuGet(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var value = text.Trim();
        if (value.StartsWith('[') && value.EndsWith(']'))
        {
            value = value[1..^1].Trim();
            if (value.Contains(','))
            {
                return null;
            }
        }

        return NuGetVersion.IsMatch(value) ? value : null;
    }
}
