using System.Diagnostics;
using System.Text;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Repository;

/// <summary>
/// 002 T015：001 規格變更（2026-12-08）後，產品程式、範例、Developer 測試與契約中不得殘留舊的 CLI 名稱。
/// 只掃描 git 追蹤的文字檔。驗證「舊名被拒絕」的負向測試以同一行的 <see cref="AllowMarker"/> 標記豁免，且標記只能出現在 tests/ 之下。
/// </summary>
public sealed class NoGeminiTargetTests
{
    private const string OldName = "gemini";
    private const string AllowMarker = "skillhub-allow-" + OldName;
    private const string SelfPath = "tests/unit/SkillHub.UnitTests/Repository/NoGeminiTargetTests.cs";

    private static readonly string[] ScannedRoots =
    [
        "src/",
        "examples/",
        "tests/unit/",
        "tests/integration/",
        "specs/001-skill-format/contracts/",
        "specs/006-web-ui/contracts/",
        "specs/003-registry-ci-gate/contracts/",
    ];

    [Fact]
    public void Tracked_files_do_not_mention_the_removed_cli_name()
    {
        var hits = new List<string>();
        foreach (var (path, lines) in ScannedTextFiles())
        {
            for (var i = 0; i < lines.Length; i++)
            {
                if (lines[i].Contains(OldName, StringComparison.OrdinalIgnoreCase) && !lines[i].Contains(AllowMarker, StringComparison.Ordinal))
                {
                    hits.Add($"{path}:{i + 1}");
                }
            }
        }

        Assert.True(hits.Count == 0, "仍有舊的 CLI 名稱（改為 antigravity，或在負向測試同一行加上豁免標記）：\n" + string.Join("\n", hits));
    }

    [Fact]
    public void Allow_marker_is_only_used_under_tests()
    {
        var misuse = ScannedTextFiles()
            .Where(f => !f.Path.StartsWith("tests/", StringComparison.Ordinal))
            .SelectMany(f => f.Lines.Select((line, i) => (f.Path, Line: i + 1, Text: line)))
            .Where(x => x.Text.Contains(AllowMarker, StringComparison.Ordinal))
            .Select(x => $"{x.Path}:{x.Line}")
            .ToList();

        Assert.True(misuse.Count == 0, "豁免標記只能用在 tests/ 之下：\n" + string.Join("\n", misuse));
    }

    [Fact]
    public void Scan_covers_every_root()
    {
        var files = ScannedTextFiles().Select(f => f.Path).ToList();

        Assert.All(ScannedRoots, root => Assert.Contains(files, p => p.StartsWith(root, StringComparison.Ordinal)));
    }

    private static IEnumerable<(string Path, string[] Lines)> ScannedTextFiles()
    {
        foreach (var path in TrackedFiles())
        {
            if (path == SelfPath || !ScannedRoots.Any(r => path.StartsWith(r, StringComparison.Ordinal)))
            {
                continue;
            }

            var full = RepoPaths.Combine(path.Split('/'));
            if (!File.Exists(full))
            {
                continue; // 已刪除但尚未 commit
            }

            var bytes = File.ReadAllBytes(full);
            if (Array.IndexOf(bytes, (byte)0) >= 0)
            {
                continue; // 二進位檔
            }

            yield return (path, Encoding.UTF8.GetString(bytes).Split('\n'));
        }
    }

    private static IReadOnlyList<string> TrackedFiles()
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = RepoPaths.Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = new UTF8Encoding(false),
        };
        foreach (var arg in new[] { "-c", "core.quotepath=off", "ls-files", "-z" })
        {
            start.ArgumentList.Add(arg);
        }

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, "git ls-files 失敗：" + process.StandardError.ReadToEnd());
        return output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }
}
