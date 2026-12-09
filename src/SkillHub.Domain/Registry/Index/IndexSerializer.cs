using System.Globalization;
using System.Text.Json;
using SkillHub.Domain.Model;

namespace SkillHub.Domain.Registry.Index;

/// <summary>index.json 的確定性序列化（research R16）：屬性順序同 contracts/index.md 範例。</summary>
public static class IndexSerializer
{
    public static byte[] Serialize(RegistryIndex index)
    {
        ArgumentNullException.ThrowIfNull(index);
        return DeterministicJson.Write(json =>
        {
            json.WriteStartObject();
            json.WriteString("schemaVersion", RegistryIndex.SchemaVersion);
            json.WriteString("asOf", index.AsOf.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            json.WriteNumber("staleAfterDays", RegistryIndex.StaleAfterDays);
            json.WriteStartArray("skills");
            foreach (var skill in index.Skills)
            {
                WriteSkill(json, skill);
            }

            json.WriteEndArray();
            json.WriteEndObject();
        });
    }

    private static void WriteSkill(Utf8JsonWriter json, IndexSkill skill)
    {
        json.WriteStartObject();
        json.WriteString("name", skill.Name);
        json.WriteString("description", skill.Description);
        json.WriteString("owner", skill.Owner);
        json.WriteBoolean("stale", skill.Stale);
        json.WriteBoolean("allDeprecated", skill.AllDeprecated);
        json.WriteString("lastPublishedAt", DeterministicJson.Utc(skill.LastPublishedAt));
        json.WriteStartArray("versions");
        foreach (var version in skill.Versions)
        {
            WriteVersion(json, version);
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    private static void WriteVersion(Utf8JsonWriter json, IndexVersion version)
    {
        json.WriteStartObject();
        json.WriteString("version", version.Version.ToString());
        json.WriteBoolean("prerelease", version.Prerelease);
        json.WriteBoolean("deprecated", version.Deprecated);
        if (version.Deprecation is { } deprecation)
        {
            json.WriteStartObject("deprecation");
            json.WriteString("reason", deprecation.Reason);
            json.WriteString("deprecatedAt", DeterministicJson.Utc(deprecation.DeprecatedAt));
            json.WriteEndObject();
        }
        else
        {
            json.WriteNull("deprecation");
        }

        json.WriteStartArray("targets");
        foreach (var target in version.Targets)
        {
            json.WriteStringValue(target.ToValue());
        }

        json.WriteEndArray();
        ReleaseRecordSerializer.WriteMinCli(json, version.MinCli);
        json.WriteString("publishedAt", DeterministicJson.Utc(version.PublishedAt));
        json.WriteStartArray("packages");
        foreach (var package in version.Packages)
        {
            json.WriteStartObject();
            json.WriteString("cli", package.Cli.ToValue());
            json.WriteString("url", package.Url);
            json.WriteString("sha256", package.Sha256);
            json.WriteNumber("size", package.Size);
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }
}
