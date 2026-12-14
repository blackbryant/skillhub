using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SkillHub.Domain.Installer;
using SkillHub.Domain.Installer.Lock;
using SkillHub.Domain.Model;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Domain.Installer;

// 004 T013：contracts/lock-file.md 範例往返；排序；SH-E015 的各種原因；lockVersion 1.1 寬鬆讀取（QA F3）
public class LockFileTests
{
    private static readonly string H1 = new('1', 64);
    private static readonly string H2 = new('2', 64);
    private static readonly string H3 = new('3', 64);

    /// <summary>contracts/lock-file.md 的範例，<c>&lt;64 hex&gt;</c> 換成合法值、改為寫出時的格式（每個屬性一行）。</summary>
    private static string ContractExample()
    {
        var md = File.ReadAllText(RepoPaths.Combine("specs", "004-cli-installer", "contracts", "lock-file.md"));
        var json = Regex.Match(md, "```json\\s*(\\{.*?\\})\\s*```", RegexOptions.Singleline).Groups[1].Value;
        var n = 0;
        return Regex.Replace(json, "<64 hex>", _ => new string("123456789"[n++ % 9], 64));
    }

    private static string Canonical(string json) => Encoding.UTF8.GetString(LockFileWriter.Write(LockFileReader.Read(Encoding.UTF8.GetBytes(json)).Lock!));

    private static LockReadResult Read(string json) => LockFileReader.Read(Encoding.UTF8.GetBytes(json));

    private static string Minimal(string installations, string root = "", string skill = "") => $$"""
        {
          "lockVersion": "1.0", {{root}}
          "createdDirectories": [],
          "skills": [ { "name": "pr-check", {{skill}} "installations": [ {{installations}} ] } ]
        }
        """;

    private static string Native(string cli, string version = "1.2.0", string folder = ".agents/skills/pr-check", string hash = "", string extra = "") => $$"""
        { "cli": "{{cli}}", "mode": "native", "version": "{{version}}", "registry": "https://github.com/blackbryant/skillhub/releases/download/registry-index/index.json",
          "packageSha256": "{{H1}}", "minCli": null, "installedAt": "2026-12-09T20:15:00+08:00", {{extra}}
          "files": [ { "path": "{{folder}}/SKILL.md", "sha256": "{{(hash.Length == 0 ? H2 : hash)}}" } ] }
        """;

