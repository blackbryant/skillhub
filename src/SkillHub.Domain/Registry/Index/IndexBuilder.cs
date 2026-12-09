namespace SkillHub.Domain.Registry.Index;

/// <summary>
/// 從公開 Release 的 release-record 與下架紀錄整份產生 index.json（純函式，research R6 第 1 層、FR-017）。
/// 同一組輸入、同一個 <c>asOf</c> 一定得到相同結果。
/// </summary>
public static class IndexBuilder
{
    /// <param name="packageUrlBase">套件下載網址的前綴，例如 <c>https://github.com/owner/repo/releases/download/</c>（以 <c>/</c> 結尾）。</param>
    public static RegistryIndex Build(IEnumerable<ReleaseRecord> published, DeprecationLedger deprecations, DateOnly asOf, string packageUrlBase)
    {
        ArgumentNullException.ThrowIfNull(published);
        ArgumentNullException.ThrowIfNull(deprecations);
        ArgumentException.ThrowIfNullOrEmpty(packageUrlBase);

        var skills = published
            .GroupBy(r => r.Name, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => BuildSkill(g.Key, g.OrderBy(r => r.Version).ToList(), deprecations, asOf, packageUrlBase))
            .ToList();

        return new RegistryIndex(asOf, skills);
    }

    private static IndexSkill BuildSkill(string name, IReadOnlyList<ReleaseRecord> records, DeprecationLedger deprecations, DateOnly asOf, string packageUrlBase)
    {
        var versions = records.Select(r =>
        {
            var deprecation = deprecations.Find(r.Name, r.Version.ToString());
            return (Record: r, Version: new IndexVersion(
                r.Version,
                deprecation is null ? null : new IndexDeprecation(deprecation.Reason, deprecation.DeprecatedAt),
                r.Targets,
                r.MinCli,
                r.PublishedAt,
                ReleaseRecordSerializer.SortPackages(r.Packages)
                    .Select(p => new IndexPackage(p.Cli, PackageUrl(packageUrlBase, r.Tag, p.File), p.Sha256, p.Size))
                    .ToList()));
        }).ToList();

        var representative = Representative(versions.Select(v => (v.Record, v.Version)).ToList());
        var active = versions.Where(v => !v.Version.Deprecated).ToList();
        var stale = active.Count > 0
            && asOf.DayNumber - DateOnly.FromDateTime(active.Max(v => v.Record.PublishedAt).UtcDateTime).DayNumber > RegistryIndex.StaleAfterDays;

        return new IndexSkill(
            name,
            representative.Description,
            representative.Owner,
            stale,
            AllDeprecated: active.Count == 0,
            LastPublishedAt: versions.Max(v => v.Record.PublishedAt),
            versions.Select(v => v.Version).ToList());
    }

    /// <summary>代表版本：最高未下架正式版 → 最高未下架預發布版 → 最高版本（contracts/index.md，QA 提醒 2）。輸入已依版本由低到高排序。</summary>
    private static ReleaseRecord Representative(IReadOnlyList<(ReleaseRecord Record, IndexVersion Version)> versions) =>
        versions.LastOrDefault(v => !v.Version.Deprecated && !v.Version.Prerelease).Record
        ?? versions.LastOrDefault(v => !v.Version.Deprecated).Record
        ?? versions[^1].Record;

    /// <summary>tag 中的 <c>@</c> 編碼為 <c>%40</c>（contracts/index.md Package.url）。</summary>
    public static string PackageUrl(string packageUrlBase, string tag, string file) =>
        packageUrlBase + Uri.EscapeDataString(tag) + "/" + Uri.EscapeDataString(file);
}
