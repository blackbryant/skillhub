using SkillHub.Application.Registry.Ports;

namespace SkillHub.Application.Registry;

/// <summary>「main 上」的 commit：CI 的 checkout 有 <c>origin/main</c>；本機演練的暫存 repo 只有 <c>main</c>。</summary>
public static class MainBranch
{
    public static IReadOnlyList<string> DefaultRefs { get; } = ["refs/remotes/origin/main", "refs/heads/main"];

    /// <summary>依序解析 <paramref name="references"/>，第一個存在者為準；都不存在時為 null。</summary>
    public static async Task<string?> ResolveAsync(IGitRepository git, IReadOnlyList<string> references, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(git);
        foreach (var reference in references)
        {
            try
            {
                return await git.ResolveCommitAsync(reference, cancellationToken).ConfigureAwait(false);
            }
            catch (GitCommandException)
            {
                // 試下一個
            }
        }

        return null;
    }
}
