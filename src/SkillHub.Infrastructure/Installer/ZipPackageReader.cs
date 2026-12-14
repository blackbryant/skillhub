using System.IO.Compression;
using SkillHub.Application.Installer.Ports;
using SkillHub.Domain.Installer;

namespace SkillHub.Infrastructure.Installer;

/// <summary>
/// research R7：解開套件，項目數、單檔與總量上限以實際讀到的位元組計算（zip 標頭謊報大小也擋下）。
/// 檔案類型取自 <c>ExternalAttributes</c> 高 16 位元的 Unix 類型（符號連結 0xA000）。
/// </summary>
public sealed class ZipPackageReader : IPackageArchiveReader
{
    private const int UnixTypeMask = 0xF000;
    private const int UnixRegular = 0x8000;
    private const int UnixDirectory = 0x4000;
    private const int UnixSymlink = 0xA000;

    public (PackageArchive? Archive, string? Error) Read(byte[] zip)
    {
        ArgumentNullException.ThrowIfNull(zip);
        try
        {
            using var archive = new ZipArchive(new MemoryStream(zip, writable: false), ZipArchiveMode.Read);
            if (archive.Entries.Count > PackageEntryRules.MaxEntries)
            {
                return (null, $"項目數超過上限 {PackageEntryRules.MaxEntries}");
            }

            var entries = new List<PackageEntry>();
            var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            long total = 0;
            foreach (var entry in archive.Entries)
            {
                var kind = KindOf(entry);
                entries.Add(new PackageEntry(entry.FullName, kind));
                if (kind != PackageEntryKind.File || files.ContainsKey(entry.FullName))
                {
                    continue;
                }

                var content = ReadLimited(entry, PackageEntryRules.MaxFileSize);
                if (content is null)
                {
                    return (null, $"「{entry.FullName}」解壓後超過單一檔案上限 8 MiB");
                }

                total += content.Length;
                if (total > PackageEntryRules.MaxTotalSize)
                {
                    return (null, "解壓後總量超過上限 32 MiB");
                }

                files[entry.FullName] = content;
            }

            return (new PackageArchive(entries, files), null);
        }
        catch (InvalidDataException)
        {
            return (null, "不是有效的 zip 檔");
        }
        catch (IOException)
        {
            return (null, "zip 內容無法讀取");
        }
    }

    private static PackageEntryKind KindOf(ZipArchiveEntry entry)
    {
        var unixType = (entry.ExternalAttributes >> 16) & UnixTypeMask;
        if (unixType == UnixSymlink)
        {
            return PackageEntryKind.SymbolicLink;
        }

        if (entry.FullName.EndsWith('/') || unixType == UnixDirectory)
        {
            return PackageEntryKind.Directory;
        }

        return unixType is 0 or UnixRegular ? PackageEntryKind.File : PackageEntryKind.Other;
    }

    private static byte[]? ReadLimited(ZipArchiveEntry entry, long limit)
    {
        using var stream = entry.Open();
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        while (true)
        {
            var read = stream.Read(chunk, 0, chunk.Length);
            if (read == 0)
            {
                return buffer.ToArray();
            }

            if (buffer.Length + read > limit)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }
    }
}
