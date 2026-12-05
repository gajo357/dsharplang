using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class NumericToFloat32IntegerTests
{
    private const long LongBase = 1L << 62;
    private const long LongHalf = 1L << 38;
    private const ulong UlongBase = 1UL << 63;
    private const ulong UlongHalf = 1UL << 39;
    private static readonly (string DSharp, Type Clr, object[] Values)[] Sources = [
        ("sbyte", typeof(sbyte), [sbyte.MinValue, (sbyte)-1, (sbyte)0, (sbyte)1, sbyte.MaxValue]),
        ("byte", typeof(byte), [(byte)0, (byte)1, byte.MaxValue]),
        ("short", typeof(short), [short.MinValue, (short)-1, (short)0, (short)1, short.MaxValue]),
        ("ushort", typeof(ushort), [(ushort)0, (ushort)1, ushort.MaxValue]),
        ("int", typeof(int), [int.MinValue, -16777219, -16777217, -1, 0, 1, 16777216, 16777217, 16777219, int.MaxValue]),
        ("uint", typeof(uint), [0U, 1U, 16777216U, 16777217U, 16777219U, uint.MaxValue]),
        ("long", typeof(long), [long.MinValue, -LongBase - LongHalf - 1, -LongBase - LongHalf, -LongBase - LongHalf + 1, -1L, 0L, 1L, LongBase + LongHalf - 1, LongBase + LongHalf, LongBase + LongHalf + 1, long.MaxValue]),
        ("ulong", typeof(ulong), [0UL, 1UL, UlongBase, UlongBase + UlongHalf - 1, UlongBase + UlongHalf, UlongBase + UlongHalf + 1, ulong.MaxValue])
    ];

    [Fact]
    public async Task AllIntegerWidthsRoundDirectlyToBinary32()
    {
        var functions = string.Join("\n", Sources.Select((source, i) =>
            $"fn convert{i}(value: {source.DSharp}): Result<float32, ValueError> {{ Numeric.toFloat32(value) }}"));
        var compilation = DSharpCompiler.Compile("module Demo\nimport Numeric\n" + functions + "\nfn unqualified(): Result<float32, ValueError> { toFloat32(42) }", "numeric-int-float32.ds");
        Assert.True(compilation.CSharp is not null && compilation.Diagnostics.Count == 0, string.Join("; ", compilation.Diagnostics));
        await WithGenerated(compilation.CSharp!, type =>
        {
            for (var i = 0; i < Sources.Length; i++)
            {
                var method = type.GetMethod("convert" + i, BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
                Assert.Equal(Sources[i].Clr, method.GetParameters().Single().ParameterType);
                foreach (var value in Sources[i].Values) Check(method, value);
            }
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
            Assert.Equal(42f, Value(direct));
        });
    }

    [Fact]
    public async Task IntegerArgumentEvaluatesOnceAndSupportsAwaitAndFaults()
    {
        const string source = """
            module Demo
            import Numeric
            fn tick(): int { 42 }
            fn once(): Result<float32, ValueError> { Numeric.toFloat32(tick()) }
            async fn number(): int { 42 }
            async fn asyncRun(): Result<float32, ValueError> { Numeric.toFloat32(await number()) }
            fn fault(): Result<float32, ValueError> { Numeric.toFloat32(1 / 0) }
            """;
        var compiled = DSharpCompiler.Compile(source, "numeric-int-float32-effects.ds");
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
            var flags = BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy;
            Assert.Equal(42f, Value(type.GetMethod("once", flags)!.Invoke(null, null)!));
            var counter = type.Assembly.GetTypes().Select(t => t.GetMethod("__numericTestRead", BindingFlags.Public | BindingFlags.Static)).Single(m => m is not null)!;
            Assert.Equal(1, counter.Invoke(null, null));
            var pending = (Task)type.GetMethod("asyncRun", flags)!.Invoke(null, null)!;
            pending.GetAwaiter().GetResult();
            Assert.Equal(42f, Value(pending.GetType().GetProperty("Result")!.GetValue(pending)!));
            var fault = Assert.Throws<TargetInvocationException>(() => type.GetMethod("fault", flags)!.Invoke(null, null));
            Assert.IsType<DivideByZeroException>(fault.InnerException);
        });
    }

    private static void Check(MethodInfo method, object value)
    {
        var result = method.Invoke(null, [value])!;
        var exact = new BigInteger(Convert.ToDecimal(value));
        Assert.Equal(ExpectedBits(exact), unchecked((uint)BitConverter.SingleToInt32Bits(Value(result))));
    }

    private static float Value(object result)
    {
        var tag = (int)result.GetType().GetProperty("__dsharp_tag", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(result)!;
        Assert.Equal(0, tag);
        return Assert.IsType<float>(result.GetType().GetProperty("__dsharp_case_0_item_0", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(result));
    }

    private static uint ExpectedBits(BigInteger value)
    {
        if (value.IsZero) return 0;
        var sign = value.Sign < 0 ? 1U << 31 : 0U;
        var magnitude = BigInteger.Abs(value);
        var exponent = checked((int)magnitude.GetBitLength() - 1);
        BigInteger significand;
        if (exponent <= 23) significand = magnitude << (23 - exponent);
        else
        {
            var shift = exponent - 23;
            significand = magnitude >> shift;
            var remainder = magnitude - (significand << shift);
            var halfway = BigInteger.One << (shift - 1);
            if (remainder > halfway || (remainder == halfway && !significand.IsEven)) significand++;
            if (significand == (BigInteger.One << 24)) { significand >>= 1; exponent++; }
        }
        return sign | ((uint)(exponent + 127) << 23) | (uint)(significand - (BigInteger.One << 23));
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
