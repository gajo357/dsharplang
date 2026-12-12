using System.Collections;
using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationFileDeclarationTests
{
    private static readonly JsonScalarRecordSchema Settings = new([new("port", JsonRecordFieldKind.Integer)]);
    private static readonly byte[] Defaults = """{"port":80}"""u8.ToArray();
    private static readonly ConfigurationEnvironmentBinding Port = new("APP_PORT", "port", ConfigurationEnvironmentFormat.Json);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InvalidDeclarationsPrecedeEnvironmentAcquisition(bool process)
    {
        var absolute = Path.Combine(Path.GetFullPath(Path.GetTempPath()), "private-config-fixture.json");
        (ConfigurationJsonFile? Base, ConfigurationJsonFile? Selected, ConfigurationLayer Layer, ConfigurationFileProblem Problem)[] cases =
        [
            (new(absolute, false, 0), new("private-relative.json", false),
                ConfigurationLayer.BaseJson, ConfigurationFileProblem.InvalidSizeLimit),
            (null, new("private-relative.json", false), ConfigurationLayer.EnvironmentJson, ConfigurationFileProblem.InvalidPath),
            (new(absolute + '\0', false), null, ConfigurationLayer.BaseJson, ConfigurationFileProblem.InvalidPath)
        ];
        var acquisitions = 0;
        var validations = 0;
        foreach (var (baseFile, selected, layer, problem) in cases)
        {
            var registration = new ConfigurationRegistration(Settings, [new("active", selected)], [Port], baseFile,
                Defaults, _ => { validations++; return null; });
            var result = process
                ? registration.ResolveProcess("active", _ => { acquisitions++; throw new IOException("private-reader"); })
                : registration.ResolveCaptured("active", new FailingCapture(() => acquisitions++));

            Assert.Null(result.Snapshot);
            Assert.Equal(new(layer, problem, null), result.Error);
            Assert.DoesNotContain("private-", result.Error.ToString());
        }
        Assert.Equal(0, acquisitions);
        Assert.Equal(0, validations);
    }

    [Fact]
    public void SelectedDeclarationIsCheckedBeforeOpeningTheBaseFile()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-config-declaration-");
        try
        {
            var result = ConfigurationFileResolver.Resolve(Settings,
                new(Path.Combine(directory.FullName, "missing.json"), true), new("private-relative.json", false), Defaults);

            Assert.Null(result.Snapshot);
            Assert.Equal(new(ConfigurationLayer.EnvironmentJson, ConfigurationFileProblem.InvalidPath, null), result.Error);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void UnselectedFileDeclarationLeavesTheActiveProfileUsable()
    {
        var registration = new ConfigurationRegistration(Settings,
            [new("inactive", new("private-relative.json", false)), new("active", null)], [Port], defaults: Defaults);

        var observed = new List<string>();
        var result = registration.ResolveProcess("active", key => { observed.Add(key); return "83"; });

        Assert.Null(result.Error);
        Assert.Equal("APP_PORT", Assert.Single(observed));
        Assert.Equal(83, Assert.IsType<JsonScalarRecord>(result.Snapshot).ValueAt(0));
    }

    private sealed class FailingCapture(Action onAcquire) : IEnumerable<KeyValuePair<string, string>>
    {
        public IEnumerator<KeyValuePair<string, string>> GetEnumerator()
        {
            onAcquire();
            throw new IOException("private-enumerator");
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
