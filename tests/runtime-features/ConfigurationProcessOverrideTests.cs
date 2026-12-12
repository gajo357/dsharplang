using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationProcessOverrideTests
{
    private static readonly JsonScalarRecordSchema Service = new(
        [new("limit", JsonRecordFieldKind.Integer), new("label", JsonRecordFieldKind.String)]);
    private static readonly JsonScalarRecordSchema Settings = new(
        [new("port", JsonRecordFieldKind.Integer), new("service", JsonRecordFieldKind.Record, NestedSchema: Service),
            new("region", JsonRecordFieldKind.String)]);
    private static readonly byte[] Defaults = """{"port":80,"service":{"limit":5,"label":"fallback"},"region":"default"}"""u8.ToArray();
    private static readonly ConfigurationEnvironmentBinding Port = new("APP_PORT", "port", ConfigurationEnvironmentFormat.Json);
    private static readonly ConfigurationEnvironmentBinding Limit = new("APP_LIMIT", "service", ConfigurationEnvironmentFormat.Json, [0]);
    private static readonly ConfigurationEnvironmentBinding ServiceObject = new("APP_SERVICE", "service", ConfigurationEnvironmentFormat.Json);
    private static readonly ConfigurationEnvironmentBinding Region = new("APP_REGION", "region", ConfigurationEnvironmentFormat.Text);

    public enum InvalidCase { ScalarType, NestedRange, UnknownNestedMember }

    [Theory]
    [InlineData(InvalidCase.ScalarType)]
    [InlineData(InvalidCase.NestedRange)]
    [InlineData(InvalidCase.UnknownNestedMember)]
    public void TypedFailureStopsTheNextApprovedLookup(InvalidCase invalid)
    {
        var (binding, input, code, path) = invalid switch
        {
            InvalidCase.ScalarType => (Port, "\"private-type-fixture\"", JsonScalarErrorCode.TypeMismatch, "$[\"port\"]"),
            InvalidCase.NestedRange => (Limit, "2147483648", JsonScalarErrorCode.InvalidInteger, "$[\"service\"][\"limit\"]"),
            InvalidCase.UnknownNestedMember => (ServiceObject, """{"private-field":"private-value"}""",
                JsonScalarErrorCode.UnknownField, "$[\"service\"]"),
            _ => throw new ArgumentOutOfRangeException(nameof(invalid))
        };
        var reads = new List<string>();
        var validations = 0;
        var registration = new ConfigurationRegistration(Settings, [new("active", null)], [binding, Region],
            defaults: Defaults, validateDomain: _ => { validations++; return null; });

        var rejected = registration.ResolveProcess("active", key =>
        {
            reads.Add(key);
            if (key == binding.SourceKey) return input;
            throw new IOException("private-later-lookup");
        });

        Assert.Null(rejected.Snapshot);
        Assert.Equal(new(ConfigurationLayer.EnvironmentValues, null, new JsonScalarError(code, path)), rejected.Error);
        Assert.DoesNotContain("private-", rejected.Error.ToString());
        Assert.Equal(binding.SourceKey, Assert.Single(reads));
        Assert.Equal(0, validations);
    }

    [Fact]
    public void PartialRecordOverrideKeepsRequiredFieldsFromDefaults()
    {
        var reads = new List<string>();
        var registration = new ConfigurationRegistration(Settings, [new("active", null)], [ServiceObject, Region],
            defaults: Defaults);
        var result = registration.ResolveProcess("active", key =>
        {
            reads.Add(key);
            return key == ServiceObject.SourceKey ? """{"limit":8}""" : "configured";
        });

        Assert.Null(result.Error);
        Assert.Equal([ServiceObject.SourceKey, Region.SourceKey], reads);
        var snapshot = Assert.IsType<JsonScalarRecord>(result.Snapshot);
        var service = Assert.IsType<JsonScalarRecord>(snapshot.ValueAt(1));
        Assert.Equal(8, service.ValueAt(0));
        Assert.Equal("fallback", service.ValueAt(1));
        Assert.Equal("configured", snapshot.ValueAt(2));
    }
}
