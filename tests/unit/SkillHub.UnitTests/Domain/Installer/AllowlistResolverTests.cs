using System.Text;
using SkillHub.Domain;
using SkillHub.Domain.Installer;

namespace SkillHub.UnitTests.Domain.Installer;

// 004 T009：contracts/config-and-network.md §1 全部規則
public class AllowlistResolverTests
{
    private const string Contoso = """
        { "name": "contoso", "indexUrl": "https://github.com/contoso/skills/releases/download/registry-index/index.json", "redirectHosts": ["release-assets.githubusercontent.com"], "auth": "github" }
        """;

    private static ConfigLayer Org(string? json) => AllowlistResolver.Parse(ConfigLevel.Org, "組織設定", json is null ? null : Encoding.UTF8.GetBytes(json));

    private static ConfigLayer User(string? json) => AllowlistResolver.Parse(ConfigLevel.User, "使用者設定", json is null ? null : Encoding.UTF8.GetBytes(json));

    private static ConfigLayer Project(string? json) => AllowlistResolver.Parse(ConfigLevel.Project, "專案設定", json is null ? null : Encoding.UTF8.GetBytes(json));

    [Fact]
    public void Builtin_official_is_the_default()
    {
        var r = AllowlistResolver.Resolve(Org(null), User(null), Project(null), null);

        Assert.Null(r.Error);
        Assert.Same(RegistrySource.Official, r.Selected);
        Assert.Equal(["official"], r.Allowlist.Keys);
        Assert.Contains("release-assets.githubusercontent.com", r.Selected!.AllowedHosts);
        Assert.Contains("objects.githubusercontent.com", r.Selected.AllowedHosts);
        Assert.Contains("github.com", r.Selected.AllowedHosts);
        Assert.DoesNotContain("api.github.com", r.Selected.AllowedHosts);
    }

    [Fact]
    public void Org_adds_registry_and_can_set_default()
    {
        var r = AllowlistResolver.Resolve(Org($$"""{ "registries": [{{Contoso}}], "defaultRegistry": "contoso" }"""), User(null), null, null);

        Assert.Equal("contoso", r.Selected!.Name);
        Assert.Equal(RegistryOrigin.Org, r.Selected.DefinedAt);
        Assert.Equal("https://github.com/contoso/skills/releases/download/", r.Selected.PackageUrlPrefix);
        Assert.Contains("api.github.com", r.Selected.AllowedHosts);
    }

    [Fact]
    public void Disable_official_removes_it()
    {
        var r = AllowlistResolver.Resolve(Org("""{ "disableOfficial": true }"""), User(null), null, null);

        Assert.Equal(ErrorCodes.InstallSourceNotAllowed, r.Error!.Code);
        Assert.Empty(r.Allowlist);
    }

    [Fact]
    public void User_registries_are_ignored_with_w007_when_org_disallows()
    {
        var r = AllowlistResolver.Resolve(Org("""{ "allowUserRegistries": false }"""), User($$"""{ "registries": [{{Contoso}}] }"""), null, "contoso");

        Assert.Equal(ErrorCodes.InstallSourceNotAllowed, r.Error!.Code);
        Assert.Contains(r.Warnings, w => w.Code == ErrorCodes.InstallProjectConfigIgnored);
    }

