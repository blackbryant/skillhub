namespace SkillHub.Domain.Registry;

/// <summary>相依套件的來源（FR-006）。</summary>
public enum PackageEcosystem
{
    Npm,
    NuGet,
}

public static class PackageEcosystems
{
    /// <summary>schema 中的值：<c>npm</c>、<c>nuget</c>。</summary>
    public static string ToSchemaName(this PackageEcosystem ecosystem) => ecosystem switch
    {
        PackageEcosystem.Npm => "npm",
        PackageEcosystem.NuGet => "nuget",
        _ => throw new ArgumentOutOfRangeException(nameof(ecosystem)),
    };
}
