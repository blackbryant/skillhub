namespace SkillHub.Domain.Registry.Dependencies;

/// <summary>
/// 一筆相依宣告（data-model DependencyDeclaration）。<see cref="ExactVersion"/> 為 null＝不是確定版本（SH-E307）。
/// <see cref="File"/> 相對 repo 根目錄、<c>/</c> 分隔。
/// </summary>
public sealed record DependencyDeclaration(
    PackageEcosystem Ecosystem,
    string Name,
    string VersionText,
    string? ExactVersion,
    string File,
    int Line,
    bool IsTransitive)
{
    /// <summary>去重複用的鍵：NuGet 名稱不分大小寫。</summary>
    public (PackageEcosystem, string, string?) Key =>
        (Ecosystem, Ecosystem == PackageEcosystem.NuGet ? Name.ToLowerInvariant() : Name, ExactVersion?.ToLowerInvariant());
}

/// <summary>相依宣告檔無法解析（JSON／XML 錯誤）。呼叫端回報 SH-E313。</summary>
public sealed record DependencyParseError(string File, int Line, string Message);

public sealed record DependencyScanResult(IReadOnlyList<DependencyDeclaration> Declarations, IReadOnlyList<DependencyParseError> Errors);
