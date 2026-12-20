using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StrafeTrainer.Core.Physics;

/// <summary>Reads and writes <see cref="HeroProfile"/> JSON files.</summary>
public static class HeroProfileJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>Serializes a profile to indented JSON.</summary>
    /// <param name="profile">The profile to write.</param>
    /// <returns>The JSON text.</returns>
    public static string Serialize(HeroProfile profile) => JsonSerializer.Serialize(profile, Options);

    /// <summary>Parses and validates a profile.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The validated profile.</returns>
    /// <exception cref="InvalidDataException">
    /// The JSON is malformed, comes from a newer schema version, or contains out-of-range values.
    /// </exception>
    public static HeroProfile Deserialize(string json)
    {
        HeroProfile? profile;
        try
        {
            profile = JsonSerializer.Deserialize<HeroProfile>(json, Options);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Invalid hero profile JSON: {ex.Message}", ex);
        }

        if (profile is null)
        {
            throw new InvalidDataException("Hero profile JSON is empty.");
        }

        if (profile.SchemaVersion > HeroProfile.CurrentSchemaVersion)
        {
            throw new InvalidDataException(
                $"Hero profile schema version {profile.SchemaVersion} is newer than supported version {HeroProfile.CurrentSchemaVersion}.");
        }

        profile.Validate();
        return profile;
    }
}
