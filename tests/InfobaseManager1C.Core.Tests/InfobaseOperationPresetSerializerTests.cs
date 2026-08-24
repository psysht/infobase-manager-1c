using System.IO;
using InfobaseManager1C.Core.Domain;
using Xunit;

namespace InfobaseManager1C.Core.Tests;

public sealed class InfobaseOperationPresetSerializerTests
{
    private readonly InfobaseOperationPresetSerializer _serializer = new();

    [Fact]
    public void SerializeAndDeserialize_PreservesSelectionAndOptions()
    {
        var preset = new InfobaseOperationPreset
        {
            OperationKind = InfobaseOperationKind.AddOrUpdate,
            CreateMissingFiles = true,
            CreateBackup = false,
            UpdateName = false,
            UpdateConnection = true,
            UpdateAdditionalLines = false,
            Items =
            [
                new InfobaseOperationPresetItem("user-one", "Продажи"),
                new InfobaseOperationPresetItem("user-two", "Портал")
            ]
        };

        var restored = _serializer.Deserialize(_serializer.Serialize(preset));

        Assert.Equal(preset.OperationKind, restored.OperationKind);
        Assert.Equal(preset.CreateMissingFiles, restored.CreateMissingFiles);
        Assert.Equal(preset.CreateBackup, restored.CreateBackup);
        Assert.Equal(preset.UpdateName, restored.UpdateName);
        Assert.Equal(preset.UpdateConnection, restored.UpdateConnection);
        Assert.Equal(preset.UpdateAdditionalLines, restored.UpdateAdditionalLines);
        Assert.Equal(preset.Items, restored.Items);
    }

    [Fact]
    public void Deserialize_WhenVersionIsUnsupported_RejectsPreset()
    {
        const string json = """
            {
              "version": 999,
              "operationKind": "delete",
              "items": [{ "target": "user", "itemName": "base" }]
            }
            """;

        Assert.Throws<InvalidDataException>(() => _serializer.Deserialize(json));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-json")]
    [InlineData("{\"version\":1,\"operationKind\":\"none\",\"items\":[]}")]
    [InlineData("{\"version\":1,\"operationKind\":\"delete\",\"items\":null}")]
    [InlineData("{\"version\":1,\"operationKind\":\"delete\",\"items\":[null]}")]
    public void Deserialize_WhenContentIsInvalid_RejectsPreset(string json)
    {
        Assert.Throws<InvalidDataException>(() => _serializer.Deserialize(json));
    }
}
