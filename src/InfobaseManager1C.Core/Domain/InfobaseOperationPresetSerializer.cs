using System.Text.Json;
using System.Text.Json.Serialization;

namespace InfobaseManager1C.Core.Domain;

public sealed class InfobaseOperationPresetSerializer
{
    public const int MaximumJsonLength = 1_048_576;
    public const int MaximumItems = 10_000;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public string Serialize(InfobaseOperationPreset preset)
    {
        Validate(preset);
        return JsonSerializer.Serialize(preset, JsonOptions);
    }

    public InfobaseOperationPreset Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > MaximumJsonLength)
        {
            throw new InvalidDataException("Operation preset is empty or too large.");
        }

        InfobaseOperationPreset preset;
        try
        {
            preset = JsonSerializer.Deserialize<InfobaseOperationPreset>(json, JsonOptions)
                     ?? throw new InvalidDataException("Operation preset is empty.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Operation preset contains invalid JSON.", ex);
        }

        Validate(preset);
        return preset;
    }

    private static void Validate(InfobaseOperationPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);

        if (preset.Version != InfobaseOperationPreset.CurrentVersion &&
            (preset.Version != 1 || preset.UpdateExistingOnly))
        {
            throw new InvalidDataException($"Unsupported operation preset version: {preset.Version}.");
        }

        if (preset.OperationKind == InfobaseOperationKind.None ||
            !Enum.IsDefined(preset.OperationKind))
        {
            throw new InvalidDataException("Operation preset does not specify a supported operation kind.");
        }

        if (preset.Items is null || preset.Items.Count is 0 or > MaximumItems)
        {
            throw new InvalidDataException("Operation preset contains an invalid number of items.");
        }

        if (preset.Items.Any(item =>
                item is null ||
                string.IsNullOrWhiteSpace(item.Target) ||
                string.IsNullOrWhiteSpace(item.ItemName) ||
                item.Target.Length > 256 ||
                item.ItemName.Length > 512))
        {
            throw new InvalidDataException("Operation preset contains an invalid target or item name.");
        }
    }
}
