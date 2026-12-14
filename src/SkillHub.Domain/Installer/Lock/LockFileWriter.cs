using System.Text.Json;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.Domain.Installer.Lock;

/// <summary>
/// contracts/lock-file.md：UTF-8 無 BOM、LF、2 格縮排、結尾一個換行；屬性順序固定；陣列排序。寫入一律 <c>lockVersion: "1.0"</c>。
/// </summary>
public static class LockFileWriter
{
    public static byte[] Write(LockFile lockFile)
    {
        ArgumentNullException.ThrowIfNull(lockFile);
        return DeterministicJson.Write(json =>
        {
            json.WriteStartObject();
            json.WriteString("lockVersion", LockFile.CurrentVersion);
            json.WriteStartArray("createdDirectories");
            foreach (var directory in lockFile.CreatedDirectories.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
            {
                json.WriteStringValue(directory);
            }

            json.WriteEndArray();

            if (lockFile.AgentsMd is not null && lockFile.HasAgentsMdInstallations)
            {
                json.WriteStartObject("agentsMd");
                json.WriteBoolean("createdBySkillHub", lockFile.AgentsMd.CreatedBySkillHub);
                json.WriteEndObject();
            }

            json.WriteStartArray("skills");
            foreach (var skill in lockFile.Skills.OrderBy(s => s.Name, StringComparer.Ordinal))
            {
                json.WriteStartObject();
                json.WriteString("name", skill.Name);
                json.WriteStartArray("installations");
                foreach (var installation in skill.Installations.OrderBy(i => i.Cli))
                {
                    WriteInstallation(json, installation);
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        });
    }

    private static void WriteInstallation(Utf8JsonWriter json, Installation installation)
    {
        json.WriteStartObject();
        json.WriteString("cli", installation.Cli.ToValue());
        json.WriteString("mode", installation.Mode.ToValue());
        json.WriteString("version", installation.Version.ToString());
        json.WriteString("registry", installation.Registry);
        json.WriteString("packageSha256", installation.PackageSha256);
        if (installation.MinCli is null)
        {
            json.WriteNull("minCli");
        }
        else
        {
            json.WriteString("minCli", installation.MinCli);
        }

        json.WriteString("installedAt", installation.InstalledAt);
        json.WriteStartArray("files");
        foreach (var file in installation.Files.OrderBy(f => f.Path, StringComparer.Ordinal))
        {
            json.WriteStartObject();
            json.WriteString("path", file.Path);
            json.WriteString("sha256", file.Sha256);
            json.WriteEndObject();
        }

        json.WriteEndArray();
        if (installation.AgentsMdBlock is not null)
        {
            json.WriteStartObject("agentsMdBlock");
            json.WriteString("sha256", installation.AgentsMdBlock.Sha256);
            json.WriteBoolean("separatorAdded", installation.AgentsMdBlock.SeparatorAdded);
            json.WriteEndObject();
        }

        json.WriteEndObject();
    }

    /// <summary>安裝時間：本機時區、到秒、含位移（<c>yyyy-MM-ddTHH:mm:sszzz</c>）。</summary>
    public static string FormatInstalledAt(DateTimeOffset value) =>
        value.ToString("yyyy-MM-dd'T'HH:mm:sszzz", System.Globalization.CultureInfo.InvariantCulture);
}
