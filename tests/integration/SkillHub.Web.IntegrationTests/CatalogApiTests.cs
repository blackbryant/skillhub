using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SkillHub.Application;
using SkillHub.Application.Ports;
using SkillHub.Web.IntegrationTests.Support;

namespace SkillHub.Web.IntegrationTests;

// 006 T026：GET /api/skills（US1、FR-002、contracts/web-api.md）
public sealed class CatalogApiTests : IDisposable
{
    private readonly TempSkillsRoot _root = new();

    public void Dispose() => _root.Dispose();

    private static async Task<JsonElement> Catalog(string skillsRoot)
    {
        using var factory = new WebAppFactory(skillsRoot);
        return await factory.GetJsonAsync("/api/skills");
    }

    private static JsonElement[] Skills(JsonElement catalog) => catalog.GetProperty("skills").EnumerateArray().ToArray();

    private static JsonElement ByPath(JsonElement catalog, string path) => Skills(catalog).Single(s => s.GetProperty("path").GetString() == path);

    [Fact]
    public async Task Seed_samples_all_pass_with_display_fields()
    {
        var catalog = await Catalog(WebAppFactory.Fx("seed"));

        Assert.True(catalog.GetProperty("skillsRootExists").GetBoolean());
        Assert.Equal(Path.GetFullPath(WebAppFactory.Fx("seed")), catalog.GetProperty("skillsRoot").GetString());
        Assert.Equal(["gherkin-to-tests/SKILL.md", "log-redact/SKILL.md", "pr-check/SKILL.md"], Skills(catalog).Select(s => s.GetProperty("path").GetString()));
        Assert.All(Skills(catalog), s =>
        {
            Assert.True(s.GetProperty("passed").GetBoolean());
            Assert.Equal(0, s.GetProperty("errorCount").GetInt32());
            Assert.False(s.GetProperty("hasDuplicateName").GetBoolean());
        });

        var display = ByPath(catalog, "pr-check/SKILL.md").GetProperty("display");
        Assert.Equal("pr-check", display.GetProperty("name").GetString());
        Assert.False(string.IsNullOrEmpty(display.GetProperty("version").GetString()));
        Assert.False(string.IsNullOrEmpty(display.GetProperty("description").GetString()));
        Assert.StartsWith("@example-org/", display.GetProperty("owner").GetString());
        Assert.NotEmpty(display.GetProperty("targets").EnumerateArray());
        Assert.All(display.GetProperty("targets").EnumerateArray(), t => Assert.Contains(t.GetString(), new[] { "claude", "codex", "antigravity" }));
    }

