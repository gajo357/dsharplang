using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class DecimalArithmeticRoundingTests
{
    [Fact]
    public async Task DecimalArithmeticRoundsExactTiesToEvenAtMinimumQuantum()
    {
        const string source = """
            module Demo
            fn add(left: decimal, right: decimal): decimal { left + right }
            fn subtract(left: decimal, right: decimal): decimal { left - right }
            fn multiply(left: decimal, right: decimal): decimal { left * right }
            fn divide(left: decimal, right: decimal): decimal { left / right }
            """;
        var compiled = DSharpCompiler.Compile(source, "decimal-rounding.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0,
            $"Expected decimal operators: {string.Join("; ", compiled.Diagnostics)}");
        await WithGenerated(compiled.CSharp!, type =>
        {
            var add = Method(type, "add");
            var subtract = Method(type, "subtract");
            var multiply = Method(type, "multiply");
            var divide = Method(type, "divide");
            (int Denominator, decimal Factor)[] fractions = [(2, 0.5m), (4, 0.25m), (8, 0.125m), (10, 0.1m)];
            var tieUp = 0;
            var tieDown = 0;
            foreach (var (denominator, factor) in fractions)
            for (var coefficient = -9; coefficient <= 9; coefficient++)
            {
                var expectedQuanta = RoundToEven(coefficient, denominator);
                var expected = Quantum(expectedQuanta);
                var value = Quantum(coefficient);
                var divided = (decimal)divide.Invoke(null, [value, (decimal)denominator])!;
                var multiplied = (decimal)multiply.Invoke(null, [value, factor])!;
                Assert.True(expected == divided,
                    $"{coefficient} quanta / {denominator}: expected {expected}, got {divided}");
                Assert.True(expected == multiplied,
                    $"{coefficient} quanta * {factor}: expected {expected}, got {multiplied}");
                var magnitude = BigInteger.Abs(coefficient);
                var quotient = BigInteger.DivRem(magnitude, denominator, out var remainder);
                if (remainder * 2 == denominator)
                {
                    if (quotient.IsEven) tieDown++; else tieUp++;
                }
            }
            Assert.True(tieUp > 0 && tieDown > 0, "Both even-tie directions must be exercised");
            Fault<OverflowException>(add, decimal.MaxValue, 1m);
            Fault<OverflowException>(subtract, decimal.MinValue, 1m);
            Fault<OverflowException>(multiply, decimal.MaxValue, 2m);
            Fault<OverflowException>(multiply, decimal.MinValue, 2m);
            Fault<DivideByZeroException>(divide, 1m, 0m);
            Assert.Equal(decimal.MaxValue, multiply.Invoke(null, [decimal.MinValue, -1m]));
        });
    }

    private static int RoundToEven(int numerator, int denominator)
    {
        var magnitude = BigInteger.Abs(numerator);
        var quotient = BigInteger.DivRem(magnitude, denominator, out var remainder);
        if (remainder * 2 > denominator || (remainder * 2 == denominator && !quotient.IsEven)) quotient++;
        return (int)(numerator < 0 ? -quotient : quotient);
    }

    private static decimal Quantum(int coefficient) => new(Math.Abs(coefficient), 0, 0, coefficient < 0, 28);
    private static MethodInfo Method(Type type, string name) => type.GetMethod(name,
        BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
    private static void Fault<T>(MethodInfo method, decimal left, decimal right) where T : Exception
    {
        var fault = Assert.Throws<TargetInvocationException>(() => method.Invoke(null, [left, right]));
        Assert.IsType<T>(fault.InnerException);
    }

    private static async Task WithGenerated(string csharp, Action<Type> verify)
    {
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-decimal-round-" + Guid.NewGuid().ToString("N"));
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
            catch (OperationCanceledException) { build.Kill(true); throw new TimeoutException("Generated decimal arithmetic build timed out."); }
            Assert.True(build.ExitCode == 0, await stdout + await stderr);
            var context = new AssemblyLoadContext("decimal-round-" + Guid.NewGuid(), isCollectible: true);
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
