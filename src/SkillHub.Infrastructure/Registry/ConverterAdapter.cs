using SkillHub.Application;
using SkillHub.Application.Conversion;
using SkillHub.Application.Registry;
using SkillHub.Application.Registry.Ports;
using SkillHub.Domain.Model;
using SkillHub.Infrastructure.Conversion;

namespace SkillHub.Infrastructure.Registry;

/// <summary>
/// research R15：把 commit 中的 Skill 資料夾匯出到暫存資料夾，再呼叫 002 <see cref="ConvertSkillsUseCase.ConvertInMemoryAsync"/>。
/// zip 內路徑＝002 輸出的相對路徑（002 output-formats.md：<c>.claude/skills/&lt;name&gt;/…</c>、<c>.agents/skills/&lt;name&gt;/…</c>）。
/// 暫存資料夾用完即刪。
/// </summary>
public sealed class ConverterAdapter(IGitRepository git) : ISkillConverter
{
    public async Task<ConverterOutput> ConvertAsync(string commit, string skillDirectory, CancellationToken cancellationToken)
    {
        var root = Path.Combine(Path.GetTempPath(), "skillhub-publish-" + Guid.NewGuid().ToString("N"));
        try
        {
            // 資料夾名稱保留原名：001 的檢查不看資料夾名稱，但轉換訊息中的路徑會比較好懂
            var folder = Path.Combine(root, skillDirectory.Split('/')[^1]);
            Directory.CreateDirectory(folder);
            foreach (var file in await git.ListFilesAtAsync(commit, skillDirectory, cancellationToken).ConfigureAwait(false))
            {
                var content = await git.ReadFileAtAsync(commit, file, cancellationToken).ConfigureAwait(false);
                if (content is null)
                {
                    continue;
                }

                var target = Path.Combine(folder, file[(skillDirectory.Length + 1)..].Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                await File.WriteAllBytesAsync(target, content, cancellationToken).ConfigureAwait(false);
            }

            var fileSystem = new PhysicalSkillFileSystem();
            var useCase = new ConvertSkillsUseCase(
                new FileSystemSkillLocator(),
                new FileSkillDocumentReader(),
                fileSystem,
                new ScriptContentReader(),
                new AtomicOutputWriter(),
                new OutputPathGuard(fileSystem));
            var conversion = await useCase.ConvertInMemoryAsync(
                new SkillSource(Path.Combine(folder, ChangedSkill.SkillFileName), folder), null, cancellationToken).ConfigureAwait(false);

            var files = conversion.Files.ToDictionary(
                p => p.Key,
                p => (IReadOnlyList<ConvertedFile>)p.Value.Select(f => new ConvertedFile(f.RelativePath, f.Content)).ToList());
            return new ConverterOutput(
                files,
                conversion.Result.Warnings.Select(Message).ToList(),
                conversion.Result.Errors.Select(Message).ToList());
        }
        finally
        {
            TryDelete(root);
        }
    }

    private static ConverterMessage Message(ValidationIssue issue) => new(issue.Code, issue.Message);

    private static void TryDelete(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (IOException)
        {
            // 暫存資料夾刪不掉不影響結果
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
