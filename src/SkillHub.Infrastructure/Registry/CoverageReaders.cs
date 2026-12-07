using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using SkillHub.Application.Registry.Coverage;

namespace SkillHub.Infrastructure.Registry;

/// <summary>Cobertura／TRX 檔案無法讀取或格式錯誤。</summary>
public sealed class CoverageInputException(string message) : Exception(message);

/// <summary>
/// coverlet 產生的 Cobertura XML：<c>package/@name</c>＝組件、<c>class/@filename</c>＋<c>sources/source</c>＝原始檔、
/// class 直接底下的 <c>lines/line</c>（method 底下的是重複資料，不讀）。路徑分隔符號統一為 <c>/</c>。
/// </summary>
public static class CoberturaReader
{
    public static IReadOnlyList<CoverageLine> Read(string text)
    {
        var document = Load(text, "Cobertura");
        var root = document.Root;
        if (root is null || root.Name.LocalName != "coverage")
        {
            throw new CoverageInputException("不是 Cobertura 格式（根元素不是 coverage）");
        }

        var sources = root.Elements("sources").Elements("source").Select(s => s.Value.Trim()).Where(s => s.Length > 0).ToList();
        var result = new List<CoverageLine>();
        foreach (var package in root.Elements("packages").Elements("package"))
        {
            var assembly = package.Attribute("name")?.Value ?? "";
            foreach (var @class in package.Elements("classes").Elements("class"))
            {
                var file = Normalize(@class.Attribute("filename")?.Value ?? "", sources);
                foreach (var line in @class.Elements("lines").Elements("line"))
                {
                    if (int.TryParse(line.Attribute("number")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                        && long.TryParse(line.Attribute("hits")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var hits))
                    {
                        result.Add(new CoverageLine(assembly, file, number, hits > 0 ? 1 : 0));
                    }
                }
            }
        }

        return result;
    }

    /// <summary>相對路徑且只有一個 source 時接上 source，讓不同報告的同一檔案得到相同的鍵。</summary>
    internal static string Normalize(string filename, IReadOnlyList<string> sources)
    {
        var path = filename.Replace('\\', '/');
        var rooted = path.StartsWith('/') || (path.Length >= 2 && path[1] == ':');
        if (!rooted && sources.Count == 1)
        {
            path = sources[0].Replace('\\', '/').TrimEnd('/') + "/" + path;
        }

        return path;
    }

    internal static XDocument Load(string text, string kind)
    {
        try
        {
            using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
            return XDocument.Load(reader);
        }
        catch (XmlException)
        {
            throw new CoverageInputException($"{kind} 檔案不是合法的 XML");
        }
    }
}

/// <summary>TRX：<c>UnitTestResult/@outcome</c>；<c>NotExecuted</c>＝略過。名稱取 <c>testName</c>。</summary>
public static class TrxReader
{
    public static IReadOnlyList<TestOutcome> Read(string text)
    {
        var document = CoberturaReader.Load(text, "TRX");
        if (document.Root is null || document.Root.Name.LocalName != "TestRun")
        {
            throw new CoverageInputException("不是 TRX 格式（根元素不是 TestRun）");
        }

        return document.Descendants()
            .Where(e => e.Name.LocalName == "UnitTestResult")
            .Select(e => new TestOutcome(
                e.Attribute("testName")?.Value ?? "(沒有名稱)",
                e.Attribute("outcome")?.Value switch
                {
                    "Passed" => TestOutcomeKind.Passed,
                    "Failed" or "Error" or "Timeout" or "Aborted" => TestOutcomeKind.Failed,
                    "NotExecuted" => TestOutcomeKind.Skipped,
                    _ => TestOutcomeKind.Other,
                }))
            .ToList();
    }
}
