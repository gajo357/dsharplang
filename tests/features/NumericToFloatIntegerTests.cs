using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class NumericToFloatIntegerTests
{
    private static readonly (string DSharp, Type Clr, object[] Values)[] Sources = [
        ("sbyte", typeof(sbyte), [sbyte.MinValue, (sbyte)-1, (sbyte)0, (sbyte)1, sbyte.MaxValue]),
        ("byte", typeof(byte), [(byte)0, (byte)1, byte.MaxValue]),
        ("short", typeof(short), [short.MinValue, (short)-1, (short)0, (short)1, short.MaxValue]),
        ("ushort", typeof(ushort), [(ushort)0, (ushort)1, ushort.MaxValue]),
        ("int", typeof(int), [int.MinValue, -1, 0, 1, int.MaxValue]),
        ("uint", typeof(uint), [0U, 1U, uint.MaxValue]),
        ("long", typeof(long), [long.MinValue, -9007199254740995L, -9007199254740993L, -9007199254740992L, -1L, 0L, 1L, 9007199254740992L, 9007199254740993L, 9007199254740995L, long.MaxValue]),
        ("ulong", typeof(ulong), [0UL, 1UL, 9007199254740992UL, 9007199254740993UL, 9007199254740995UL, (1UL << 63), (1UL << 63) + 1023, (1UL << 63) + 1024, (1UL << 63) + 1025, ulong.MaxValue])
    ];

    [Fact]
    public async Task AllIntegerWidthsRoundToBinary64WithExactIntegerOracle()
    {
        var functions = string.Join("\n", Sources.Select((source, i) =>
            $"fn convert{i}(value: {source.DSharp}): Result<float, ValueError> {{ Numeric.toFloat(value) }}"));
        var compilation = DSharpCompiler.Compile("module Demo\nimport Numeric\n" + functions + "\nfn unqualified(): Result<float, ValueError> { toFloat(42) }", "numeric-int-float.ds");
        Assert.True(compilation.CSharp is not null && compilation.Diagnostics.Count == 0, string.Join("; ", compilation.Diagnostics));
        await WithGenerated(compilation.CSharp!, type =>
        {
            for (var i = 0; i < Sources.Length; i++)
            {
                var method = type.GetMethod("convert" + i, BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
                Assert.Equal(Sources[i].Clr, method.GetParameters().Single().ParameterType);
                foreach (var value in Sources[i].Values) Check(method, value);
            }
            // Deterministic broad sampling of both signed and unsigned high bits,
            // without converting the oracle through floating-point arithmetic.
            var signed = type.GetMethod("convert6", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
            var unsigned = type.GetMethod("convert7", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
            ulong bits = 0x9e3779b97f4a7c15UL;
            for (var i = 0; i < 512; i++)
            {
                bits ^= bits << 13; bits ^= bits >> 7; bits ^= bits << 17;
                Check(signed, unchecked((long)bits));
                Check(unsigned, bits);
            }
            var direct = type.GetMethod("unqualified", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!.Invoke(null, null)!;
            Assert.Equal(BitConverter.DoubleToInt64Bits(42d), BitConverter.DoubleToInt64Bits(Value(direct)));
        });
    }

    [Fact]
    public async Task IntegerArgumentEvaluatesOnceAndSupportsAwaitAndFaults()
    {
        const string source = """
            module Demo
            import Numeric
            fn tick(): int { 42 }
            fn once(): Result<float, ValueError> { Numeric.toFloat(tick()) }
            async fn number(): int { 42 }
            async fn asyncRun(): Result<float, ValueError> { Numeric.toFloat(await number()) }
            fn fault(): Result<float, ValueError> { Numeric.toFloat(1 / 0) }
            """;
        var compiled = DSharpCompiler.Compile(source, "numeric-int-float-effects.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0, string.Join("; ", compiled.Diagnostics));
        var wrapper = Assert.Single(Regex.Matches(compiled.CSharp!, @"public static int @tick\(\) => (?<container>[A-Za-z_][A-Za-z0-9_]*)\.@(?<target>__dsharp_module_symbol_[0-9]+)\(\);").Cast<Match>());
        var target = wrapper.Groups["target"].Value;
        var signature = "    public static int @" + target + "()";
        Assert.Single(Regex.Matches(compiled.CSharp!, Regex.Escape(signature)).Cast<Match>());
        var replacement = "    private static int __numericTestCount;\n" +
            "    public static int __numericTestRead() => __numericTestCount;\n" +
            "    public static int @" + target + "() { __numericTestCount++; return @" + target + "_original(); }\n" +
            "    public static int @" + target + "_original()";
        await WithGenerated(compiled.CSharp!.Replace(signature, replacement, StringComparison.Ordinal), type =>
        {
            var once = type.GetMethod("once", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!.Invoke(null, null)!;
            Assert.Equal(42d, Value(once));
            var counter = type.Assembly.GetTypes().Select(t => t.GetMethod("__numericTestRead", BindingFlags.Public | BindingFlags.Static)).Single(m => m is not null)!;
            Assert.Equal(1, counter.Invoke(null, null));
            var pending = (Task)type.GetMethod("asyncRun", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!.Invoke(null, null)!;
            pending.GetAwaiter().GetResult();
            Assert.Equal(42d, Value(pending.GetType().GetProperty("Result")!.GetValue(pending)!));
            var fault = Assert.Throws<TargetInvocationException>(() => type.GetMethod("fault", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!.Invoke(null, null));
            Assert.IsType<DivideByZeroException>(fault.InnerException);
        });
    }

    private static void Check(MethodInfo method, object value)
    {
        var result = method.Invoke(null, [value])!;
        var exact = new BigInteger(Convert.ToDecimal(value));
        Assert.Equal(ExpectedBits(exact), unchecked((ulong)BitConverter.DoubleToInt64Bits(Value(result))));
    }

    private static double Value(object result)
    {
        var tag = (int)result.GetType().GetProperty("__dsharp_tag", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(result)!;
        Assert.Equal(0, tag);
        return Assert.IsType<double>(result.GetType().GetProperty("__dsharp_case_0_item_0", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(result));
    }

    // Construct IEEE binary64 directly from the exact integer. Round the
    // discarded integer bits to nearest, choosing an even significand on ties.
    private static ulong ExpectedBits(BigInteger value)
    {
        if (value.IsZero) return 0;
        var sign = value.Sign < 0 ? 1UL << 63 : 0UL;
        var magnitude = BigInteger.Abs(value);
        var exponent = checked((int)magnitude.GetBitLength() - 1);
        BigInteger significand;
        if (exponent <= 52) significand = magnitude << (52 - exponent);
        else
        {
            var shift = exponent - 52;
            significand = magnitude >> shift;
            var remainder = magnitude - (significand << shift);
            var halfway = BigInteger.One << (shift - 1);
            if (remainder > halfway || (remainder == halfway && !significand.IsEven)) significand++;
            if (significand == (BigInteger.One << 53)) { significand >>= 1; exponent++; }
        }
        var fraction = (ulong)(significand - (BigInteger.One << 52));
        return sign | ((ulong)(exponent + 1023) << 52) | fraction;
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
