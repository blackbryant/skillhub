namespace SkillHub.Domain.Model;

/// <summary>驗證通過後讀出的描述資訊。<see cref="Targets"/> 與 <see cref="Scripts"/> 已去除重複並保留原始順序。</summary>
public sealed record SkillMetadata(
    string Name,
    string Version,
    string Description,
    string Owner,
    IReadOnlyList<CliTarget> Targets,
    IReadOnlyList<KeyValuePair<CliTarget, string>> MinCli,
    IReadOnlyList<string> Scripts);
