using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationDomainTests
{
    private static readonly JsonScalarRecordSchema Settings = new(
    [
        new("minimum", JsonRecordFieldKind.Integer),
        new("maximum", JsonRecordFieldKind.Integer),
        new("credential", JsonRecordFieldKind.String)
    ]);
    private static readonly byte[] Defaults = """{"minimum":10,"maximum":20,"credential":"protected-value"}"""u8.ToArray();

    [Fact]
    public void ValidatesTheEffectiveFileAndEnvironmentValuesOnce()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-config-domain-");
        try
        {
            var path = Path.Combine(directory.FullName, "base.json");
            File.WriteAllText(path, """{"minimum":25}""");
            var candidates = new List<JsonScalarRecord>();
            var result = ConfigurationEnvironmentResolver.Resolve(Settings,
                [new("APP_MAX", "maximum", ConfigurationEnvironmentFormat.Json)], [new("APP_MAX", "30")],
                baseJson: new(path, Required: true), defaults: Defaults, validateDomain: candidate =>
                {
                    candidates.Add(candidate);
                    return CheckRange(candidate);
                });

            Assert.Null(result.Error);
            var candidate = Assert.Single(candidates);
            Assert.Same(candidate, result.Snapshot);
            Assert.Equal(25, candidate.ValueAt(0));
            Assert.Equal(30, candidate.ValueAt(1));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void CrossFieldRejectionReturnsOnlyASchemaOwnedPath()
    {
        var overrideValue = """{"minimum":30}"""u8.ToArray();
        var field = ConfigurationFileResolver.Resolve(Settings, defaults: Defaults,
            environmentValues: overrideValue, validateDomain: CheckRange);
        Assert.Null(field.Snapshot);
        Assert.Equal(DomainError(ConfigurationDomainProblem.Rejected, "$[\"maximum\"]"), field.Error);

        var whole = ConfigurationFileResolver.Resolve(Settings, defaults: Defaults,
            validateDomain: _ => new ConfigurationDomainRejection());
        Assert.Null(whole.Snapshot);
        Assert.Equal(DomainError(ConfigurationDomainProblem.Rejected, "$"), whole.Error);
    }

    [Fact]
    public void BadBindingsSkipValidationAndValidatorFailuresStayRedacted()
    {
        var invalid = """{"minimum":"protected-input"}"""u8.ToArray();
        var calls = 0;
        var binding = ConfigurationFileResolver.Resolve(Settings, defaults: Defaults, environmentValues: invalid,
            validateDomain: _ => { calls++; return null; });
        Assert.Equal(0, calls);
        Assert.Null(binding.Snapshot);
        Assert.Equal(new(ConfigurationLayer.EnvironmentValues, null, new(JsonScalarErrorCode.TypeMismatch, "$[\"minimum\"]")),
            binding.Error);

        var throwing = ConfigurationFileResolver.Resolve(Settings, defaults: Defaults,
            validateDomain: candidate => throw new InvalidOperationException((string)candidate.ValueAt(2)!));
        Assert.Null(throwing.Snapshot);
        Assert.Equal(DomainError(ConfigurationDomainProblem.ValidatorFailed, "$"), throwing.Error);

        foreach (var badIndex in new[] { -1, Settings.Count })
        {
            var invalidIndex = ConfigurationFileResolver.Resolve(Settings, defaults: Defaults,
                validateDomain: _ => new ConfigurationDomainRejection(badIndex));
            Assert.Null(invalidIndex.Snapshot);
            Assert.Equal(DomainError(ConfigurationDomainProblem.ValidatorFailed, "$"), invalidIndex.Error);
        }
    }

    private static ConfigurationDomainRejection? CheckRange(JsonScalarRecord candidate) =>
        (int)candidate.ValueAt(0)! <= (int)candidate.ValueAt(1)! ? null : new(1);

    private static ConfigurationResolutionError DomainError(ConfigurationDomainProblem problem, string path) =>
        new(null, null, null, DomainError: new(problem, path));
}
