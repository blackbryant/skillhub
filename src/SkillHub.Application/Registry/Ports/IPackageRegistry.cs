using SkillHub.Domain.Registry;

namespace SkillHub.Application.Registry.Ports;

/// <summary>查詢 npm／NuGet registry 的套件授權（research R9）。</summary>
public interface IPackageRegistry
{
    Task<PackageLookupResult> LookupAsync(PackageEcosystem ecosystem, string name, string version, CancellationToken cancellationToken);
}

/// <summary>查詢結果：找到（授權文字可能為 null）、不存在（404）、服務無法使用（重試後仍失敗）。</summary>
public abstract record PackageLookupResult
{
    private PackageLookupResult()
    {
    }

    public sealed record Found(string? License) : PackageLookupResult;

    public sealed record NotFound : PackageLookupResult;

    public sealed record Unavailable(string Reason) : PackageLookupResult;
}
