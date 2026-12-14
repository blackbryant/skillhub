using SkillHub.Application.Installer.Ports;

namespace SkillHub.Application.Installer;

/// <summary>依序詢問 Token 來源，第一個有值的為準；後面的來源不會被呼叫（research R6：環境變數優先於 <c>git credential fill</c>）。</summary>
public sealed class GitHubTokenChain(params IGitHubTokenSource[] sources) : IGitHubTokenSource
{
    public async Task<string?> GetTokenAsync(CancellationToken cancellationToken)
    {
        foreach (var source in sources)
        {
            var token = await source.GetTokenAsync(cancellationToken).ConfigureAwait(false);
            if (token is not null)
            {
                return token;
            }
        }

        return null;
    }
}
