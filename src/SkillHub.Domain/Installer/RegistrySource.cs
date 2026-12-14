namespace SkillHub.Domain.Installer;

public enum RegistryAuth
{
    None,
    GitHub,
}

/// <summary>Registry 定義的來源層級（FR-007）：只能是內建、組織或使用者，專案不能定義。</summary>
public enum RegistryOrigin
{
    Builtin,
    Org,
    User,
}

/// <summary>允許清單中的一個 Registry（data-model §2）。</summary>
public sealed record RegistrySource(
    string Name,
    Uri IndexUrl,
    string PackageUrlPrefix,
    IReadOnlyList<string> RedirectHosts,
    RegistryAuth Auth,
    RegistryOrigin DefinedAt)
{
    public const string OfficialName = "official";
    public const string GitHubApiHost = "api.github.com";

    /// <summary>contracts/config-and-network.md §2（2026-12-09 查證，research R3）。</summary>
    public static RegistrySource Official { get; } = new(
        OfficialName,
        new Uri("https://github.com/blackbryant/skillhub/releases/download/registry-index/index.json"),
        "https://github.com/blackbryant/skillhub/releases/download/",
        ["release-assets.githubusercontent.com", "objects.githubusercontent.com"],
        RegistryAuth.None,
        RegistryOrigin.Builtin);

    /// <summary>index、套件前綴、轉址主機，<c>auth: github</c> 時加上 <c>api.github.com</c>（data-model §2）。</summary>
    public IReadOnlySet<string> AllowedHosts
    {
        get
        {
            var hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { IndexUrl.Host };
            if (Uri.TryCreate(PackageUrlPrefix, UriKind.Absolute, out var prefix))
            {
                hosts.Add(prefix.Host);
            }

            hosts.UnionWith(RedirectHosts);
            if (Auth == RegistryAuth.GitHub)
            {
                hosts.Add(GitHubApiHost);
            }

            return hosts;
        }
    }

    /// <summary>
    /// 快取資料夾名稱（contracts/config-and-network.md §5）：名稱中的 <c>[a-z0-9-]</c>＋<c>-</c>＋<c>sha256(indexUrl)</c> 前 12 碼。
    /// </summary>
    public string CacheKey
    {
        get
        {
            var safe = new string(Name.Where(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-').ToArray());
            var hash = Sha256Hex.Of(System.Text.Encoding.UTF8.GetBytes(IndexUrl.AbsoluteUri))[..12];
            return $"{safe}-{hash}";
        }
    }
}
