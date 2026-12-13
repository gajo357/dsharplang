using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationLiteralBindingTests
{
    private static readonly JsonScalarRecordSchema Database = new([new("port", JsonRecordFieldKind.Integer)]);
    private static readonly JsonScalarRecordSchema Settings = new([
        new("region", JsonRecordFieldKind.String),
        new("workers", JsonRecordFieldKind.Integer),
        new("database", JsonRecordFieldKind.Record, NestedSchema: Database)
    ]);
    private static readonly byte[] Defaults = """{"region":"default","workers":4,"database":{"port":5432}}"""u8.ToArray();

    [Fact]
    public void AnAbsentProcessKeyCannotHideAnIncompatibleLiteralBinding()
    {
        var reads = 0;
        var validations = 0;
        var registration = new ConfigurationRegistration(Settings, [new("active", null)],
            [
                new("APP_REGION", "region", ConfigurationEnvironmentFormat.Text),
                new("private-workers-source", "workers", ConfigurationEnvironmentFormat.Text)
            ], defaults: Defaults, validateDomain: _ => { validations++; return null; });

        var result = registration.ResolveProcess("active", key =>
        {
            reads++;
            return key == "APP_REGION" ? "present" : null;
        });

        Assert.Null(result.Snapshot);
        Assert.Equal(InvalidBinding("$[\"workers\"]"), result.Error);
        Assert.DoesNotContain("private-", result.Error.ToString());
        Assert.Equal(0, reads);
        Assert.Equal(0, validations);
    }

    [Fact]
    public void InvalidNestedLiteralBindingIsReportedBeforeFilesOrCapture()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-config-literal-binding-");
        try
        {
            var advances = 0;
            var validations = 0;
            var missing = new ConfigurationJsonFile(Path.Combine(directory.FullName, "private-missing.json"), Required: true);
            var registration = new ConfigurationRegistration(Settings, [new("active", null)],
                [new("private-port-source", "database", ConfigurationEnvironmentFormat.Text, [0])],
                missing, Defaults, _ => { validations++; return null; });

            var result = registration.ResolveCaptured("active", Capture());

            Assert.Null(result.Snapshot);
            Assert.Equal(InvalidBinding("$[\"database\"][\"port\"]"), result.Error);
            Assert.DoesNotContain("private-", result.Error.ToString());
            Assert.Equal(0, advances);
            Assert.Equal(0, validations);

            IEnumerable<KeyValuePair<string, string>> Capture()
            {
                advances++;
                yield return new("private-port-source", "5433");
            }
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public void StringAndRawTargetsKeepLiteralTextWhileJsonDecodesTypedValues()
    {
        var nested = new JsonScalarRecordSchema([new("note", JsonRecordFieldKind.NullableString)]);
        var schema = new JsonScalarRecordSchema([
            new("region", JsonRecordFieldKind.String),
            new("metadata", JsonRecordFieldKind.Record, NestedSchema: nested),
            new("raw", JsonRecordFieldKind.FieldValue),
            new("nullableRaw", JsonRecordFieldKind.NullableFieldValue),
            new("workers", JsonRecordFieldKind.Integer)
        ]);
        var registration = new ConfigurationRegistration(schema, [new("active", null)],
            [
                new("APP_REGION", "region", ConfigurationEnvironmentFormat.Text),
                new("APP_NOTE", "metadata", ConfigurationEnvironmentFormat.Text, [0]),
                new("APP_RAW", "raw", ConfigurationEnvironmentFormat.Text),
                new("APP_NULLABLE_RAW", "nullableRaw", ConfigurationEnvironmentFormat.Text),
                new("APP_WORKERS", "workers", ConfigurationEnvironmentFormat.Json)
            ]);

        var result = registration.ResolveCaptured("active",
            [
                new("APP_REGION", ""), new("APP_NOTE", "null"), new("APP_RAW", "false"),
                new("APP_NULLABLE_RAW", "true"), new("APP_WORKERS", "88")
            ]);

        Assert.Null(result.Error);
        var snapshot = Assert.IsType<JsonScalarRecord>(result.Snapshot);
        Assert.Equal("", snapshot.ValueAt(0));
        var metadata = Assert.IsType<JsonScalarRecord>(snapshot.ValueAt(1));
        Assert.Equal("null", metadata.ValueAt(0));
        Assert.Equal("false", Assert.IsType<JsonFieldValue>(snapshot.ValueAt(2)).Scalar);
        Assert.Equal("true", Assert.IsType<JsonFieldValue>(snapshot.ValueAt(3)).Scalar);
        Assert.Equal(88, snapshot.ValueAt(4));
    }

    private static ConfigurationResolutionError InvalidBinding(string path) =>
        new(ConfigurationLayer.EnvironmentValues, null, null, new(ConfigurationEnvironmentProblem.InvalidBinding, path));
}
