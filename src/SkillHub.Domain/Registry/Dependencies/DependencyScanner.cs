namespace SkillHub.Domain.Registry.Dependencies;

/// <summary>
/// 掃描一個 Skill 資料夾的所有相依宣告檔，套用 CPM，並以 (生態系, 名稱, 版本) 去除重複（只保留第一個出現位置）。
/// 輸入是「檔案路徑 → 文字」（只含已通過編碼檢查的檔案）；<c>node_modules</c> 內的檔案不掃描。
/// </summary>
public static class DependencyScanner
{
    public const string CentralFileName = "Directory.Packages.props";

    public static bool IsDependencyFile(string path)
    {
        if (path.Split('/').Contains("node_modules"))
        {
            return false;
        }

        var name = path[(path.LastIndexOf('/') + 1)..];
        return name is "package.json" or "package-lock.json" or "packages.config" or "packages.lock.json" or CentralFileName
            || name.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".fsproj", StringComparison.OrdinalIgnoreCase);
    }

    /// <param name="skillDirectory">相對 repo 根目錄。CPM 往上找 <c>Directory.Packages.props</c> 不超出這個資料夾。</param>
    public static DependencyScanResult Scan(string skillDirectory, IReadOnlyDictionary<string, string> files)
    {
        var declarations = new List<DependencyDeclaration>();
        var errors = new List<DependencyParseError>();
        var root = skillDirectory.TrimEnd('/');

        foreach (var (path, text) in files.Where(f => IsDependencyFile(f.Key)).OrderBy(f => f.Key, StringComparer.Ordinal))
        {
            var name = path[(path.LastIndexOf('/') + 1)..];
            (IReadOnlyList<DependencyDeclaration> Declarations, DependencyParseError? Error) parsed = name switch
            {
                "package.json" => NpmManifestParser.Parse(path, text),
                "package-lock.json" => NpmLockParser.Parse(path, text),
                "packages.config" => PackagesConfigParser.Parse(path, text),
                "packages.lock.json" => NuGetLockParser.Parse(path, text),
                CentralFileName => NuGetProjectParser.Parse(path, text, null),
                _ => NuGetProjectParser.Parse(path, text, FindCentral(path, root, files)),
            };

            if (parsed.Error is not null)
            {
                errors.Add(parsed.Error);
            }

            declarations.AddRange(parsed.Declarations);
        }

        var unique = new List<DependencyDeclaration>();
        var seen = new HashSet<(PackageEcosystem, string, string?)>();
        foreach (var declaration in declarations)
        {
            // 不是確定版本的宣告各自回報（每一處都要修）；確定版本只查一次、回報一次
            if (declaration.ExactVersion is null || seen.Add(declaration.Key))
            {
                unique.Add(declaration);
            }
        }

        return new DependencyScanResult(unique, errors);
    }

    private static NuGetProjectParser.CentralVersions? FindCentral(string projectPath, string skillRoot, IReadOnlyDictionary<string, string> files)
    {
        var directory = projectPath[..projectPath.LastIndexOf('/')];
        while (true)
        {
            var candidate = directory + "/" + CentralFileName;
            if (files.TryGetValue(candidate, out var text))
            {
                return NuGetProjectParser.ReadCentral(candidate, text);
            }

            if (directory.Length <= skillRoot.Length || !directory.Contains('/'))
            {
                return null;
            }

            directory = directory[..directory.LastIndexOf('/')];
            if (directory.Length < skillRoot.Length)
            {
                return null;
            }
        }
    }
}
