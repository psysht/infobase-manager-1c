using InfobaseManager1C.Core.Domain;
using Xunit;

namespace InfobaseManager1C.Core.Tests;

public sealed class IbasesDocumentServiceTests
{
    private readonly IbasesDocumentService _documents = new();

    [Fact]
    public void Parse_RecognizesAllConnectionKindsAndKeepsUnknownLines()
    {
        const string content =
            "[Server]\r\nConnect=Srvr=\"srv\";Ref=\"db\";ID=1;\r\nUnknown=keep\r\n" +
            "[File]\r\nConnect=File=\"C:\\Base\";\r\n" +
            "[Web]\r\nConnect=ws=\"https://example.test/base\";\r\n" +
            "[Other]\r\nCustom=value\r\n";

        var sections = _documents.Parse(content);

        Assert.Collection(
            sections,
            section =>
            {
                Assert.Equal(InfobaseConnectionKind.Server, section.Kind);
                Assert.Equal("srv", section.Server);
                Assert.Equal("db", section.Reference);
                Assert.Contains("Unknown=keep", section.Body, StringComparison.Ordinal);
            },
            section => Assert.Equal(InfobaseConnectionKind.File, section.Kind),
            section => Assert.Equal(InfobaseConnectionKind.Web, section.Kind),
            section => Assert.Equal(InfobaseConnectionKind.Other, section.Kind));
    }

    [Fact]
    public void Parse_ServerParametersMayHaveDifferentOrderAndSpacing()
    {
        const string content = "[Base]\n  Connect = Ref = \"sales\"; Custom=1; Srvr = \"cluster\";\n";

        var section = Assert.Single(_documents.Parse(content));

        Assert.Equal(InfobaseConnectionKind.Server, section.Kind);
        Assert.Equal("cluster", section.Server);
        Assert.Equal("sales", section.Reference);
    }

    [Fact]
    public void Parse_ConnectionAndParameterNamesAreCaseInsensitive()
    {
        var section = Assert.Single(_documents.Parse(
            "[Base]\nconnect=srvr=\"cluster\";ref=\"sales\";\n"));

        Assert.Equal(InfobaseConnectionKind.Server, section.Kind);
        Assert.Equal("cluster", section.Server);
        Assert.Equal("sales", section.Reference);
    }

    [Fact]
    public void Parse_IncompleteServerConnectionRemainsOther()
    {
        var section = Assert.Single(_documents.Parse("[Base]\nConnect=Srvr=\"cluster\";\n"));

        Assert.Equal(InfobaseConnectionKind.Other, section.Kind);
        Assert.Equal("Connect=Srvr=\"cluster\";", section.Body);
    }

    [Fact]
    public void Serialize_UsesRequestedNewLineAndPreservesBodies()
    {
        var sections = new[]
        {
            new InfobaseSectionData("A", "Connect=File=\"C:\\A\";\nUnknown=1", InfobaseConnectionKind.File, "C:\\A", "", ""),
            new InfobaseSectionData("B", "Custom=2", InfobaseConnectionKind.Other, "Custom=2", "", "")
        };

        var content = _documents.Serialize(sections, "\r\n");

        Assert.Equal("[A]\r\nConnect=File=\"C:\\A\";\r\nUnknown=1\r\n[B]\r\nCustom=2\r\n", content);
    }

    [Fact]
    public void Serialize_EmptyCollectionReturnsEmptyContentAndRejectsMissingNewLine()
    {
        Assert.Equal(string.Empty, _documents.Serialize(Array.Empty<InfobaseSectionData>(), "\n"));
        Assert.Throws<ArgumentException>(() =>
            _documents.Serialize(Array.Empty<InfobaseSectionData>(), string.Empty));
    }

    [Fact]
    public void ExtractAdditionalBody_RemovesConnectLineOnly()
    {
        const string body = "Before=keep\n Connect = File=\"C:\\A\";\nAfter=keep";

        var additional = _documents.ExtractAdditionalBody(body);

        Assert.Equal($"Before=keep{Environment.NewLine}After=keep", additional);
    }

    [Fact]
    public void ExtractAdditionalBody_RemovesConnectWhenItIsFirstLine()
    {
        var additional = _documents.ExtractAdditionalBody(
            "Connect=File=\"C:\\A\";\nAfter=keep");

        Assert.Equal("After=keep", additional);
    }

    [Fact]
    public void BuildBody_ValidatesRequiredFields()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            _documents.BuildBody(InfobaseConnectionKind.Server, "server", "", "", "", "", ""));

        Assert.Contains("Ref", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(InfobaseConnectionKind.Server, "", "ref", "", "")]
    [InlineData(InfobaseConnectionKind.File, "", "", "", "")]
    [InlineData(InfobaseConnectionKind.Web, "", "", "", "")]
    [InlineData(InfobaseConnectionKind.Other, "", "", "", "")]
    public void BuildBody_RejectsMissingRequiredValueForEachKind(
        InfobaseConnectionKind kind,
        string server,
        string reference,
        string filePath,
        string webUrl)
    {
        Assert.Throws<InvalidOperationException>(() =>
            _documents.BuildBody(kind, server, reference, filePath, webUrl, "", ""));
    }

    [Fact]
    public void BuildBody_AppendsAdditionalParameters()
    {
        var body = _documents.BuildBody(
            InfobaseConnectionKind.Web,
            "",
            "",
            "",
            "https://example.test/base",
            "ID=42\nUnknown=keep",
            "");

        Assert.Equal(
            $"Connect=ws=\"https://example.test/base\";{Environment.NewLine}ID=42{Environment.NewLine}Unknown=keep",
            body);
    }

    [Fact]
    public void SortByName_UsesCultureOrderWithoutChangingSections()
    {
        var beta = Section("Бета");
        var alpha = Section("Альфа");

        var sorted = _documents.SortByName(new[] { beta, alpha });

        Assert.Equal(new[] { alpha, beta }, sorted);
    }

    private static InfobaseSectionData Section(string name) =>
        new(name, "Custom=1", InfobaseConnectionKind.Other, "Custom=1", "", "");
}
