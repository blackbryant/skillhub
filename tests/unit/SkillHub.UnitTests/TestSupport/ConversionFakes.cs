using System.Text;
using SkillHub.Application;
using SkillHub.Application.Conversion;
using SkillHub.Application.Conversion.Ports;
using SkillHub.Application.Ports;
using SkillHub.Domain.Conversion;
using SkillHub.Domain.Model;
using SkillHub.Infrastructure;

namespace SkillHub.UnitTests.TestSupport;

/// <summary>002 use case 測試用的記憶體內 Skill 集合：路徑 → SKILL.md 文字，腳本 → 位元組。</summary>
public sealed class ConversionWorld : ISkillLocator, ISkillDocumentReader, IScriptContentReader, IConversionOutputWriter, IOutputPathGuard
{
    public const string Root = "/skills";
    public const string Out = "/out";

    private readonly Dictionary<string, string> _skills = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> _scripts = new(StringComparer.Ordinal);
    private readonly FileSkillDocumentReader _reader = new();

    public FakeFileSystem FileSystem { get; } = new();

    public List<(IReadOnlyList<ManagedUnit> Units, IReadOnlyList<OutputFile> Files)> Writes { get; } = [];

    public List<string> ScriptReads { get; } = [];

    public WriteOutcome NextOutcome { get; set; } = WriteOutcome.Written;

    public ValidationIssue? GuardIssue { get; set; }

    public HashSet<string> UnreadableScripts { get; } = new(StringComparer.Ordinal);

    public string AddSkill(string folder, string skillMd)
    {
        var directory = $"{Root}/{folder}";
        FileSystem.WithDirectory(directory);
        _skills[$"{directory}/SKILL.md"] = skillMd;
        return $"{directory}/SKILL.md";
    }

    public void AddScript(string folder, string relativePath, byte[] content)
    {
        var directory = $"{Root}/{folder}";
        var parts = relativePath.Split('/');
        for (var i = 1; i < parts.Length; i++)
        {
            FileSystem.WithDirectory(directory + "/" + string.Join('/', parts[..i]));
        }

        FileSystem.WithFile($"{directory}/{relativePath}");
        _scripts[$"{directory}/{relativePath}"] = content;
    }

    public ConvertSkillsUseCase UseCase() => new(this, this, FileSystem, this, this, this);

    public Task<ConversionReport> RunAsync(IReadOnlyList<CliTarget>? targets = null) =>
        UseCase().ExecuteAsync(new ConversionRequest(Root, Out, targets), CancellationToken.None);

    public Task<LocateResult> LocateAsync(string path, CancellationToken cancellationToken) =>
        Task.FromResult(new LocateResult(_skills.Keys.Order(StringComparer.Ordinal).Select(p => new SkillSource(p, p[..p.LastIndexOf('/')])).ToList()));

    public Task<DocumentReadResult> ReadAsync(SkillSource source, CancellationToken cancellationToken) =>
        Task.FromResult(Read(Encoding.UTF8.GetBytes(_skills[source.Path])));

    public DocumentReadResult Read(byte[] content) => _reader.Read(content);

    public Task<byte[]> ReadAsync(SkillSource source, string relativePath, CancellationToken cancellationToken)
    {
        var path = $"{source.SkillDirectory}/{relativePath}";
        ScriptReads.Add(path);
        if (UnreadableScripts.Contains(path))
        {
            throw new IOException("locked");
        }

        return Task.FromResult(_scripts[path]);
    }

    public Task<WriteOutcome> WriteAsync(string outputDirectory, IReadOnlyList<ManagedUnit> units, IReadOnlyList<OutputFile> files, CancellationToken cancellationToken)
    {
        Writes.Add((units, files));
        return Task.FromResult(NextOutcome);
    }

    public ValidationIssue? Check(string sourcePath, string outputDirectory) => GuardIssue;

    public static string Skill(string name, string targets = "[claude, codex, antigravity]", string extra = "", string body = "# 指令\n內容\n") =>
        $"---\nname: {name}\nversion: 1.0.0\ndescription: {name} 的說明\nowner: \"@example-org/dev-team-a\"\ntargets: {targets}\n{extra}---\n{body}";
}
