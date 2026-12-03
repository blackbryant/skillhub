using System.Text;
using SkillHub.Application;
using SkillHub.Application.Ports;
using SkillHub.Domain.Model;

namespace SkillHub.Infrastructure;

/// <summary>讀檔 → 去除 UTF-8 BOM → 解碼 → 切割 → 解析 YAML。</summary>
public sealed class FileSkillDocumentReader : ISkillDocumentReader
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public async Task<DocumentReadResult> ReadAsync(SkillSource source, CancellationToken cancellationToken)
    {
        var bytes = await File.ReadAllBytesAsync(source.Path, cancellationToken).ConfigureAwait(false);
        var offset = HasUtf8Bom(bytes) ? 3 : 0;
        var text = StrictUtf8.GetString(bytes, offset, bytes.Length - offset);

        var split = FrontmatterSplitter.Split(text);
        var yaml = YamlFieldTreeReader.Read(split.Yaml, split.StartLine);
        var document = new SkillDocument(split.StartLine, split.EndLine, yaml.Root!, split.Body, split.BodyStartLine);
        return DocumentReadResult.Ok(document);
    }

    private static bool HasUtf8Bom(byte[] bytes) =>
        bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
}
