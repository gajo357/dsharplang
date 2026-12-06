using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class NumericToFloatWideningTests
{
    [Fact]
    public async Task WideningAndIdentityReturnTypedResultsForFiniteAndSpecialValues()
    {
        const string source = """
            module Demo
            import Numeric
            fn widen(value: float32): Result<float, ValueError> { Numeric.toFloat(value) }
            fn identity(value: float): Result<float, ValueError> { toFloat(value) }
            fn inferred() { Numeric.toFloat(1.5f) }
            """;
        var compiled = DSharpCompiler.Compile(source, "numeric-widening.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0, string.Join("; ", compiled.Diagnostics));
        await WithGenerated(compiled.CSharp!, type =>
        {
            float[] inputs32 = [float.MinValue, -1f, -float.Epsilon, -0f, 0f, float.Epsilon, float.BitIncrement(1f), float.MaxValue, float.NegativeInfinity, float.PositiveInfinity, float.NaN];
            double[] inputs64 = [double.MinValue, -1d, -double.Epsilon, -0d, 0d, double.Epsilon, double.BitIncrement(1d), double.MaxValue, double.NegativeInfinity, double.PositiveInfinity, double.NaN];
            foreach (var value in inputs32) Check(type, "widen", value, ExactBinary32(value));
            foreach (var value in inputs64) Check(type, "identity", value, value);
            Check(type, "inferred", null, 1.5d);
        });
    }

    [Fact]
    public async Task ArgumentExecutesOnceAndFaultIsPropagated()
    {
        const string source = """
            module Demo
            import Numeric
            fn tick(): float32 { 1.5f }
            fn once(): Result<float, ValueError> { Numeric.toFloat(tick()) }
            fn early(): Result<float, ValueError> { Numeric.toFloat(if true { return Error(ValueError.NonFinite) } else { 1.0 }) }
            async fn number(): float32 { 1.5f }
            async fn asyncRun(): Result<float, ValueError> { Numeric.toFloat(await number()) }
            fn fail(): float { let bad = 1 / 0
                1.0 }
            fn fault(): Result<float, ValueError> { Numeric.toFloat(fail()) }
            """;
        var compiled = DSharpCompiler.Compile(source, "numeric-float-once.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0, string.Join("; ", compiled.Diagnostics));
        var match = Assert.Single(Regex.Matches(compiled.CSharp!, @"public static float @tick\(\) => (?<container>[A-Za-z_][A-Za-z0-9_]*)\.@(?<target>__dsharp_module_symbol_[0-9]+)\(\);").Cast<Match>());
        var target = match.Groups["target"].Value;
        var signature = "    public static float @" + target + "()";
        Assert.Single(Regex.Matches(compiled.CSharp!, Regex.Escape(signature)).Cast<Match>());
        var replacement = "    private static int __numericTestCount;\n" +
            "    public static int __numericTestRead() => __numericTestCount;\n" +
            "    public static float @" + target + "() { __numericTestCount++; return @" + target + "_original(); }\n" +
            "    public static float @" + target + "_original()";
        await WithGenerated(compiled.CSharp!.Replace(signature, replacement, StringComparison.Ordinal), type =>
        {
            Check(type, "once", null, 1.5d);
            var counter = type.Assembly.GetTypes().Select(t => t.GetMethod("__numericTestRead", BindingFlags.Public | BindingFlags.Static)).Single(m => m is not null)!;
            Assert.Equal(1, counter.Invoke(null, null));
            var early = type.GetMethod("early", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!.Invoke(null, null)!;
            var earlyTag = (int)early.GetType().GetProperty("__dsharp_tag", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(early)!;
            Assert.Equal(1, earlyTag);
            var pending = (Task)type.GetMethod("asyncRun", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!.Invoke(null, null)!;
            pending.GetAwaiter().GetResult();
            var asyncResult = pending.GetType().GetProperty("Result")!.GetValue(pending)!;
            Assert.Equal(0, (int)asyncResult.GetType().GetProperty("__dsharp_tag", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(asyncResult)!);
            Assert.Equal(1.5d, Assert.IsType<double>(asyncResult.GetType().GetProperty("__dsharp_case_0_item_0", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(asyncResult)));
            var fault = Assert.Throws<TargetInvocationException>(() => type.GetMethod("fault", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!.Invoke(null, null));
            Assert.IsType<DivideByZeroException>(fault.InnerException);
        });
    }

    [Fact]
    public void ImportsUnsupportedSourcesAndUserPrecedenceAreChecked()
    {
        foreach (var source in new[] {
            "module Demo\nfn run(): Result<float, ValueError> { Numeric.toFloat(1.0) }",
            "module Demo\nimport Numeric\nfn run(): Result<float, ValueError> { Numeric.toFloat() }",
            "module Demo\nimport Numeric\nfn run(): Result<float, ValueError> { Numeric.toFloat(1.0, 2.0) }",
            "module Demo\nimport Numeric\nfn run(): Result<float, ValueError> { Numeric.toFloat(\"not numeric\") }",
            "module Demo\nimport Numeric\nfn run(): Result<float, ValueError> { Numeric.toFloat(true) }",
            "module Demo\nimport Numeric\nfn run(value: float?): Result<float, ValueError> { Numeric.toFloat(value) }",
            "module Demo\nimport Numeric\nfn run(): Result<float, ValueError> { Numeric.toFloat<float>(1.0) }"
        })
        {
            var result = DSharpCompiler.Compile(source, "invalid-float.ds");
            Assert.Null(result.CSharp);
            Assert.NotEmpty(result.Diagnostics);
        }
        var user = DSharpCompiler.Compile(new[] {
            new SourceFile("numeric.ds", "module Numeric\nfn toFloat(value: int): int { value + 1 }"),
            new SourceFile("app.ds", "module App\nimport Numeric\nfn run(): int { Numeric.toFloat(41) }")
        });
        Assert.True(user.CSharp is not null && user.Diagnostics.Count == 0, string.Join("; ", user.Diagnostics));
        var local = DSharpCompiler.Compile("module Demo\nimport Numeric\nfn toFloat(value: int): int { value + 1 }\nfn run(): int { toFloat(41) }");
        Assert.True(local.CSharp is not null && local.Diagnostics.Count == 0, string.Join("; ", local.Diagnostics));
        var shadow = DSharpCompiler.Compile(new[] {
            new SourceFile("values.ds", "module Values\ntype Numeric { | Mine(int) }\nfn create(): Numeric { Numeric.Mine(1) }"),
            new SourceFile("other.ds", "module Other\nimport Numeric\nfn convert(): Result<float, ValueError> { Numeric.toFloat(1.0f) }")
        });
        Assert.True(shadow.CSharp is not null && shadow.Diagnostics.Count == 0, string.Join("; ", shadow.Diagnostics));
    }

    private static void Check(Type type, string methodName, object? value, double expected)
    {
        var method = type.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
        var result = method.Invoke(null, value is null ? null : [value])!;
        var tag = (int)result.GetType().GetProperty("__dsharp_tag", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(result)!;
        Assert.Equal(0, tag);
        var actual = Assert.IsType<double>(result.GetType().GetProperty("__dsharp_case_0_item_0", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(result));
        if (double.IsNaN(expected)) Assert.True(double.IsNaN(actual));
        else Assert.Equal(expected, actual);
    }
    private static double ExactBinary32(float value)
    {
        var bits = (uint)BitConverter.SingleToInt32Bits(value);
        var exponent = (int)((bits >> 23) & 0xff);
        var fraction = bits & 0x7fffff;
        if (exponent == 0xff)
            return fraction == 0 ? ((bits >> 31) == 0 ? double.PositiveInfinity : double.NegativeInfinity) : double.NaN;
        var coefficient = exponent == 0 ? fraction : fraction | (1u << 23);
        var scale = exponent == 0 ? -149 : exponent - 127 - 23;
        var magnitude = Math.ScaleB(coefficient, scale);
        return (bits >> 31) == 0 ? magnitude : -magnitude;
    }
    private static async Task WithGenerated(string csharp, Action<Type> verify, string module = "Demo")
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
                verify(assembly.GetType("DSharp.Generated." + module)!);
            }
            finally { context.Unload(); }
        }
        finally { Directory.Delete(directory, true); }
    }
}
