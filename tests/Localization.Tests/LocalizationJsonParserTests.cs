using System;
using System.Collections.Generic;
using FluentAssertions;
using GOILauncher.Multiplayer.Localization;
using NUnit.Framework;

namespace Localization.Tests;

[TestFixture]
public class LocalizationJsonParserTests
{
    [Test]
    public void ParseStringMap_ValidFlatObjectWithEscapesAndBom_Succeeds()
    {
        string json = "\uFEFF{\n" +
                      "  \"common.ok\": \"确定\",\n" +
                      "  \"escape.all\": \"line1\\nline2\\t\\\"quoted\\\"\\\\path\\/end\",\n" +
                      "  \"unicode.zh\": \"\\u4E2D\\u6587\"\n" +
                      "}";

        Dictionary<string, string> map = LocalizationJsonParser.ParseStringMap(json);

        map.Should().HaveCount(3);
        map["common.ok"].Should().Be("确定");
        map["escape.all"].Should().Be("line1\nline2\t\"quoted\"\\path/end");
        map["unicode.zh"].Should().Be("中文");
    }

    [Test]
    public void ParseStringMap_EmptyObject_ReturnsEmptyDictionary()
    {
        Dictionary<string, string> map = LocalizationJsonParser.ParseStringMap("  {  }  ");
        map.Should().BeEmpty();
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("[]")]
    [TestCase("{\"a\": 123}")]
    [TestCase("{\"a\": true}")]
    [TestCase("{\"a\": null}")]
    [TestCase("{\"a\": {\"nested\": \"v\"}}")]
    [TestCase("{\"\": \"empty key\"}")]
    [TestCase("{\"a\": \"1\", \"a\": \"2\"}")]
    [TestCase("{\"a\": \"1\",}")]
    [TestCase("{\"a\": \"1\"} trailing")]
    [TestCase("{\"a\": \"\\u123\"}")]
    [TestCase("{\"a\": \"\\uZZZZ\"}")]
    [TestCase("{\"a\": \"\\x\"}")]
    [TestCase("{\"a\": \"unterminated")]
    public void ParseStringMap_InvalidJson_ThrowsFormatException(string invalidJson)
    {
        Action act = () => LocalizationJsonParser.ParseStringMap(invalidJson);
        act.Should().Throw<FormatException>();
    }
}
