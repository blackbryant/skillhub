using SkillHub.Application;
using SkillHub.Application.Conversion.Ports;

namespace SkillHub.Infrastructure.Conversion;

/// <summary>讀附帶腳本的位元組原樣（不改換行、不改編碼）；符號連結讀目標內容（contracts/output-formats.md 共通規則）。只讀取，不執行。</summary>
public sealed class ScriptContentReader : IScriptContentReader
{
    public Task<byte[]> ReadAsync(SkillSource source, string relativePath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        var path = Path.Combine([source.SkillDirectory, .. relativePath.Split('/')]);
        return File.ReadAllBytesAsync(path, cancellationToken);
    }
}
