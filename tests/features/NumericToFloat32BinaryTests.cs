using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class NumericToFloat32BinaryTests
{
    [Fact]
    public async Task BinaryNarrowingUsesExactRangeAndNearestEven()
    {
        const string source = """
            module Demo
            import Numeric
            fn narrow(value: float): Result<float32, ValueError> { Numeric.toFloat32(value) }
            fn identity(value: float32): Result<float32, ValueError> { toFloat32(value) }
            fn inferred() { Numeric.toFloat32(1.5) }
            """;
        var compiled = DSharpCompiler.Compile(source, "numeric-narrow.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0, string.Join("; ", compiled.Diagnostics));
        await WithGenerated(compiled.CSharp!, type =>
        {
            var narrow = type.GetMethod("narrow", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
            var identity = type.GetMethod("identity", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
            var max = (double)float.MaxValue;
            double[] boundaries = [double.MinValue, -double.PositiveInfinity, -Math.BitIncrement(max), -max, -1d, -Math.ScaleB(3d, -150), -Math.ScaleB(1d, -150), -double.Epsilon, -0d, 0d, double.Epsilon, Math.ScaleB(1d, -150), Math.ScaleB(3d, -150), 1d, 1d + Math.ScaleB(1d, -24), 1d + Math.ScaleB(3d, -24), max, Math.BitIncrement(max), double.MaxValue, double.PositiveInfinity, double.NaN];
            foreach (var value in boundaries) CheckNarrow(narrow, value);
            ulong bits = 0x9e3779b97f4a7c15UL;
            for (var i = 0; i < 2048; i++)
            {
                bits ^= bits << 13; bits ^= bits >> 7; bits ^= bits << 17;
                CheckNarrow(narrow, BitConverter.Int64BitsToDouble(unchecked((long)bits)));
            }
            float[] values = [float.MinValue, -1f, -float.Epsilon, -0f, 0f, float.Epsilon, float.BitIncrement(1f), float.MaxValue, float.NegativeInfinity, float.PositiveInfinity, float.NaN];
            foreach (var value in values)
            {
                var actual = Success(identity.Invoke(null, [value])!);
                if (float.IsNaN(value)) Assert.True(float.IsNaN(actual));
                else Assert.Equal(value, actual);
            }
            Assert.Equal(1.5f, Success(type.GetMethod("inferred", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!.Invoke(null, null)!));
        });
    }

    private static void CheckNarrow(MethodInfo method, double input)
    {
        var result = method.Invoke(null, [input])!;
        var expected = ExpectedBits(input);
        if (expected is null)
        {
            Assert.Equal(1, Tag(result));
            Assert.Equal(1, Tag(Item(result, 1))); // ValueError.OutOfRange
            return;
        }
        var actual = Success(result);
        var expectedBits = expected.Value;
        if ((expectedBits & 0x7fffffffU) > 0x7f800000U) Assert.True(float.IsNaN(actual));
        else if ((expectedBits & 0x7fffffffU) == 0) Assert.Equal(0f, actual); // zero sign is outside this slice
        else Assert.Equal(expectedBits, unchecked((uint)BitConverter.SingleToInt32Bits(actual)));
    }

    // Build the binary32 result from the exact binary64 integer significand and
    // power of two, applying the range rule before nearest-even rounding.
    private static uint? ExpectedBits(double value)
    {
        var bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(value));
        var sign = (uint)(bits >> 63) << 31;
        var exponent = (int)((bits >> 52) & 0x7ff);
        var fraction = bits & ((1UL << 52) - 1);
        if (exponent == 0x7ff) return sign | (fraction == 0 ? 0x7f800000U : 0x7fc00000U);
        var coefficient = new BigInteger(exponent == 0 ? fraction : fraction | (1UL << 52));
        if (coefficient.IsZero) return 0;
        var scale = exponent == 0 ? -1074 : exponent - 1023 - 52;
        var maximum = ((BigInteger.One << 24) - 1) << 104;
        if (scale >= 0 ? (coefficient << scale) > maximum : coefficient > (maximum << -scale)) return null;
        var highest = checked((int)coefficient.GetBitLength() - 1 + scale);
        var quantum = highest >= -126 ? highest - 23 : -149;
        var rounded = RoundPowerOfTwo(coefficient, scale - quantum);
        if (highest < -126)
            return sign | (uint)rounded; // 2^23 naturally becomes the smallest normal
        if (rounded == (BigInteger.One << 24)) { rounded >>= 1; highest++; }
        return sign | ((uint)(highest + 127) << 23) | (uint)(rounded - (BigInteger.One << 23));
    }

    private static BigInteger RoundPowerOfTwo(BigInteger value, int shift)
    {
        if (shift >= 0) return value << shift;
        var divisorBits = -shift;
        var quotient = value >> divisorBits;
        var remainder = value - (quotient << divisorBits);
        var half = BigInteger.One << (divisorBits - 1);
        return remainder > half || (remainder == half && !quotient.IsEven) ? quotient + 1 : quotient;
    }

    [Fact]
    public async Task ArgumentsAreEvaluatedOnceAndSupportAwaitAndFaults()
    {
        const string source = """
            module Demo
            import Numeric
            fn tick(): float { 1.5 }
            fn once(): Result<float32, ValueError> { Numeric.toFloat32(tick()) }
            fn early(): Result<float32, ValueError> { Numeric.toFloat32(if true { return Error(ValueError.NonFinite) } else { 1.0 }) }
            async fn number(): float { 1.5 }
            async fn asyncRun(): Result<float32, ValueError> { Numeric.toFloat32(await number()) }
            fn fail(): float { let bad = 1 / 0
                1.0 }
            fn fault(): Result<float32, ValueError> { Numeric.toFloat32(fail()) }
            """;
        var compiled = DSharpCompiler.Compile(source, "numeric-narrow-effects.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0, string.Join("; ", compiled.Diagnostics));
        var wrapper = Assert.Single(Regex.Matches(compiled.CSharp!, @"public static double @tick\(\) => (?<container>[A-Za-z_][A-Za-z0-9_]*)\.@(?<target>__dsharp_module_symbol_[0-9]+)\(\);").Cast<Match>());
        var target = wrapper.Groups["target"].Value;
        var signature = "    public static double @" + target + "()";
        Assert.Single(Regex.Matches(compiled.CSharp!, Regex.Escape(signature)).Cast<Match>());
        var replacement = "    private static int __numericTestCount;\n" +
            "    public static int __numericTestRead() => __numericTestCount;\n" +
            "    public static double @" + target + "() { __numericTestCount++; return @" + target + "_original(); }\n" +
            "    public static double @" + target + "_original()";
        await WithGenerated(compiled.CSharp!.Replace(signature, replacement, StringComparison.Ordinal), type =>
        {
            var flags = BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy;
            Assert.Equal(1.5f, Success(type.GetMethod("once", flags)!.Invoke(null, null)!));
            var counter = type.Assembly.GetTypes().Select(t => t.GetMethod("__numericTestRead", BindingFlags.Public | BindingFlags.Static)).Single(m => m is not null)!;
            Assert.Equal(1, counter.Invoke(null, null));
            Assert.Equal(1, Tag(type.GetMethod("early", flags)!.Invoke(null, null)!));
            var pending = (Task)type.GetMethod("asyncRun", flags)!.Invoke(null, null)!;
            pending.GetAwaiter().GetResult();
            Assert.Equal(1.5f, Success(pending.GetType().GetProperty("Result")!.GetValue(pending)!));
            var fault = Assert.Throws<TargetInvocationException>(() => type.GetMethod("fault", flags)!.Invoke(null, null));
            Assert.IsType<DivideByZeroException>(fault.InnerException);
        });
    }

    [Fact]
    public void ImportsInvalidSourcesAndUserPrecedenceAreChecked()
    {
        foreach (var source in new[] {
            "module Demo\nfn run(): Result<float32, ValueError> { Numeric.toFloat32(1.0) }",
            "module Demo\nimport Numeric\nfn run(): Result<float32, ValueError> { Numeric.toFloat32() }",
            "module Demo\nimport Numeric\nfn run(): Result<float32, ValueError> { Numeric.toFloat32(1.0, 2.0) }",
            "module Demo\nimport Numeric\nfn run(): Result<float32, ValueError> { Numeric.toFloat32(true) }",
            "module Demo\nimport Numeric\nfn run(): Result<float32, ValueError> { Numeric.toFloat32(\"not numeric\") }",
            "module Demo\nimport Numeric\nfn run(value: float?): Result<float32, ValueError> { Numeric.toFloat32(value) }",
            "module Demo\nimport Numeric\nfn run(): Result<float32, ValueError> { Numeric.toFloat32<float>(1.0) }"
        })
        {
            var result = DSharpCompiler.Compile(source, "invalid-narrow.ds");
            Assert.Null(result.CSharp);
            Assert.NotEmpty(result.Diagnostics);
        }
        var user = DSharpCompiler.Compile(new[] {
            new SourceFile("numeric.ds", "module Numeric\nfn toFloat32(value: int): int { value + 1 }"),
            new SourceFile("app.ds", "module App\nimport Numeric\nfn run(): int { Numeric.toFloat32(41) }")
        });
        Assert.True(user.CSharp is not null && user.Diagnostics.Count == 0, string.Join("; ", user.Diagnostics));
        var local = DSharpCompiler.Compile("module Demo\nimport Numeric\nfn toFloat32(value: int): int { value + 1 }\nfn run(): int { toFloat32(41) }");
        Assert.True(local.CSharp is not null && local.Diagnostics.Count == 0, string.Join("; ", local.Diagnostics));
    }

    private static int Tag(object value) => (int)value.GetType().GetProperty("__dsharp_tag", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(value)!;
    private static object Item(object value, int tag) => value.GetType().GetProperty($"__dsharp_case_{tag}_item_0", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(value)!;
    private static float Success(object value) { Assert.Equal(0, Tag(value)); return Assert.IsType<float>(Item(value, 0)); }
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