    [Fact]
    public async Task Summary_has_exactly_the_contract_fields()
    {
        var summary = Skills(await Catalog(WebAppFactory.Fx("seed")))[0];

        Assert.Equal(
            ["display", "errorCount", "hasDuplicateName", "passed", "path", "warningCount"],
            summary.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(
            ["description", "name", "owner", "targets", "version"],
            summary.GetProperty("display").EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Failed_skill_is_listed_with_its_error_count()
    {
        _root.CopyFrom(WebAppFactory.Fx("seed"), "").CopyFrom(WebAppFactory.Fx("invalid", "missing-owner"), "missing-owner");

        var catalog = await Catalog(_root.Path);

        Assert.Equal(4, Skills(catalog).Length);
        var failed = ByPath(catalog, "missing-owner/SKILL.md");
        Assert.False(failed.GetProperty("passed").GetBoolean());
        Assert.Equal(1, failed.GetProperty("errorCount").GetInt32());
        Assert.Equal(3, Skills(catalog).Count(s => s.GetProperty("passed").GetBoolean()));
    }

    [Fact]
    public async Task Skill_without_a_readable_name_has_null_display_fields()
    {
        _root.CopyFrom(WebAppFactory.Fx("invalid", "broken-yaml"), "broken-yaml");

        var display = ByPath(await Catalog(_root.Path), "broken-yaml/SKILL.md").GetProperty("display");

        Assert.Equal(JsonValueKind.Null, display.GetProperty("name").ValueKind);
        Assert.Equal(JsonValueKind.Null, display.GetProperty("owner").ValueKind);
        Assert.Empty(display.GetProperty("targets").EnumerateArray());
    }

    [Fact]
    public async Task Empty_folder_has_no_skills()
    {
        var catalog = await Catalog(_root.Path);

        Assert.True(catalog.GetProperty("skillsRootExists").GetBoolean());
        Assert.Empty(Skills(catalog));
    }

    [Fact]
    public async Task Missing_folder_is_reported_not_an_error()
    {
        var missing = Path.Combine(_root.Path, "does-not-exist");
        using var factory = new WebAppFactory(missing);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/skills");
        var catalog = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(catalog.GetProperty("skillsRootExists").GetBoolean());
        Assert.Empty(Skills(catalog));
    }

    [Fact]
    public async Task Duplicate_names_are_flagged_on_both()
    {
        var catalog = await Catalog(WebAppFactory.OwnFixture("duplicate-names"));

        Assert.Equal(2, Skills(catalog).Length);
        Assert.All(Skills(catalog), s =>
        {
            Assert.True(s.GetProperty("passed").GetBoolean());
            Assert.Equal(1, s.GetProperty("warningCount").GetInt32());
            Assert.True(s.GetProperty("hasDuplicateName").GetBoolean());
        });
    }

    [Fact]
    public async Task Only_duplicates_are_flagged()
    {
        _root.CopyFrom(WebAppFactory.OwnFixture("duplicate-names"), "").AddSkill("solo", TempSkillsRoot.ValidSkill("solo"));

        var catalog = await Catalog(_root.Path);

        Assert.False(ByPath(catalog, "solo/SKILL.md").GetProperty("hasDuplicateName").GetBoolean());
        Assert.Equal(2, Skills(catalog).Count(s => s.GetProperty("hasDuplicateName").GetBoolean()));
    }

    [Fact]
    public async Task Reflects_file_changes_between_requests()
    {
        _root.AddSkill("demo", "---\nname: demo\nversion: 1.0.0\ndescription: 說明\ntargets: [claude]\n---\n內容\n");
        using var factory = new WebAppFactory(_root.Path);

        var before = await factory.GetJsonAsync("/api/skills");
        _root.AddSkill("demo", TempSkillsRoot.ValidSkill("demo"));
        var after = await factory.GetJsonAsync("/api/skills");

        Assert.False(ByPath(before, "demo/SKILL.md").GetProperty("passed").GetBoolean());
        Assert.True(ByPath(after, "demo/SKILL.md").GetProperty("passed").GetBoolean());
    }

    [Fact]
    public async Task Skips_git_build_and_node_modules_folders()
    {
        _root.AddSkill("ok", TempSkillsRoot.ValidSkill("ok"))
            .AddSkill(".git/hooks", TempSkillsRoot.ValidSkill("hidden-a"))
            .AddSkill("node_modules/pkg", TempSkillsRoot.ValidSkill("hidden-b"))
            .AddSkill("tool/bin", TempSkillsRoot.ValidSkill("hidden-c"))
            .AddSkill("tool/obj", TempSkillsRoot.ValidSkill("hidden-d"))
            .AddFile("no-skill-here/README.md", "# 沒有 SKILL.md");

        var catalog = await Catalog(_root.Path);

        Assert.Equal(["ok/SKILL.md"], Skills(catalog).Select(s => s.GetProperty("path").GetString()));
    }

    // 由 T011 移來：服務丟出例外 → 500 SH-E299，回應不含例外細節
    private sealed class ThrowingLocator : ISkillLocator
    {
        public Task<LocateResult> LocateAsync(string path, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("boom-secret-detail");
    }

    [Fact]
    public async Task Unexpected_failure_is_500_sh_e299_without_details()
    {
        _root.AddSkill("ok", TempSkillsRoot.ValidSkill("ok"));
        using var factory = new WebAppFactory(_root.Path, services => services.AddSingleton<ISkillLocator, ThrowingLocator>());
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/skills");
        var text = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("SH-E299", JsonDocument.Parse(text).RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.DoesNotContain("boom-secret-detail", text);
        Assert.DoesNotContain("InvalidOperationException", text);
        Assert.DoesNotContain(" at ", text);
        Assert.True(response.Headers.Contains("Content-Security-Policy"));
    }
}
