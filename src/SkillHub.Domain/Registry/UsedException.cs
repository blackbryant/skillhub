namespace SkillHub.Domain.Registry;

/// <summary>被採用的危險指令例外（schema <c>exceptionsUsed</c>）。<see cref="Line"/> 是例外清單登記的內容，不是機密。</summary>
public sealed record UsedException(string File, string Line, int LineNumber, IReadOnlyList<string> Rules, string Reason);
