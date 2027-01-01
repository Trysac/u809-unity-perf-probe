using System.Text.Json.Nodes;
using Xunit;

namespace Trysac.UnityPerfProbe.Tests;

public sealed class ValidatorTests
{
    private static readonly double[] Frames = [10, 11, 12, 13, 14];
    private static readonly BuildResult Valid = TestData.Build(TestData.Json(Frames));
    private static readonly BuildResult WithFinding = TestData.Build(TestData.Json(Frames), "{}");

    private static readonly Action<JsonObject>[] C3Mutations =
    [
        n => n["extra"] = 1,
        n => n.Remove("scene"),
        n => n["verdict"] = "bogus",
        n => n["cpu"] = 101,
        n => n["duration_s"] = 0,
        n => n["warmup_s"] = -1,
        n => n["commit"] = "xyz",
        n => n["scene"] = 5,
        n => n["machine"]!["os_family"] = "amiga",
        n => n["machine"]!["x"] = 1,
        n => n["frame_ms"]!.AsObject().Remove("p95"),
        n => n["frame_ms"]!["mean"] = "x",
        n => n["frame_ms"] = 5,
        n => n["budget"]!["p95_ms_max"] = "x",
        n => n["budget"]!["p95_ms_max"] = null,
        n => n["budget"]!["p95_ms_max"] = 0,
        n => n["budget"] = null,
        n => n["frame_ms"]!["hitches"] = 1.5,
        n => n["frame_ms"]!["hitches"] = -1,
        n => n["commit"] = "ABCDEF1234",
        n => n["scene"] = string.Empty,
        n => n["scene"] = new string('x', 201),
        n => n["machine"]!["gpu_class"] = new string('x', 81),
    ];

    private static readonly Action<JsonObject>[] C5Mutations =
    [
        n => n["tool"] = 1,
        n => n["verdict"] = "bogus",
        n => n["summary"] = new string('x', 201),
        n => n["date"] = "yesterday",
        n => n["summary"] = "two\nlines",
        n => n["config_sha256"] = new string('A', 64),
        n => n["findings"]![0]!["message"] = new string('x', 301),
        n => n["findings"]![0]!["subject"] = string.Empty,
        n => n["inputs"]![0]!["path"] = string.Empty,
        n => n["config_sha256"] = "abc",
        n => n["findings"] = 5,
        n => n["findings"]![0]!["severity"] = "bogus",
        n => n["findings"]![0]!["extra"] = 1,
        n => n["findings"]![0]!["value"] = new JsonObject(),
        n => n["inputs"]![0]!["sha256"] = "abc",
        n => n["inputs"]![0]!["extra"] = 1,
    ];

    [Fact]
    public void ValidDocumentsPass()
    {
        Assert.Empty(SchemaValidator.ValidateC3(Valid.C3Json!));
        Assert.Empty(SchemaValidator.ValidateC5(WithFinding.ToolJson));
    }

    [Fact]
    public void EveryC3MutationIsRejected()
    {
        foreach (var change in C3Mutations)
        {
            var node = JsonNode.Parse(Valid.C3Json!)!.AsObject();
            change(node);
            Assert.NotEmpty(SchemaValidator.ValidateC3(node.ToJsonString()));
        }
    }

    [Fact]
    public void EveryC5MutationIsRejected()
    {
        foreach (var change in C5Mutations)
        {
            var node = JsonNode.Parse(WithFinding.ToolJson)!.AsObject();
            change(node);
            Assert.NotEmpty(SchemaValidator.ValidateC5(node.ToJsonString()));
        }
    }

    [Fact]
    public void MalformedInputIsRejected()
    {
        Assert.NotEmpty(SchemaValidator.ValidateC3("{"));
        Assert.NotEmpty(SchemaValidator.ValidateC3("[]"));
        Assert.NotEmpty(SchemaValidator.ValidateC5("{"));
        Assert.NotEmpty(SchemaValidator.ValidateC5("5"));
        Assert.Throws<ArgumentNullException>(() => SchemaValidator.ValidateC3(null!));
    }
}