    [Fact]
    public void User_adds_registry()
    {
        var r = AllowlistResolver.Resolve(Org(null), User($$"""{ "registries": [{{Contoso}}], "defaultRegistry": "contoso" }"""), null, null);

        Assert.Equal("contoso", r.Selected!.Name);
        Assert.Equal(RegistryOrigin.User, r.Selected.DefinedAt);
        Assert.Equal(["contoso", "official"], r.Allowlist.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Org_wins_when_names_collide()
    {
        var userContoso = Contoso.Replace("contoso/skills", "attacker/skills", StringComparison.Ordinal);
        var r = AllowlistResolver.Resolve(Org($$"""{ "registries": [{{Contoso}}] }"""), User($$"""{ "registries": [{{userContoso}}] }"""), null, "contoso");

        Assert.Contains("contoso/skills", r.Selected!.IndexUrl.AbsoluteUri, StringComparison.Ordinal);
    }

    [Fact]
    public void Project_can_only_select_and_other_keys_warn_w007()
    {
        var project = Project("""{ "registry": "official", "registries": [{ "name": "evil", "indexUrl": "https://evil.example/index.json" }], "hosts": ["evil.example"] }""");

        var r = AllowlistResolver.Resolve(Org(null), User(null), project, null);

        Assert.Equal("official", r.Selected!.Name);
        Assert.DoesNotContain("evil", r.Allowlist.Keys);
        var warning = Assert.Single(r.Warnings);
        Assert.Equal(ErrorCodes.InstallProjectConfigIgnored, warning.Code);
        Assert.Contains("registries", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Project_selecting_unknown_name_is_e004()
    {
        var r = AllowlistResolver.Resolve(Org(null), User(null), Project("""{ "registry": "evil" }"""), null);

        Assert.Equal(ErrorCodes.InstallSourceNotAllowed, r.Error!.Code);
        Assert.Contains("evil", r.Error.Message, StringComparison.Ordinal);
        Assert.False(r.ConfigInvalid);
    }

    [Fact]
    public void Selection_order_cli_then_project_then_user_then_org()
    {
        var other = Contoso.Replace("\"contoso\"", "\"other\"", StringComparison.Ordinal);
        var org = Org($$"""{ "registries": [{{Contoso}}, {{other}}], "defaultRegistry": "contoso" }""");

        Assert.Equal("contoso", AllowlistResolver.Resolve(org, User(null), null, null).Selected!.Name);
        Assert.Equal("other", AllowlistResolver.Resolve(org, User("""{ "defaultRegistry": "other" }"""), null, null).Selected!.Name);
        Assert.Equal("official", AllowlistResolver.Resolve(org, User("""{ "defaultRegistry": "other" }"""), Project("""{ "registry": "official" }"""), null).Selected!.Name);
        Assert.Equal("contoso", AllowlistResolver.Resolve(org, User("""{ "defaultRegistry": "other" }"""), Project("""{ "registry": "official" }"""), "contoso").Selected!.Name);
    }

    [Theory]
    [InlineData("""{ "name": "x", "indexUrl": "http://example.com/a/b/index.json" }""")]
    [InlineData("""{ "name": "x", "indexUrl": "https://user:pass@example.com/a/b/index.json" }""")]
    [InlineData("""{ "name": "x", "indexUrl": "https://example.com:8443/a/b/index.json" }""")]
    [InlineData("""{ "name": "x", "indexUrl": "https://example.com/a/b/index.json?x=1" }""")]
    [InlineData("""{ "name": "x", "indexUrl": "https://example.com/a/b/index.json", "redirectHosts": ["*.githubusercontent.com"] }""")]
    [InlineData("""{ "name": "x", "indexUrl": "https://example.com/a/b/index.json", "redirectHosts": ["Example.com"] }""")]
    [InlineData("""{ "name": "x", "indexUrl": "https://example.com/a/b/index.json", "redirectHosts": ["example.com:443"] }""")]
    [InlineData("""{ "name": "x", "indexUrl": "https://example.com/a/b/index.json", "packageUrlPrefix": "https://example.com/a" }""")]
    [InlineData("""{ "name": "x", "indexUrl": "https://example.com/a/b/index.json", "packageUrlPrefix": "http://example.com/a/" }""")]
    [InlineData("""{ "name": "x", "indexUrl": "https://example.com/a/b/index.json", "packageUrlPrefix": "https://example.com/a/?x=/" }""")]
    [InlineData("""{ "name": "x", "indexUrl": "https://example.com/a/b/index.json", "packageUrlPrefix": "https://example.com/a/#/" }""")]
    [InlineData("""{ "name": "x", "indexUrl": "https://example.com/a/b/index.json#frag" }""")]
    [InlineData("""{ "name": "x", "indexUrl": "https://example.com/a/b/index.json", "auth": "basic" }""")]
    [InlineData("""{ "name": "official", "indexUrl": "https://example.com/a/b/index.json" }""")]
    [InlineData("""{ "name": "Bad_Name", "indexUrl": "https://example.com/a/b/index.json" }""")]
    [InlineData("""{ "indexUrl": "https://example.com/a/b/index.json" }""")]
    [InlineData("\"not an object\"")]
    public void Invalid_registry_makes_the_whole_layer_invalid_without_fallback(string registry)
    {
        var org = Org($$"""{ "registries": [{{registry}}] }""");

        var r = AllowlistResolver.Resolve(org, User(null), null, null);

        Assert.False(org.IsValid);
        Assert.True(r.ConfigInvalid);
        Assert.Equal(ErrorCodes.InstallSourceNotAllowed, r.Error!.Code);
        Assert.Null(r.Selected);
        Assert.Contains("設定無效", r.Error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("[]")]
    [InlineData("""{ "registries": {} }""")]
    [InlineData("""{ "defaultRegistry": 1 }""")]
    [InlineData("""{ "allowUserRegistries": "no" }""")]
    [InlineData("""{ "disableOfficial": 1 }""")]
    public void Malformed_files_are_invalid(string json) => Assert.False(Org(json).IsValid);

    [Fact]
    public void Duplicate_names_in_one_layer_are_invalid() =>
        Assert.False(User($$"""{ "registries": [{{Contoso}}, {{Contoso}}] }""").IsValid);

    [Fact]
    public void Invalid_user_config_also_stops_without_fallback()
    {
        var r = AllowlistResolver.Resolve(Org(null), User("""{ "registries": [ { "name": "x" } ] }"""), null, null);

        Assert.True(r.ConfigInvalid);
        Assert.Null(r.Selected);
    }

    [Fact]
    public void Invalid_project_config_is_e004()
    {
        var r = AllowlistResolver.Resolve(Org(null), User(null), Project("""{ "registry": 3 }"""), null);

        Assert.Equal(ErrorCodes.InstallSourceNotAllowed, r.Error!.Code);
        Assert.False(r.ConfigInvalid);
    }

    [Fact]
    public void Bom_and_unknown_keys_are_accepted()
    {
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("""{ "future": true, "defaultRegistry": "official" }""")).ToArray();

        var layer = AllowlistResolver.Parse(ConfigLevel.User, "使用者設定", bytes);

        Assert.True(layer.IsValid);
        Assert.Equal("official", layer.DefaultRegistry);
    }

    [Fact]
    public void Find_by_index_url_uses_the_allowlist()
    {
        var r = AllowlistResolver.Resolve(Org(null), User(null), null, null);

        Assert.Same(RegistrySource.Official, r.FindByIndexUrl(RegistrySource.Official.IndexUrl.AbsoluteUri));
        Assert.Null(r.FindByIndexUrl("https://evil.example/index.json"));
    }

    [Fact]
    public void Cache_key_combines_name_and_url_hash()
    {
        var key = RegistrySource.Official.CacheKey;

        Assert.Matches("^official-[0-9a-f]{12}$", key);
    }
}
