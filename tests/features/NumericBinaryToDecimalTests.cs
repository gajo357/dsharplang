using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class NumericBinaryToDecimalTests
{
    [Fact]
    public async Task ExactBinaryInputsRoundToNearestDecimal()
    {
        const string source = "module Demo\nimport Numeric\nfn narrow(value: float32): Result<decimal, ValueError> { Numeric.toDecimal(value) }\nfn wide(value: float): Result<decimal, ValueError> { Numeric.toDecimal(value) }";
        var names = new[] { "scale", "coefficient", "comparison", "current", "prior", "power", "floor", "distance", "choose", "commonScale", "scaled" };
        var collisions = string.Join("\n", names.Select((name, i) => $"fn collision{i}({name}: float): Result<decimal, ValueError> {{ Numeric.toDecimal({name}) }}"));
        var compiled = DSharpCompiler.Compile(source + "\n" + collisions, "binary-decimal.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0, string.Join("; ", compiled.Diagnostics));
        await WithGenerated(compiled.CSharp!, type =>
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy;
            var wide = type.GetMethod("wide", flags)!;
            var narrow = type.GetMethod("narrow", flags)!;
            for (int i = 0; i < names.Length; i++)
                Assert.Equal(1.5m, Success(type.GetMethod("collision" + i, flags)!.Invoke(null, [1.5])!));
            double midpoint = Math.ScaleB(1.0, -29);
            foreach (var value in new[] { 0.0, -0.0, 1.0, -1.0, 0.1, -0.1, double.Epsilon, -double.Epsilon, midpoint, -midpoint, Math.BitIncrement(midpoint), Math.BitDecrement(midpoint), Math.BitDecrement(Math.ScaleB(1.0, 96)), -Math.BitDecrement(Math.ScaleB(1.0, 96)) })
                CheckNearest(wide, value, value);
            foreach (var value in new[] { 0f, -0f, 1f, -1f, 0.1f, -0.1f, float.Epsilon, -float.Epsilon, MathF.ScaleB(1f, -29), MathF.BitDecrement(MathF.ScaleB(1f, 96)) })
                CheckNearest(narrow, value, value);
            Assert.Equal(0.0000000018626451492309570312m, Success(wide.Invoke(null, [midpoint])!));
            Assert.Equal(-0.0000000018626451492309570312m, Success(wide.Invoke(null, [-midpoint])!));
            Assert.Equal(0.0000000055879354476928710938m, Success(wide.Invoke(null, [midpoint * 3])!));
            for (int scale = 1; scale <= 28; scale++)
            {
                double transition = Math.ScaleB(1.0, 96) / Math.Pow(10.0, scale);
                foreach (var value in new[] { Math.BitDecrement(transition), transition, Math.BitIncrement(transition) })
                    CheckNearest(wide, value, value);
            }
            ulong state = 0x9e3779b97f4a7c15UL;
            int checkedCount = 0;
            for (int i = 0; i < 6000 && checkedCount < 768; i++)
            {
                state ^= state << 13; state ^= state >> 7; state ^= state << 17;
                double value = BitConverter.Int64BitsToDouble(unchecked((long)state));
                if (!double.IsFinite(value) || Math.Abs(value) >= Math.ScaleB(1.0, 96)) continue;
                CheckNearest(wide, value, value);
                checkedCount++;
            }
            Assert.Equal(768, checkedCount);
            int checkedSingles = 0;
            for (int i = 0; i < 3000 && checkedSingles < 384; i++)
            {
                state ^= state << 13; state ^= state >> 7; state ^= state << 17;
                float value = BitConverter.Int32BitsToSingle(unchecked((int)state));
                if (!float.IsFinite(value) || Math.Abs((double)value) >= Math.ScaleB(1.0, 96)) continue;
                CheckNearest(narrow, value, value);
                checkedSingles++;
            }
            Assert.Equal(384, checkedSingles);
            foreach (double value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity }) CheckError(wide, value, 2);
            foreach (float value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity }) CheckError(narrow, value, 2);
            foreach (double value in new[] { Math.ScaleB(1.0, 96), -Math.ScaleB(1.0, 96), double.MaxValue }) CheckError(wide, value, 1);
            foreach (float value in new[] { MathF.ScaleB(1f, 96), -MathF.ScaleB(1f, 96), float.MaxValue }) CheckError(narrow, value, 1);
        });
    }

    [Fact]
    public async Task ArgumentsAreEvaluatedOnceAndSupportAwaitAndFaults()
    {
        const string source = """
            module Demo
            import Numeric
            fn tick(): float { 1.5 }
            fn once(): Result<decimal, ValueError> { Numeric.toDecimal(tick()) }
            fn early(): Result<decimal, ValueError> { Numeric.toDecimal(if true { return Error(ValueError.NonFinite) } else { 1.0 }) }
            async fn number(): float { 1.5 }
            async fn asyncRun(): Result<decimal, ValueError> { Numeric.toDecimal(await number()) }
            fn fail(): float { let bad = 1 / 0
                1.0 }
            fn fault(): Result<decimal, ValueError> { Numeric.toDecimal(fail()) }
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
            Assert.Equal(1.5m, Success(type.GetMethod("once", flags)!.Invoke(null, null)!));
            var counter = type.Assembly.GetTypes().Select(t => t.GetMethod("__numericTestRead", BindingFlags.Public | BindingFlags.Static)).Single(m => m is not null)!;
            Assert.Equal(1, counter.Invoke(null, null));
            Assert.Equal(1, Tag(type.GetMethod("early", flags)!.Invoke(null, null)!));
            var pending = (Task)type.GetMethod("asyncRun", flags)!.Invoke(null, null)!;
            pending.GetAwaiter().GetResult();
            Assert.Equal(1.5m, Success(pending.GetType().GetProperty("Result")!.GetValue(pending)!));
            var fault = Assert.Throws<TargetInvocationException>(() => type.GetMethod("fault", flags)!.Invoke(null, null));
            Assert.IsType<DivideByZeroException>(fault.InnerException);
        });
    }

    private static void CheckNearest(MethodInfo method, object argument, double exact)
    {
        decimal value = Success(method.Invoke(null, [argument])!);
        if (exact < 0) Assert.True(value <= 0);
        if (exact > 0) Assert.True(value >= 0);
        var (n, d) = Rational(Math.Abs(exact));
        var bits = decimal.GetBits(decimal.Abs(value));
        var c = new BigInteger((uint)bits[0]) + (new BigInteger((uint)bits[1]) << 32) + (new BigInteger((uint)bits[2]) << 64);
        int scale = (bits[3] >> 16) & 255;
        var denom = BigInteger.Pow(10, scale);
        var distance = BigInteger.Abs(c * d - n * denom);
        var max = (BigInteger.One << 96) - 1;
        var power = BigInteger.One;
        for (int s = 0; s <= 28; s++)
        {
            var floor = BigInteger.Min(n * power / d, max);
            foreach (var neighbor in new[] { floor, BigInteger.Min(floor + 1, max) })
            {
                var candidateDistance = BigInteger.Abs(neighbor * d - n * power);
                Assert.True(distance * power <= candidateDistance * denom, $"{exact:R}: {value} is not nearest at scale {s}");
            }
            power *= 10;
        }
    }
    private static (BigInteger N, BigInteger D) Rational(double value)
    {
        ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(value));
        int e = (int)((bits >> 52) & 2047);
        BigInteger n = bits & ((1UL << 52) - 1);
        if (e != 0) n += BigInteger.One << 52;
        int shift = e == 0 ? -1074 : e - 1075;
        return shift >= 0 ? (n << shift, BigInteger.One) : (n, BigInteger.One << -shift);
    }
    private static int Tag(object value) => (int)value.GetType().GetProperty("__dsharp_tag", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(value)!;
    private static object Item(object value, int tag) => value.GetType().GetProperty("__dsharp_case_" + tag + "_item_0", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(value)!;
    private static decimal Success(object value) { Assert.Equal(0, Tag(value)); return Assert.IsType<decimal>(Item(value, 0)); }
    private static void CheckError(MethodInfo method, object argument, int tag) { var result = method.Invoke(null, [argument])!; Assert.Equal(1, Tag(result)); Assert.Equal(tag, Tag(Item(result, 1))); }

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
