using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace SkillHub.Domain.Registry.Dependencies;

/// <summary>
/// <c>*.csproj</c>／<c>*.fsproj</c>／<c>Directory.Packages.props</c> 的 <c>PackageReference</c>、<c>PackageVersion</c>（research R9）。
/// Central Package Management：<c>PackageReference</c> 沒有版本時，由呼叫端提供最近的 <c>Directory.Packages.props</c> 版本表。
/// </summary>
public static class NuGetProjectParser
{
    public sealed record CentralVersions(string File, IReadOnlyDictionary<string, (string Version, int Line)> Versions);

    public static (IReadOnlyList<DependencyDeclaration> Declarations, DependencyParseError? Error) Parse(string file, string text, CentralVersions? central)
    {
        var document = Load(file, text, out var error);
        if (document is null)
        {
            return ([], error);
        }

        var result = new List<DependencyDeclaration>();
        foreach (var element in document.Descendants().Where(e => e.Name.LocalName is "PackageReference" or "PackageVersion"))
        {
            var name = Attribute(element, "Include") ?? Attribute(element, "Update");
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var line = ((IXmlLineInfo)element).LineNumber;
            var version = Attribute(element, "VersionOverride") ?? Attribute(element, "Version");
            if (version is null && element.Name.LocalName == "PackageReference" && central is not null
                && central.Versions.TryGetValue(name, out var fromCentral))
            {
                version = fromCentral.Version;
            }

            result.Add(new DependencyDeclaration(PackageEcosystem.NuGet, name, version ?? "", ExactVersionRules.NuGet(version), file, line, false));
        }

        return (result, null);
    }

    /// <summary>讀 <c>Directory.Packages.props</c> 的版本表（名稱不分大小寫）。</summary>
    public static CentralVersions? ReadCentral(string file, string text)
    {
        var document = Load(file, text, out _);
        if (document is null)
        {
            return null;
        }

        var versions = new Dictionary<string, (string, int)>(StringComparer.OrdinalIgnoreCase);
        foreach (var element in document.Descendants().Where(e => e.Name.LocalName == "PackageVersion"))
        {
            var name = Attribute(element, "Include");
            var version = Attribute(element, "Version");
            if (name is not null && version is not null)
            {
                versions.TryAdd(name, (version, ((IXmlLineInfo)element).LineNumber));
            }
        }

        return new CentralVersions(file, versions);
    }

    internal static XDocument? Load(string file, string text, out DependencyParseError? error)
    {
        error = null;
        try
        {
            using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            return XDocument.Load(reader, LoadOptions.SetLineInfo);
        }
        catch (XmlException ex)
        {
            error = new DependencyParseError(file, ex.LineNumber, "XML 格式錯誤，無法讀取套件宣告");
            return null;
        }
    }

    internal static string? Attribute(XElement element, string name) =>
        element.Attribute(name)?.Value ?? element.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value;
}

/// <summary><c>packages.config</c>：<c>&lt;package id version&gt;</c>。</summary>
public static class PackagesConfigParser
{
    public static (IReadOnlyList<DependencyDeclaration> Declarations, DependencyParseError? Error) Parse(string file, string text)
    {
        var document = NuGetProjectParser.Load(file, text, out var error);
        if (document is null)
        {
            return ([], error);
        }

        var result = new List<DependencyDeclaration>();
        foreach (var element in document.Descendants().Where(e => e.Name.LocalName == "package"))
        {
            var id = element.Attribute("id")?.Value;
            if (string.IsNullOrWhiteSpace(id))
            {
                continue;
            }

            var version = element.Attribute("version")?.Value ?? "";
            result.Add(new DependencyDeclaration(PackageEcosystem.NuGet, id, version, ExactVersionRules.NuGet(version), file, ((IXmlLineInfo)element).LineNumber, false));
        }

        return (result, null);
    }
}

/// <summary><c>packages.lock.json</c>：每個 target framework 下的套件，<c>Transitive</c> 為間接相依；<c>Project</c> 略過。</summary>
public static class NuGetLockParser
{
    public static (IReadOnlyList<DependencyDeclaration> Declarations, DependencyParseError? Error) Parse(string file, string text)
    {
        var root = JsonLineTree.Parse(text, out var errorLine);
        if (root is not { Kind: JsonValueKind.Object })
        {
            return ([], new DependencyParseError(file, errorLine, "packages.lock.json 不是合法的 JSON 物件"));
        }

        var result = new List<DependencyDeclaration>();
        if (root["dependencies"] is not { Kind: JsonValueKind.Object } frameworks)
        {
            return (result, null);
        }

        foreach (var (_, _, packages) in frameworks.Properties)
        {
            foreach (var (name, line, entry) in packages.Properties)
            {
                var type = entry["type"]?.Text ?? "";
                if (string.Equals(type, "Project", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var resolved = entry["resolved"]?.Text ?? "";
                result.Add(new DependencyDeclaration(PackageEcosystem.NuGet, name, resolved, ExactVersionRules.NuGet(resolved), file, line,
                    !string.Equals(type, "Direct", StringComparison.OrdinalIgnoreCase)));
            }
        }

        return (result, null);
    }
}
