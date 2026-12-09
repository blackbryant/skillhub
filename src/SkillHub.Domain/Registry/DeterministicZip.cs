using System.Buffers.Binary;
using System.Text;

namespace SkillHub.Domain.Registry;

/// <summary>
/// 可重現的套件 zip（contracts/registry-files.md §5、research R7、R22）：
/// 項目依路徑序數排序、只有檔案項目、不壓縮（stored）、時間固定 1980-01-01 00:00、外部屬性 0、沒有註解與額外欄位。
/// 自行寫出 zip 結構而不用 <c>ZipArchive</c>：.NET 的 <c>ZipArchive</c> 在中央目錄寫入「建立者作業系統」（Windows 0、Unix 3），
/// 同一份內容在兩個 OS 的位元組會不同，違反 SC-004（research R22）。輸出仍是標準 zip，<c>ZipArchive</c> 可讀。
/// </summary>
public static class DeterministicZip
{
    private const uint LocalHeaderSignature = 0x04034b50;
    private const uint CentralHeaderSignature = 0x02014b50;
    private const uint EndOfCentralDirectorySignature = 0x06054b50;
    private const ushort VersionNeeded = 20;
    private const ushort VersionMadeBy = 20; // 高位元組 0（MS-DOS 相容），兩個 OS 相同
    private const ushort Utf8NameFlag = 0x0800;
    private const ushort DosTime = 0; // 00:00:00
    private const ushort DosDate = (0 << 9) | (1 << 5) | 1; // 1980-01-01

    /// <param name="files">相對路徑（<c>/</c> 分隔）與內容。路徑不可空白、不可以 <c>/</c> 開頭或含 <c>\</c>、<c>..</c>，不可重複。</param>
    public static byte[] Create(IEnumerable<(string Path, byte[] Content)> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var entries = files.OrderBy(f => f.Path, StringComparer.Ordinal).ToList();
        for (var i = 0; i < entries.Count; i++)
        {
            Validate(entries[i].Path);
            if (i > 0 && entries[i].Path == entries[i - 1].Path)
            {
                throw new ArgumentException($"重複的路徑：{entries[i].Path}", nameof(files));
            }
        }

        using var output = new MemoryStream();
        var central = new List<(byte[] Name, uint Crc, uint Size, uint Offset)>();
        foreach (var (path, content) in entries)
        {
            var name = Encoding.UTF8.GetBytes(path);
            var crc = Crc32(content);
            var size = checked((uint)content.Length);
            var offset = checked((uint)output.Position);
            WriteUInt32(output, LocalHeaderSignature);
            WriteUInt16(output, VersionNeeded);
            WriteUInt16(output, Utf8NameFlag);
            WriteUInt16(output, 0); // stored
            WriteUInt16(output, DosTime);
            WriteUInt16(output, DosDate);
            WriteUInt32(output, crc);
            WriteUInt32(output, size);
            WriteUInt32(output, size);
            WriteUInt16(output, checked((ushort)name.Length));
            WriteUInt16(output, 0); // extra
            output.Write(name);
            output.Write(content);
            central.Add((name, crc, size, offset));
        }

        var centralStart = checked((uint)output.Position);
        foreach (var (name, crc, size, offset) in central)
        {
            WriteUInt32(output, CentralHeaderSignature);
            WriteUInt16(output, VersionMadeBy);
            WriteUInt16(output, VersionNeeded);
            WriteUInt16(output, Utf8NameFlag);
            WriteUInt16(output, 0);
            WriteUInt16(output, DosTime);
            WriteUInt16(output, DosDate);
            WriteUInt32(output, crc);
            WriteUInt32(output, size);
            WriteUInt32(output, size);
            WriteUInt16(output, (ushort)name.Length);
            WriteUInt16(output, 0); // extra
            WriteUInt16(output, 0); // comment
            WriteUInt16(output, 0); // disk
            WriteUInt16(output, 0); // internal attributes
            WriteUInt32(output, 0); // external attributes
            WriteUInt32(output, offset);
            output.Write(name);
        }

        var centralSize = checked((uint)output.Position - centralStart);
        WriteUInt32(output, EndOfCentralDirectorySignature);
        WriteUInt16(output, 0);
        WriteUInt16(output, 0);
        WriteUInt16(output, checked((ushort)central.Count));
        WriteUInt16(output, checked((ushort)central.Count));
        WriteUInt32(output, centralSize);
        WriteUInt32(output, centralStart);
        WriteUInt16(output, 0); // comment
        return output.ToArray();
    }

    private static void Validate(string path)
    {
        if (string.IsNullOrEmpty(path) || path.StartsWith('/') || path.Contains('\\', StringComparison.Ordinal) || path.EndsWith('/')
            || path.Split('/').Any(s => s.Length == 0 || s == "." || s == ".."))
        {
            throw new ArgumentException($"不合法的套件路徑：{path}", nameof(path));
        }
    }

    private static readonly uint[] CrcTable = BuildCrcTable();

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }

    /// <summary>zip 使用的 CRC-32（IEEE 802.3）。</summary>
    public static uint Crc32(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFFu;
    }

    private static void WriteUInt16(Stream stream, ushort value)
    {
        Span<byte> buffer = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(buffer, value);
        stream.Write(buffer);
    }

    private static void WriteUInt32(Stream stream, uint value)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, value);
        stream.Write(buffer);
    }
}
