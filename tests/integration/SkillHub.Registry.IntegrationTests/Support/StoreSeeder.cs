using System.Security.Cryptography;
using System.Text;
using SkillHub.Application.Registry;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;
using SkillHub.Domain.Registry.Index;
using SkillHub.Infrastructure.Registry;

namespace SkillHub.Registry.IntegrationTests.Support;

/// <summary>直接在 FileReleaseStore 放入「已公開」的 Release（手工 release-record＋假 zip），供 index 情境使用。</summary>
public static class StoreSeeder
{
    public static readonly CliTarget[] AllTargets = [CliTarget.Claude, CliTarget.Codex, CliTarget.Antigravity];

    public static ReleaseRecord Record(string name, string version, string publishedAt, string description = "種子樣本", string owner = "@example-org/dev-team-a")
    {
        var packages = AllTargets.Select(c =>
        {
            var zip = Zip(name, version, c);
            return new ReleasePackage(c, $"{name}-{version}-{c.ToValue()}.zip", Convert.ToHexString(SHA256.HashData(zip)).ToLowerInvariant(), zip.Length);
        }).ToList();
        return new ReleaseRecord(name, SemVersion.TryParse(version)!, description, owner, AllTargets, [new(CliTarget.Claude, "2.0")],
            DeterministicJson.ParseUtc(publishedAt)!.Value, new ReleaseSource($"{name}@{version}", new string('b', 40)), "octocat",
            packages, [], "skillhub-registry", "0.1.0");
    }

    public static byte[] Zip(string name, string version, CliTarget cli) =>
        DeterministicZip.Create([($".{cli.ToValue()}/skills/{name}/SKILL.md", Encoding.UTF8.GetBytes($"{name} {version}\n"))]);

    /// <summary>建立 draft、上傳 zip 與 record，再公開。</summary>
    public static async Task PublishAsync(FileReleaseStore store, ReleaseRecord record, bool makePublic = true)
    {
        await store.CreateOrResetDraftAsync(record.Tag, record.Source.Commit, record.Prerelease, CancellationToken.None);
        foreach (var package in record.Packages)
        {
            await store.UploadAsync(record.Tag, package.File, Zip(record.Name, record.Version.ToString(), package.Cli), CancellationToken.None);
        }

        await store.UploadAsync(record.Tag, ReleaseRecord.FileName, ReleaseRecordSerializer.Serialize(record), CancellationToken.None);
        if (makePublic)
        {
            await store.PublishAsync(record.Tag, CancellationToken.None);
        }
    }

    /// <summary>從 store 的公開 record 與下架紀錄重新產生預期的 index.json（不變條件在這裡一併檢查）。</summary>
    public static async Task<byte[]> ExpectedIndexAsync(FileReleaseStore store, byte[]? deprecations, DateOnly asOf)
    {
        var records = (await store.ReadPublishedRecordsAsync(CancellationToken.None)).Select(r => ReleaseRecordSerializer.Parse(r, out _)!).ToList();
        var index = IndexBuilder.Build(records, DeprecationLedger.Parse(deprecations, out _)!, asOf, store.PackageUrlBase);
        Assert.Empty(IndexInvariants.Check(index));
        return IndexSerializer.Serialize(index);
    }

    public static IndexUpdateUseCase Updater(FileReleaseStore releases, Application.Registry.Ports.IIndexStore index, byte[]? deprecations = null) =>
        new(releases, index, _ => Task.FromResult(deprecations), TimeProvider.System);
}
