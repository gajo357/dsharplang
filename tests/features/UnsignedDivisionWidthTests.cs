using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class UnsignedDivisionWidthTests
{
    private sealed record Width(string Name, ulong Maximum);
    private static readonly Width[] Widths =
    [
        new("byte", byte.MaxValue),
        new("ushort", ushort.MaxValue),
        new("uint", uint.MaxValue),
        new("ulong", ulong.MaxValue)
    ];

    [Fact]
    public async Task QuotientAndRemainderPreserveUnsignedBoundaries()
    {
        var declarations = new List<string> { "module Demo" };
        for (var i = 0; i < Widths.Length; i++)
        {
            var type = Widths[i].Name;
            declarations.Add($"fn quotient{i}(left: {type}, right: {type}): {type} {{ left / right }}");
            declarations.Add($"fn remainder{i}(left: {type}, right: {type}): {type} {{ left % right }}");
        }
        var compiled = DSharpCompiler.Compile(string.Join("\n", declarations), "unsigned-division-widths.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0,
            $"Expected checked unsigned operations: {string.Join("; ", compiled.Diagnostics)}");
        await WithGenerated(compiled.CSharp!, type =>
        {
            for (var i = 0; i < Widths.Length; i++)
            {
                var width = Widths[i];
                var quotient = type.GetMethod("quotient" + i, BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
                var remainder = type.GetMethod("remainder" + i, BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
                (ulong Left, ulong Right)[] cases =
                [
                    (0, 1), (1, 1), (1, width.Maximum), (width.Maximum, 1),
                    (width.Maximum, 2), (width.Maximum, 3), (width.Maximum, width.Maximum),
                    (width.Maximum, width.Maximum - 1), (width.Maximum - 1, width.Maximum)
                ];
                foreach (var (left, right) in cases)
                {
                    var operands = new[] { Box(width.Name, left), Box(width.Name, right) };
                    var q = new BigInteger(Convert.ToUInt64(quotient.Invoke(null, operands)));
                    var r = new BigInteger(Convert.ToUInt64(remainder.Invoke(null, operands)));
                    var a = new BigInteger(left); var b = new BigInteger(right);
                    Assert.Equal(a / b, q);
                    Assert.Equal(a % b, r);
                    Assert.Equal(a, q * b + r);
                    Assert.True(r >= BigInteger.Zero && r < b, $"{width.Name} remainder for {left}, {right}");
                }
                foreach (var method in new[] { quotient, remainder })
                {
                    var zero = Assert.Throws<TargetInvocationException>(() => method.Invoke(null,
                        [Box(width.Name, width.Maximum), Box(width.Name, 0)]));
                    Assert.IsType<DivideByZeroException>(zero.InnerException);
                }
            }
        });
    }

    private static object Box(string width, ulong value) => width switch
    {
        "byte" => (object)checked((byte)value),
        "ushort" => (object)checked((ushort)value),
        "uint" => (object)checked((uint)value),
        "ulong" => (object)value,
        _ => throw new InvalidOperationException(width)
    };

    private static async Task WithGenerated(string csharp, Action<Type> verify)
    {
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-unsigned-div-" + Guid.NewGuid().ToString("N"));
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
            catch (OperationCanceledException) { build.Kill(true); throw new TimeoutException("Generated unsigned arithmetic build timed out."); }
            Assert.True(build.ExitCode == 0, await stdout + await stderr);
            var context = new AssemblyLoadContext("unsigned-division-" + Guid.NewGuid(), isCollectible: true);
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
