using SkillHub.Application.Installer.Ports;

namespace SkillHub.Infrastructure.Installer;

/// <summary>research R6 步驟 1：<c>GH_TOKEN</c> → <c>GITHUB_TOKEN</c>。去掉前後空白；空值或含空白、控制字元的值視為沒有設定（避免標頭注入）。</summary>
public sealed class EnvironmentTokenSource(Func<string, string?> getVariable) : IGitHubTokenSource
{
    public static readonly IReadOnlyList<string> Variables = ["GH_TOKEN", "GITHUB_TOKEN"];

    public Task<string?> GetTokenAsync(CancellationToken cancellationToken)
    {
        foreach (var name in Variables)
        {
            var token = Normalize(getVariable(name));
            if (token is not null)
            {
                return Task.FromResult<string?>(token);
            }
        }

        return Task.FromResult<string?>(null);
    }

    /// <summary>可放進 <c>Authorization</c> 標頭的 Token；不可用時回傳 null。</summary>
    public static string? Normalize(string? value)
    {
        var token = value?.Trim();
        return string.IsNullOrEmpty(token) || token.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c > '~') ? null : token;
    }
}
