using System.Security.Cryptography;
using System.Text;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.UnitTests.TestSupport;

/// <summary>index／publish 測試用的 release-record 樣本。</summary>
public static class IndexSamples
{
    public const string UrlBase = "https://github.com/example-org/skillhub/releases/download/";

    public static readonly CliTarget[] AllTargets = [CliTarget.Claude, CliTarget.Codex, CliTarget.Antigravity];

    public static ReleaseRecord Record(
        string name,
        string version,
        string publishedAt = "2026-12-04T08:15:00Z",
        string description = "測試用說明",
        string owner = "@example-org/dev-team-a",
        CliTarget[]? targets = null)
    {
        var clis = targets ?? AllTargets;
        return new ReleaseRecord(
            name,
            SemVersion.TryParse(version)!,
            description,
            owner,
            clis,
            [new(CliTarget.Claude, "2.0")],
            DeterministicJson.ParseUtc(publishedAt)!.Value,
            new ReleaseSource($"{name}@{version}", new string('a', 40)),
            "octocat",
            clis.Select(c => new ReleasePackage(c, $"{name}-{version}-{c.ToValue()}.zip", Sha($"{name}@{version}/{c.ToValue()}"), 100)).ToList(),
            [],
            "skillhub-registry",
            "0.1.0");
    }

    public static string Sha(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    public static DeprecationLedger Ledger(params Deprecation[] entries) =>
        DeprecationLedger.Parse(DeprecationLedger.Serialize(entries), out _)!;

    public static Deprecation Deprecated(string name, string version, string reason = "腳本有問題，請改用新版", string at = "2026-12-20T03:00:00Z") =>
        new(name, version, reason, DeterministicJson.ParseUtc(at)!.Value);
}

/// <summary>固定時間。</summary>
public sealed class FixedTime(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();
}
