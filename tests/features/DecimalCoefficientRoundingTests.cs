using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class DecimalCoefficientRoundingTests
{
    [Fact]
    public async Task DecimalArithmeticRoundsAtTheCoefficientLimit()
    {
        const string source = """
            module Demo
            fn multiply(left: decimal, right: decimal): decimal { left * right }
            fn divide(left: decimal, right: decimal): decimal { left / right }
            """;
        var compiled = DSharpCompiler.Compile(source, "decimal-coefficient.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0,
            $"Expected decimal operators: {string.Join("; ", compiled.Diagnostics)}");
        await WithGenerated(compiled.CSharp!, type =>
        {
            var multiply = type.GetMethod("multiply", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
            var divide = type.GetMethod("divide", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
            var maximum = (BigInteger.One << 96) - 1;
            (int Denominator, decimal Factor)[] fractions = [(2, 0.5m), (4, 0.25m), (8, 0.125m), (10, 0.1m)];
            var tiesUp = 0;
            var tiesDown = 0;
            var nonTies = 0;
            foreach (var scale in new byte[] { 0, 1, 7, 20 })
            foreach (var offset in Enumerable.Range(0, 10))
            foreach (var sign in new[] { -1, 1 })
            foreach (var (denominator, factor) in fractions)
            {
                var coefficient = maximum - offset;
                var input = DecimalFromCoefficient(coefficient, sign < 0, scale);
                var (expected, tie, up, outputScale) = RoundedRational(coefficient, sign < 0, scale, denominator);
                Assert.True(outputScale < 28, "Expected coefficient-limited precision");
                var actualDivision = (decimal)divide.Invoke(null, [input, (decimal)denominator])!;
                var actualMultiplication = (decimal)multiply.Invoke(null, [input, factor])!;
                Assert.True(expected == actualDivision,
                    $"coefficient={coefficient} scale={scale} sign={sign} / {denominator}: expected {expected}, got {actualDivision}");
                Assert.True(expected == actualMultiplication,
                    $"coefficient={coefficient} scale={scale} sign={sign} * {factor}: expected {expected}, got {actualMultiplication}");
                if (!tie) nonTies++; else if (up) tiesUp++; else tiesDown++;
            }
            Assert.True(tiesUp > 0 && tiesDown > 0 && nonTies > 0,
                $"Expected both tie directions and neighbors; got {tiesUp}, {tiesDown}, {nonTies}");
        });
    }

    private static (decimal Value, bool Tie, bool Up, int Scale) RoundedRational(BigInteger coefficient, bool negative, byte inputScale, int denominator)
    {
        var divisor = BigInteger.Pow(10, inputScale) * denominator;
        var maximum = (BigInteger.One << 96) - 1;
        for (var outputScale = 28; outputScale >= 0; outputScale--)
        {
            var quotient = BigInteger.DivRem(coefficient * BigInteger.Pow(10, outputScale), divisor, out var remainder);
            var tie = remainder * 2 == divisor;
            var up = remainder * 2 > divisor || (tie && !quotient.IsEven);
            var rounded = quotient + (up ? BigInteger.One : BigInteger.Zero);
            if (rounded <= maximum) return (DecimalFromCoefficient(rounded, negative, (byte)outputScale), tie, up, outputScale);
        }
        throw new InvalidOperationException("Expected a representable result");
    }

    private static decimal DecimalFromCoefficient(BigInteger coefficient, bool negative, byte scale)
    {
        var mask = (BigInteger.One << 32) - 1;
        return new decimal(unchecked((int)(uint)(coefficient & mask)),
            unchecked((int)(uint)((coefficient >> 32) & mask)),
            unchecked((int)(uint)((coefficient >> 64) & mask)), negative, scale);
    }

    private static async Task WithGenerated(string csharp, Action<Type> verify)
    {
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-decimal-coefficient-" + Guid.NewGuid().ToString("N"));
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
            catch (OperationCanceledException) { build.Kill(true); throw new TimeoutException("Generated decimal coefficient build timed out."); }
            Assert.True(build.ExitCode == 0, await stdout + await stderr);
            var context = new AssemblyLoadContext("decimal-coefficient-" + Guid.NewGuid(), isCollectible: true);
            try { verify(context.LoadFromAssemblyPath(Path.Combine(directory, "bin/Debug/net11.0/Generated.dll")).GetType("DSharp.Generated.Demo")!); }
            finally { context.Unload(); }
        }
        finally { Directory.Delete(directory, true); }
    }
}