    [Fact]
    public void Contract_example_reads_and_round_trips_byte_for_byte()
    {
        var example = ContractExample();
        var result = Read(example);
        Assert.True(result.IsValid, result.Error);
        Assert.False(result.IsNewerMinor);

        var first = LockFileWriter.Write(result.Lock!);
        var second = LockFileWriter.Write(LockFileReader.Read(first).Lock!);

        Assert.Equal(first, second);
        var text = Encoding.UTF8.GetString(first);
        Assert.False(first.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }));
        Assert.DoesNotContain('\r', text);
        Assert.EndsWith("}\n", text, StringComparison.Ordinal);
        Assert.StartsWith("{\n  \"lockVersion\": \"1.0\",\n  \"createdDirectories\": [\n    \".claude\",", text, StringComparison.Ordinal);
        // 語意與範例相同
        Assert.Equal(JsonNormalize(example), JsonNormalize(text));
    }

    [Fact]
    public void Writer_sorts_skills_installations_files_and_directories()
    {
        var file = new InstalledFile(".claude/skills/a/z.md", H1);
        var lockFile = LockFile.Empty
            .Upsert("b", Inst(CliTarget.Claude, "b"))
            .Upsert("a", Inst(CliTarget.Codex, "a"))
            .Upsert("a", Inst(CliTarget.Claude, "a") with { Files = [file, new InstalledFile(".claude/skills/a/SKILL.md", H2)] })
            .WithCreatedDirectories([".claude/skills", ".claude", ".claude/skills"]);

        var json = JsonDocument.Parse(LockFileWriter.Write(lockFile)).RootElement;

        Assert.Equal([".claude", ".claude/skills"], json.GetProperty("createdDirectories").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(["a", "b"], json.GetProperty("skills").EnumerateArray().Select(s => s.GetProperty("name").GetString()));
        var a = json.GetProperty("skills")[0].GetProperty("installations");
        Assert.Equal(["claude", "codex"], a.EnumerateArray().Select(i => i.GetProperty("cli").GetString()));
        Assert.Equal([".claude/skills/a/SKILL.md", ".claude/skills/a/z.md"], a[0].GetProperty("files").EnumerateArray().Select(f => f.GetProperty("path").GetString()));
    }

    [Fact]
    public void Unsorted_input_is_not_corrupt_and_is_sorted_when_written()
    {
        var json = Minimal(Native("codex") + "," + Native("antigravity")).Replace("\"createdDirectories\": []", "\"createdDirectories\": [\".agents/skills\", \".agents\"]", StringComparison.Ordinal);

        var result = Read(json);

        Assert.True(result.IsValid, result.Error);
        Assert.Contains("\".agents\",\n    \".agents/skills\"", Encoding.UTF8.GetString(LockFileWriter.Write(result.Lock!)), StringComparison.Ordinal);
    }

    [Fact]
    public void Agents_md_is_omitted_without_agents_md_installations()
    {
        var lockFile = LockFile.Empty.Upsert("a", Inst(CliTarget.Claude, "a")) with { AgentsMd = new AgentsMdState(true) };

        Assert.DoesNotContain("agentsMd", Encoding.UTF8.GetString(LockFileWriter.Write(lockFile)), StringComparison.Ordinal);
    }

    [Fact]
    public void Unparseable_reports_line_number()
    {
        var result = Read("{\n  \"lockVersion\": \"1.0\",\n  oops\n}");

        Assert.False(result.IsValid);
        Assert.Contains("第 3 行", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Non_utf8_is_invalid() => Assert.False(LockFileReader.Read([0xFF, 0xFE, 0x41]).IsValid);

    [Theory]
    [InlineData("\"mode\": \"native\"", "\"mode\": \"fallback\"")]
    [InlineData("\"cli\": \"codex\"", "\"cli\": \"cursor\"")]
    [InlineData("\"version\": \"1.2.0\"", "\"version\": \"1.2\"")]
    [InlineData("\"minCli\": null,", "")]
    [InlineData("\"installedAt\": \"2026-12-09T20:15:00+08:00\"", "\"installedAt\": \"2026-12-09 20:15\"")]
    [InlineData("\"packageSha256\": \"" + "1111111111111111111111111111111111111111111111111111111111111111" + "\"", "\"packageSha256\": \"XYZ\"")]
    [InlineData("\"name\": \"pr-check\",", "\"name\": 3,")]
    [InlineData("\"createdDirectories\": [],", "\"createdDirectories\": {},")]
    public void Schema_violations_are_invalid(string from, string to)
    {
        var json = Minimal(Native("codex"));
        var index = json.IndexOf(from, StringComparison.Ordinal);
        Assert.True(index >= 0, from);

        Assert.False(Read(json[..index] + to + json[(index + from.Length)..]).IsValid);
    }

    [Theory]
    [InlineData(".agents/skills/pr-check/../../x")]
    [InlineData(".git/hooks/pre-commit")]
    [InlineData("/etc/passwd")]
    [InlineData("C:/x")]
    [InlineData(".agents\\skills")]
    [InlineData("a//b")]
    public void Bad_paths_are_invalid(string path)
    {
        Assert.False(LockFileReader.IsValidRelativePath(path));
        Assert.False(Read(Minimal(Native("codex")).Replace(".agents/skills/pr-check/SKILL.md", path, StringComparison.Ordinal)).IsValid);
    }

    [Fact]
    public void Codex_and_antigravity_with_different_versions_are_invalid() =>
        Assert.Contains("版本不同", Read(Minimal(Native("codex") + "," + Native("antigravity", "1.3.0"))).Error, StringComparison.Ordinal);

    [Fact]
    public void Codex_and_antigravity_with_different_files_are_invalid() =>
        Assert.Contains("檔案不同", Read(Minimal(Native("codex") + "," + Native("antigravity", hash: H3))).Error, StringComparison.Ordinal);

    [Fact]
    public void Same_path_in_two_skills_is_invalid()
    {
        var json = $$"""
            { "lockVersion": "1.0", "createdDirectories": [], "skills": [
              { "name": "a", "installations": [ {{Native("claude", folder: ".claude/skills/a")}} ] },
              { "name": "b", "installations": [ {{Native("claude", folder: ".claude/skills/a")}} ] } ] }
            """;

        Assert.False(Read(json).IsValid);
    }

    [Fact]
    public void Native_files_outside_the_skill_folder_are_invalid() =>
        Assert.False(Read(Minimal(Native("claude", folder: ".claude/skills/other"))).IsValid);

    [Theory]
    [InlineData("2.0")]
    [InlineData("0.9")]
    [InlineData("1")]
    [InlineData("1.x")]
    [InlineData("1.01")]
    [InlineData("01.0")]
    [InlineData("1.")]
    [InlineData("1.0.0")]
    public void Unsupported_lock_version_is_invalid(string version) =>
        Assert.False(Read(Minimal(Native("claude", folder: ".claude/skills/pr-check")).Replace("\"1.0\"", $"\"{version}\"", StringComparison.Ordinal)).IsValid);

    [Fact]
    public void Version_1_0_with_unknown_fields_is_invalid()
    {
        Assert.False(Read(Minimal(Native("claude", folder: ".claude/skills/pr-check"), root: "\"future\": 1,")).IsValid);
        Assert.False(Read(Minimal(Native("claude", folder: ".claude/skills/pr-check"), skill: "\"future\": 1,")).IsValid);
        Assert.False(Read(Minimal(Native("claude", folder: ".claude/skills/pr-check", extra: "\"future\": 1,"))).IsValid);
    }

    [Fact]
    public void Version_1_1_with_unknown_fields_at_every_level_is_read_leniently()
    {
        var json = Minimal(Native("claude", folder: ".claude/skills/pr-check", extra: "\"signature\": \"x\","), root: "\"future\": { \"a\": 1 },", skill: "\"tags\": [],")
            .Replace("\"1.0\"", "\"1.1\"", StringComparison.Ordinal)
            .Replace("\"sha256\": \"" + H2 + "\"", "\"sha256\": \"" + H2 + "\", \"mtime\": 1", StringComparison.Ordinal);

        var result = Read(json);

        Assert.True(result.IsValid, result.Error);
        Assert.True(result.IsNewerMinor);
        Assert.Equal("1.2.0", result.Lock!.Find("pr-check", CliTarget.Claude)!.Version.ToString());
    }

    [Fact]
    public void Version_1_1_still_checks_known_fields() =>
        Assert.False(Read(Minimal(Native("claude", folder: ".claude/skills/pr-check")).Replace("\"1.0\"", "\"1.1\"", StringComparison.Ordinal).Replace("\"native\"", "\"other\"", StringComparison.Ordinal)).IsValid);

    [Fact]
    public void Ref_count_and_remove()
    {
        var shared = new InstalledFile(".agents/skills/a/SKILL.md", H1);
        var lockFile = LockFile.Empty
            .Upsert("a", Inst(CliTarget.Codex, "a") with { Files = [shared] })
            .Upsert("a", Inst(CliTarget.Antigravity, "a") with { Files = [shared] });

        Assert.Equal(2, lockFile.RefCount(shared.Path));
        var removed = lockFile.Remove("a", CliTarget.Codex);
        Assert.Equal(1, removed.RefCount(shared.Path));
        Assert.True(removed.Remove("a", CliTarget.Antigravity).IsEmpty);
    }

    [Fact]
    public void Installed_at_is_local_time_to_the_second_with_offset() =>
        Assert.Equal("2026-12-09T20:15:00+08:00", LockFileWriter.FormatInstalledAt(new DateTimeOffset(2026, 12, 9, 20, 15, 0, 123, TimeSpan.FromHours(8))));

    private static Installation Inst(CliTarget cli, string skill) => new(
        cli,
        InstallMode.Native,
        Catalogs.S("1.0.0"),
        "https://github.com/blackbryant/skillhub/releases/download/registry-index/index.json",
        H1,
        null,
        "2026-12-09T20:15:00+08:00",
        [new InstalledFile(ManagedScope.SkillFolder(cli, skill) + "SKILL.md", H2)],
        null);

    private static string JsonNormalize(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return JsonSerializer.Serialize(doc.RootElement);
    }
}

// 004 T013：序列化結果的屬性與 contracts/lock-file.schema.json 的 properties／required 一致
public class LockFileSchemaSyncTests
{
    private static readonly JsonElement Schema = JsonDocument.Parse(File.ReadAllText(RepoPaths.Combine("specs", "004-cli-installer", "contracts", "lock-file.schema.json"))).RootElement;

    private static readonly JsonElement Written = JsonDocument.Parse(LockFileWriter.Write(
        LockFile.Empty
            .Upsert("pr-check", new Installation(CliTarget.Claude, InstallMode.Native, Catalogs.S("1.0.0"), "https://x/index.json", new string('a', 64), "2.0", "2026-12-09T20:15:00+08:00", [new InstalledFile(".claude/skills/pr-check/SKILL.md", new string('b', 64))], null))
            .Upsert("pr-check", new Installation(CliTarget.Codex, InstallMode.AgentsMd, Catalogs.S("1.0.0"), "https://x/index.json", new string('a', 64), null, "2026-12-09T20:15:00+08:00", [], new AgentsMdBlockRecord(new string('c', 64), true)))
            with { AgentsMd = new AgentsMdState(false) })).RootElement;

    private static JsonElement Resolve(JsonElement schema)
    {
        while (schema.TryGetProperty("$ref", out var reference))
        {
            schema = Schema.GetProperty("$defs").GetProperty(reference.GetString()!.Replace("#/$defs/", "", StringComparison.Ordinal));
        }

        return schema;
    }

    private static IEnumerable<string> Properties(JsonElement schema) => Resolve(schema).GetProperty("properties").EnumerateObject().Select(p => p.Name);

    private static IEnumerable<string> Required(JsonElement schema) => Resolve(schema).GetProperty("required").EnumerateArray().Select(r => r.GetString()!);

    private static JsonElement Sub(JsonElement schema, string property)
    {
        var s = Resolve(schema).GetProperty("properties").GetProperty(property);
        s = Resolve(s);
        return s.TryGetProperty("items", out var items) ? Resolve(items) : s;
    }

    private static void AssertSync(JsonElement schema, IEnumerable<JsonElement> instances, string[] optional)
    {
        var written = instances.SelectMany(i => i.EnumerateObject().Select(p => p.Name)).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(Properties(schema).Order(StringComparer.Ordinal), written.Order(StringComparer.Ordinal));
        Assert.Equal(Properties(schema).Except(optional).Order(StringComparer.Ordinal), Required(schema).Order(StringComparer.Ordinal));
        foreach (var instance in instances)
        {
            Assert.All(Required(schema), r => Assert.True(instance.TryGetProperty(r, out _), r));
        }
    }

    [Fact]
    public void Root_properties_match() => AssertSync(Schema, [Written], ["agentsMd"]);

    [Fact]
    public void Skill_properties_match() =>
        AssertSync(Sub(Schema, "skills"), Written.GetProperty("skills").EnumerateArray(), []);

    [Fact]
    public void Installation_properties_match() =>
        AssertSync(Sub(Sub(Schema, "skills"), "installations"), Written.GetProperty("skills")[0].GetProperty("installations").EnumerateArray(), ["agentsMdBlock"]);

    [Fact]
    public void Writer_output_validates_against_schema_shape()
    {
        Assert.Equal(["createdBySkillHub"], Properties(Sub(Schema, "agentsMd")));
        Assert.Equal(["path", "sha256"], Properties(Sub(Sub(Sub(Schema, "skills"), "installations"), "files")).Order(StringComparer.Ordinal));
        Assert.Equal(["separatorAdded", "sha256"], Properties(Sub(Sub(Sub(Schema, "skills"), "installations"), "agentsMdBlock")).Order(StringComparer.Ordinal));
    }
}
