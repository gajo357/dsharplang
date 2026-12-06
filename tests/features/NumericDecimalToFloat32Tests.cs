using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class NumericDecimalToFloat32Tests
{
    [Fact]
    public async Task DecimalInputsRoundToNearestBinary32FromExactValues()
    {
        const string source = """
            module Demo
            import Numeric
            fn convert(value: decimal): Result<float32, ValueError> { Numeric.toFloat32(value) }
            fn inferred() { toFloat32(0.1m) }
            """;
        var compiled = DSharpCompiler.Compile(source, "decimal-float32.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0, string.Join("; ", compiled.Diagnostics));
        await WithGenerated(compiled.CSharp!, type =>
        {
            var method = type.GetMethod("convert", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
            decimal[] boundaries = [decimal.MinValue, decimal.MaxValue, -16777219m, -16777217m, -1.2300m, -0.1m, -0.0000000000000000000000000001m, new decimal(0, 0, 0, true, 28), 0m, 0.0000000000000000000000000001m, 0.1m, 1.2300m, 16777217m, 16777219m,
                1.0000000596046447753906249999m, 1.0000000596046447753906250000m, 1.0000000596046447753906250001m,
                -1.0000000596046447753906249999m, -1.0000000596046447753906250000m, -1.0000000596046447753906250001m,
                1.0000001788139343261718750000m];
            foreach (var input in boundaries) Check(method, input);
            Assert.Equal(1f, Value(method.Invoke(null, [1.0000000596046447753906249999m])!));
            Assert.Equal(float.BitIncrement(1f), Value(method.Invoke(null, [1.0000000596046447753906250001m])!));
            ulong bits = 0x9e3779b97f4a7c15UL;
            for (var i = 0; i < 1024; i++)
            {
                bits ^= bits << 13; bits ^= bits >> 7; bits ^= bits << 17;
                var lo = unchecked((int)bits);
                bits ^= bits << 13; bits ^= bits >> 7; bits ^= bits << 17;
                var mid = unchecked((int)bits);
                bits ^= bits << 13; bits ^= bits >> 7; bits ^= bits << 17;
                var hi = unchecked((int)bits);
                Check(method, new decimal(lo, mid, hi, (i & 1) != 0, (byte)(i % 29)));
            }
            var inferred = type.GetMethod("inferred", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!.Invoke(null, null)!;
            VerifyNearest(0.1m, Value(inferred));
        });
    }

    private static void Check(MethodInfo method, decimal input) => VerifyNearest(input, Value(method.Invoke(null, [input])!));
    private static int Tag(object value) => (int)value.GetType().GetProperty("__dsharp_tag", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(value)!;
    private static float Value(object result)
    {
        Assert.Equal(0, Tag(result));
        return Assert.IsType<float>(result.GetType().GetProperty("__dsharp_case_0_item_0", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(result));
    }

    // Independent nearest-neighbor check: decode the decimal and each binary32
    // as exact rationals, compare distances by integer cross multiplication,
    // and require even low significand parity for any exact tie.
    private static void VerifyNearest(decimal input, float actual)
    {
        Assert.True(float.IsFinite(actual));
        var exact = DecimalRational(input);
        if (exact.Numerator.IsZero) { Assert.Equal(0f, actual); return; }
        var current = Distance(exact, BinaryRational(actual));
        foreach (var neighbor in new[] { float.BitDecrement(actual), float.BitIncrement(actual) })
        {
            var other = Distance(exact, BinaryRational(neighbor));
            var comparison = (current.Numerator * other.Denominator).CompareTo(other.Numerator * current.Denominator);
            Assert.True(comparison <= 0, $"{input} was closer to {neighbor:R} than {actual:R}");
            if (comparison == 0) Assert.Equal(0, BitConverter.SingleToInt32Bits(actual) & 1);
        }
    }
    private static (BigInteger Numerator, BigInteger Denominator) DecimalRational(decimal value)
    {
        var bits = decimal.GetBits(value);
        var coefficient = new BigInteger((uint)bits[0]) + (new BigInteger((uint)bits[1]) << 32) + (new BigInteger((uint)bits[2]) << 64);
        return (bits[3] < 0 ? -coefficient : coefficient, BigInteger.Pow(10, (bits[3] >> 16) & 0xff));
    }
    private static (BigInteger Numerator, BigInteger Denominator) BinaryRational(float value)
    {
        var bits = unchecked((uint)BitConverter.SingleToInt32Bits(value));
        var exponent = (int)((bits >> 23) & 0xff);
        var fraction = bits & ((1U << 23) - 1);
        Assert.NotEqual(0xff, exponent);
        var coefficient = new BigInteger(exponent == 0 ? fraction : fraction | (1U << 23));
        var shift = exponent == 0 ? -149 : exponent - 127 - 23;
        if ((bits >> 31) != 0) coefficient = -coefficient;
        return shift >= 0 ? (coefficient << shift, BigInteger.One) : (coefficient, BigInteger.One << -shift);
    }
    private static (BigInteger Numerator, BigInteger Denominator) Distance((BigInteger Numerator, BigInteger Denominator) a, (BigInteger Numerator, BigInteger Denominator) b) =>
        (BigInteger.Abs(a.Numerator * b.Denominator - b.Numerator * a.Denominator), a.Denominator * b.Denominator);

    [Fact]
    public async Task DecimalArgumentEvaluatesOnceAndSupportsAwaitAndFaults()
    {
        const string source = """
            module Demo
            import Numeric
            fn tick(): decimal { 0.1m }
            fn once(): Result<float32, ValueError> { Numeric.toFloat32(tick()) }
            fn early(): Result<float32, ValueError> { Numeric.toFloat32(if true { return Error(ValueError.NonFinite) } else { 1m }) }
            async fn number(): decimal { 0.1m }
            async fn asyncRun(): Result<float32, ValueError> { Numeric.toFloat32(await number()) }
            fn fail(): decimal { let bad = 1 / 0
                1m }
            fn fault(): Result<float32, ValueError> { Numeric.toFloat32(fail()) }
            """;
        var compiled = DSharpCompiler.Compile(source, "decimal-float32-effects.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0, string.Join("; ", compiled.Diagnostics));
        var wrapper = Assert.Single(Regex.Matches(compiled.CSharp!, @"public static decimal @tick\(\) => (?<container>[A-Za-z_][A-Za-z0-9_]*)\.@(?<target>__dsharp_module_symbol_[0-9]+)\(\);").Cast<Match>());
        var target = wrapper.Groups["target"].Value;
        var signature = "    public static decimal @" + target + "()";
        Assert.Single(Regex.Matches(compiled.CSharp!, Regex.Escape(signature)).Cast<Match>());
        var replacement = "    private static int __numericTestCount;\n" +
            "    public static int __numericTestRead() => __numericTestCount;\n" +
            "    public static decimal @" + target + "() { __numericTestCount++; return @" + target + "_original(); }\n" +
            "    public static decimal @" + target + "_original()";
        await WithGenerated(compiled.CSharp!.Replace(signature, replacement, StringComparison.Ordinal), type =>
        {
            var flags = BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy;
            VerifyNearest(0.1m, Value(type.GetMethod("once", flags)!.Invoke(null, null)!));
            var counter = type.Assembly.GetTypes().Select(t => t.GetMethod("__numericTestRead", BindingFlags.Public | BindingFlags.Static)).Single(m => m is not null)!;
            Assert.Equal(1, counter.Invoke(null, null));
            Assert.Equal(1, Tag(type.GetMethod("early", flags)!.Invoke(null, null)!));
            var pending = (Task)type.GetMethod("asyncRun", flags)!.Invoke(null, null)!;
            pending.GetAwaiter().GetResult();
            VerifyNearest(0.1m, Value(pending.GetType().GetProperty("Result")!.GetValue(pending)!));
            var fault = Assert.Throws<TargetInvocationException>(() => type.GetMethod("fault", flags)!.Invoke(null, null));
            Assert.IsType<DivideByZeroException>(fault.InnerException);
        });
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
