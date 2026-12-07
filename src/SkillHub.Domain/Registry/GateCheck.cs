namespace SkillHub.Domain.Registry;

/// <summary>Gate Report 的十種檢查（contracts/gate-report.schema.json 的 <c>check</c>）。</summary>
public enum GateCheck
{
    Encoding,
    Format,
    OwnerTeam,
    UniqueName,
    DangerousCommands,
    Licenses,
    Secrets,
    SourceDeletion,
    ProtectedFiles,
    Deprecations,
}

public static class GateChecks
{
    public static string ToSchemaName(this GateCheck check) => check switch
    {
        GateCheck.Encoding => "encoding",
        GateCheck.Format => "format",
        GateCheck.OwnerTeam => "owner-team",
        GateCheck.UniqueName => "unique-name",
        GateCheck.DangerousCommands => "dangerous-commands",
        GateCheck.Licenses => "licenses",
        GateCheck.Secrets => "secrets",
        GateCheck.SourceDeletion => "source-deletion",
        GateCheck.ProtectedFiles => "protected-files",
        GateCheck.Deprecations => "deprecations",
        _ => throw new ArgumentOutOfRangeException(nameof(check)),
    };
}
