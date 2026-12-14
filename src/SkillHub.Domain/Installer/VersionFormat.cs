using System.Text.RegularExpressions;

namespace SkillHub.Domain.Installer;

/// <summary>lock 檔 <c>lockVersion</c> 與 index <c>schemaVersion</c> 的格式：主版號 1、次版號為不含前導零的整數（QA R4）。</summary>
public static partial class VersionFormat
{
    [GeneratedRegex(@"^1\.(0|[1-9][0-9]*)$", RegexOptions.CultureInvariant)]
    private static partial Regex MajorOne();

    public static bool IsSupportedMajorOne(string version) => MajorOne().IsMatch(version);
}
