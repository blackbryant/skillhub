using System.IO.Compression;
using System.Text;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.Installer.IntegrationTests.Support;

/// <summary>
/// T004：依 003 registry-files §5 的確定性規則（<see cref="DeterministicZip"/>）把 002 快照
/// （<c>tests/integration/SkillHub.IntegrationTests/Snapshots/convert/</c>）打包成每個 CLI 一個 zip；另提供異常 zip。
/// </summary>
public static class PackageBuilder
{
    public static string SnapshotRoot { get; } = Path.Combine(FindRepoRoot(), "tests", "integration", "SkillHub.IntegrationTests", "Snapshots", "convert");

    /// <summary>快照中某個 CLI 的檔案（zip 內路徑＝專案相對路徑）。</summary>
    public static IReadOnlyList<(string Path, byte[] Content)> SnapshotFiles(string snapshot, string skillName, CliTarget cli)
    {
        var root = Path.Combine(SnapshotRoot, snapshot);
        var folder = cli == CliTarget.Claude ? $".claude/skills/{skillName}/" : $".agents/skills/{skillName}/";
        var agentsMd = $".skillhub/agents-md/{skillName}.md";
        return Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'))
            .Where(p => p.StartsWith(folder, StringComparison.Ordinal) || (cli == CliTarget.Codex && p == agentsMd))
            .Order(StringComparer.Ordinal)
            .Select(p => (p, File.ReadAllBytes(Path.Combine(root, p))))
            .ToList();
    }

    public static byte[] Build(string snapshot, string skillName, CliTarget cli) => DeterministicZip.Create(SnapshotFiles(snapshot, skillName, cli));

    /// <summary>任意項目的 zip（測試越界、絕對路徑等）；<paramref name="unixMode"/> 寫入 ExternalAttributes 高 16 位元。</summary>
    public static byte[] Raw(params (string Name, string Content, int UnixMode)[] entries)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content, mode) in entries)
            {
                var entry = zip.CreateEntry(name, CompressionLevel.NoCompression);
                if (mode != 0)
                {
                    entry.ExternalAttributes = mode << 16;
                }

                using var stream = entry.Open();
                stream.Write(Encoding.UTF8.GetBytes(content));
            }
        }

        return buffer.ToArray();
    }

    /// <summary>正常套件再加一個項目。</summary>
    public static byte[] WithExtra(string snapshot, string skillName, CliTarget cli, string extraName, string content = "x", int unixMode = 0)
    {
        var files = SnapshotFiles(snapshot, skillName, cli).Select(f => (f.Path, Encoding.UTF8.GetString(f.Content), 0)).ToList();
        files.Add((extraName, content, unixMode));
        return Raw([.. files]);
    }

    public static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SkillHub.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("找不到 SkillHub.sln");
    }
}
