using System.Text.Json;

namespace SkillHub.Domain.Registry.Dependencies;

/// <summary><c>package.json</c>：dependencies、devDependencies、optionalDependencies、peerDependencies。</summary>
public static class NpmManifestParser
{
    private static readonly string[] Sections = ["dependencies", "devDependencies", "optionalDependencies", "peerDependencies"];

    public static (IReadOnlyList<DependencyDeclaration> Declarations, DependencyParseError? Error) Parse(string file, string text)
    {
        var root = JsonLineTree.Parse(text, out var errorLine);
        if (root is not { Kind: JsonValueKind.Object })
        {
            return ([], new DependencyParseError(file, errorLine, "package.json 不是合法的 JSON 物件"));
        }

        var result = new List<DependencyDeclaration>();
        foreach (var section in Sections)
        {
            if (root[section] is not { Kind: JsonValueKind.Object } deps)
            {
                continue;
            }

            foreach (var (name, line, value) in deps.Properties)
            {
                var text_ = value.Kind == JsonValueKind.String ? value.Text ?? "" : "";
                result.Add(new DependencyDeclaration(PackageEcosystem.Npm, name, text_, ExactVersionRules.Npm(text_), file, line, false));
            }
        }

        return (result, null);
    }
}

/// <summary><c>package-lock.json</c> v2／v3 的 <c>packages</c> 區段（含間接相依）。</summary>
public static class NpmLockParser
{
    private const string NodeModules = "node_modules/";

    public static (IReadOnlyList<DependencyDeclaration> Declarations, DependencyParseError? Error) Parse(string file, string text)
    {
        var root = JsonLineTree.Parse(text, out var errorLine);
        if (root is not { Kind: JsonValueKind.Object })
        {
            return ([], new DependencyParseError(file, errorLine, "package-lock.json 不是合法的 JSON 物件"));
        }

        if (root["packages"] is not { Kind: JsonValueKind.Object } packages)
        {
            return ([], null);
        }

        var direct = new HashSet<string>(StringComparer.Ordinal);
        if (packages[""] is { Kind: JsonValueKind.Object } project)
        {
            foreach (var section in new[] { "dependencies", "devDependencies", "optionalDependencies", "peerDependencies" })
            {
                if (project[section] is { Kind: JsonValueKind.Object } deps)
                {
                    direct.UnionWith(deps.Properties.Select(p => p.Name));
                }
            }
        }

        var result = new List<DependencyDeclaration>();
        foreach (var (key, line, entry) in packages.Properties)
        {
            var index = key.LastIndexOf(NodeModules, StringComparison.Ordinal);
            if (index < 0 || entry.Kind != JsonValueKind.Object || entry["link"] is { Kind: JsonValueKind.True })
            {
                continue;
            }

            var name = entry["name"]?.Text ?? key[(index + NodeModules.Length)..];
            var version = entry["version"] is { Kind: JsonValueKind.String } v ? v.Text ?? "" : "";
            var nested = key.IndexOf(NodeModules, StringComparison.Ordinal) != index;
            var transitive = nested || !direct.Contains(name);
            result.Add(new DependencyDeclaration(PackageEcosystem.Npm, name, version, ExactVersionRules.Npm(version), file, line, transitive));
        }

        return (result, null);
    }
}
