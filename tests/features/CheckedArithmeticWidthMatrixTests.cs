using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class CheckedArithmeticWidthMatrixTests
{
    private sealed record Width(string Name, BigInteger Minimum, BigInteger Maximum);
    private static readonly Width[] Widths =
    [
        new("sbyte", sbyte.MinValue, sbyte.MaxValue),
        new("byte", byte.MinValue, byte.MaxValue),
        new("short", short.MinValue, short.MaxValue),
        new("ushort", ushort.MinValue, ushort.MaxValue),
        new("int", int.MinValue, int.MaxValue),
        new("uint", uint.MinValue, uint.MaxValue),
        new("long", long.MinValue, long.MaxValue),
        new("ulong", ulong.MinValue, ulong.MaxValue)
    ];

    [Fact]
    public async Task CheckedAdditionSubtractionAndMultiplicationMatchIntegerBounds()
    {
        var declarations = new List<string> { "module Demo" };
        for (var i = 0; i < Widths.Length; i++)
        {
            var type = Widths[i].Name;
            declarations.Add($"fn add{i}(left: {type}, right: {type}): {type} {{ left + right }}");
            declarations.Add($"fn subtract{i}(left: {type}, right: {type}): {type} {{ left - right }}");
            declarations.Add($"fn multiply{i}(left: {type}, right: {type}): {type} {{ left * right }}");
        }
        var compiled = DSharpCompiler.Compile(string.Join("\n", declarations), "checked-width-matrix.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0,
            $"Expected checked width operations: {string.Join("; ", compiled.Diagnostics)}");
        await WithGenerated(compiled.CSharp!, type =>
        {
            for (var i = 0; i < Widths.Length; i++)
            {
                var width = Widths[i];
                var values = new[] { width.Minimum, width.Minimum + 1, width.Minimum / 2 - 1,
                    width.Minimum / 2, -new BigInteger(2), -BigInteger.One, BigInteger.Zero,
                    BigInteger.One, new BigInteger(2), width.Maximum / 2, width.Maximum / 2 + 1,
                    width.Maximum - 1, width.Maximum }
                    .Where(value => value >= width.Minimum && value <= width.Maximum).Distinct().ToArray();
                (string Name, Func<BigInteger, BigInteger, BigInteger> Reference)[] operations =
                [
                    ("add", (left, right) => left + right),
                    ("subtract", (left, right) => left - right),
                    ("multiply", (left, right) => left * right)
                ];
                foreach (var (name, reference) in operations)
                {
                    var method = type.GetMethod(name + i, BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
                    Assert.NotNull(method);
                    var successful = 0;
                    var overflows = 0;
                    foreach (var left in values)
                    foreach (var right in values)
                    {
                        var expected = reference(left, right);
                        var operands = new[] { Box(width.Name, left), Box(width.Name, right) };
                        if (expected < width.Minimum || expected > width.Maximum)
                        {
                            var fault = Assert.Throws<TargetInvocationException>(() => method.Invoke(null, operands));
                            Assert.IsType<OverflowException>(fault.InnerException);
                            overflows++;
                        }
                        else
                        {
                            var actual = new BigInteger(Convert.ToDecimal(method.Invoke(null, operands)));
                            Assert.True(expected == actual,
                                $"{width.Name} {name}({left}, {right}) expected {expected}, got {actual}");
                            successful++;
                        }
                    }
                    Assert.True(successful > 0 && overflows > 0, $"{width.Name} {name} must exercise both outcomes");
                }
            }
        });
    }

    private static object Box(string width, BigInteger value) => width switch
    {
        "sbyte" => (object)(sbyte)value,
        "byte" => (object)(byte)value,
        "short" => (object)(short)value,
        "ushort" => (object)(ushort)value,
        "int" => (object)(int)value,
        "uint" => (object)(uint)value,
        "long" => (object)(long)value,
        "ulong" => (object)(ulong)value,
        _ => throw new InvalidOperationException(width)
    };

    private static async Task WithGenerated(string csharp, Action<Type> verify)
    {
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-checked-width-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.cs"), csharp);
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net11.0</TargetFramework><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup></Project>");
            await File.WriteAllTextAsync(Path.Combine(directory, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}");
            await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var arg in new[] { "build", "Generated.csproj", "--nologo", "--verbosity", "quiet" }) start.ArgumentList.Add(arg);
            using var build = Process.Start(start)!;
            var stdout = build.StandardOutput.ReadToEndAsync(); var stderr = build.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            try { await build.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { build.Kill(true); throw new TimeoutException("Generated checked arithmetic build timed out."); }
            Assert.True(build.ExitCode == 0, await stdout + await stderr);
            var context = new AssemblyLoadContext("checked-width-" + Guid.NewGuid(), isCollectible: true);
            try
            {
                var assembly = context.LoadFromAssemblyPath(Path.Combine(directory, "bin/Debug/net11.0/Generated.dll"));
                verify(assembly.GetType("DSharp.Generated.Demo")!);
            }
            finally { context.Unload(); }
        }
        finally { Directory.Delete(directory, true); }
    }
}
