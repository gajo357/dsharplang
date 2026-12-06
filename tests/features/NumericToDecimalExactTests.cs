using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class NumericToDecimalExactTests
{
    private static readonly (string DSharp, Type Clr, object[] Values)[] Sources = [
        ("sbyte", typeof(sbyte), [sbyte.MinValue, (sbyte)-1, (sbyte)0, (sbyte)1, sbyte.MaxValue]),
        ("byte", typeof(byte), [(byte)0, (byte)1, byte.MaxValue]),
        ("short", typeof(short), [short.MinValue, (short)-1, (short)0, (short)1, short.MaxValue]),
        ("ushort", typeof(ushort), [(ushort)0, (ushort)1, ushort.MaxValue]),
        ("int", typeof(int), [int.MinValue, -1, 0, 1, int.MaxValue]),
        ("uint", typeof(uint), [0U, 1U, uint.MaxValue]),
        ("long", typeof(long), [long.MinValue, -9007199254740993L, -1L, 0L, 1L, 9007199254740993L, long.MaxValue]),
        ("ulong", typeof(ulong), [0UL, 1UL, 9007199254740993UL, 1UL << 63, ulong.MaxValue])
    ];

    [Fact]
    public async Task IntegerConversionsAndDecimalIdentityPreserveExactValues()
    {
        var functions = string.Join("\n", Sources.Select((source, i) =>
            $"fn convert{i}(value: {source.DSharp}): Result<decimal, ValueError> {{ Numeric.toDecimal(value) }}"));
        var source = "module Demo\nimport Numeric\n" + functions + "\nfn identity(value: decimal): Result<decimal, ValueError> { toDecimal(value) }\nfn inferred() { Numeric.toDecimal(42) }";
        var compilation = DSharpCompiler.Compile(source, "numeric-decimal.ds");
        Assert.True(compilation.CSharp is not null && compilation.Diagnostics.Count == 0, string.Join("; ", compilation.Diagnostics));
        await WithGenerated(compilation.CSharp!, type =>
        {
            for (var i = 0; i < Sources.Length; i++)
            {
                var method = type.GetMethod("convert" + i, BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
                Assert.Equal(Sources[i].Clr, method.GetParameters().Single().ParameterType);
                foreach (var value in Sources[i].Values) CheckInteger(method, value);
            }
            var signed = type.GetMethod("convert6", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
            var unsigned = type.GetMethod("convert7", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
            ulong bits = 0x9e3779b97f4a7c15UL;
            for (var i = 0; i < 512; i++)
            {
                bits ^= bits << 13; bits ^= bits >> 7; bits ^= bits << 17;
                CheckInteger(signed, unchecked((long)bits));
                CheckInteger(unsigned, bits);
            }
            var identity = type.GetMethod("identity", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
            decimal[] decimals = [decimal.MinValue, decimal.MaxValue, -1.2300m, -0.0000000000000000000000000001m, 0m, 0.0000000000000000000000000001m, 1.2300m, new decimal(0, 0, 0, true, 28)];
            foreach (var value in decimals) EqualRational(Decode(value), Decode(Value(identity.Invoke(null, [value])!)));
            var inferred = type.GetMethod("inferred", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!.Invoke(null, null)!;
            EqualRational((new BigInteger(42), 0), Decode(Value(inferred)));
        });
    }

    [Fact]
    public async Task ArgumentEvaluatesOnceAndSupportsAwaitAndFaults()
    {
        const string source = """
            module Demo
            import Numeric
            fn tick(): int { 42 }
            fn once(): Result<decimal, ValueError> { Numeric.toDecimal(tick()) }
            fn early(): Result<decimal, ValueError> { Numeric.toDecimal(if true { return Error(ValueError.NonFinite) } else { 1m }) }
            async fn number(): int { 42 }
            async fn asyncRun(): Result<decimal, ValueError> { Numeric.toDecimal(await number()) }
            fn fault(): Result<decimal, ValueError> { Numeric.toDecimal(1 / 0) }
            """;
        var compiled = DSharpCompiler.Compile(source, "numeric-decimal-effects.ds");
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
            Assert.Equal(42m, Value(type.GetMethod("once", flags)!.Invoke(null, null)!));
            var counter = type.Assembly.GetTypes().Select(t => t.GetMethod("__numericTestRead", BindingFlags.Public | BindingFlags.Static)).Single(m => m is not null)!;
            Assert.Equal(1, counter.Invoke(null, null));
            Assert.Equal(1, Tag(type.GetMethod("early", flags)!.Invoke(null, null)!));
            var pending = (Task)type.GetMethod("asyncRun", flags)!.Invoke(null, null)!;
            pending.GetAwaiter().GetResult();
            Assert.Equal(42m, Value(pending.GetType().GetProperty("Result")!.GetValue(pending)!));
            var fault = Assert.Throws<TargetInvocationException>(() => type.GetMethod("fault", flags)!.Invoke(null, null));
            Assert.IsType<DivideByZeroException>(fault.InnerException);
        });
    }

    [Fact]
    public void ImportsInvalidSourcesAndUserPrecedenceAreChecked()
    {
        foreach (var source in new[] {
            "module Demo\nfn run(): Result<decimal, ValueError> { Numeric.toDecimal(1) }",
            "module Demo\nimport Numeric\nfn run(): Result<decimal, ValueError> { Numeric.toDecimal() }",
            "module Demo\nimport Numeric\nfn run(): Result<decimal, ValueError> { Numeric.toDecimal(1, 2) }",
            "module Demo\nimport Numeric\nfn run(): Result<decimal, ValueError> { Numeric.toDecimal(\"bad\") }",
            "module Demo\nimport Numeric\nfn run(): Result<decimal, ValueError> { Numeric.toDecimal([1]) }",
            "module Demo\nimport Numeric\nfn run(): Result<decimal, ValueError> { Numeric.toDecimal(true) }",
            "module Demo\nimport Numeric\nfn run(value: decimal?): Result<decimal, ValueError> { Numeric.toDecimal(value) }",
            "module Demo\nimport Numeric\nfn run(): Result<decimal, ValueError> { Numeric.toDecimal<int>(1) }"
        })
        {
            var result = DSharpCompiler.Compile(source, "invalid-decimal.ds");
            Assert.Null(result.CSharp);
            Assert.NotEmpty(result.Diagnostics);
        }
        var user = DSharpCompiler.Compile(new[] {
            new SourceFile("numeric.ds", "module Numeric\nfn toDecimal(value: int): int { value + 1 }"),
            new SourceFile("app.ds", "module App\nimport Numeric\nfn run(): int { Numeric.toDecimal(41) }")
        });
        Assert.True(user.CSharp is not null && user.Diagnostics.Count == 0, string.Join("; ", user.Diagnostics));
        var local = DSharpCompiler.Compile("module Demo\nimport Numeric\nfn toDecimal(value: int): int { value + 1 }\nfn run(): int { toDecimal(41) }");
        Assert.True(local.CSharp is not null && local.Diagnostics.Count == 0, string.Join("; ", local.Diagnostics));
    }

    private static void CheckInteger(MethodInfo method, object value)
    {
        var exact = value switch {
            sbyte n => new BigInteger(n), byte n => new BigInteger(n), short n => new BigInteger(n), ushort n => new BigInteger(n),
            int n => new BigInteger(n), uint n => new BigInteger(n), long n => new BigInteger(n), ulong n => new BigInteger(n),
            _ => throw new InvalidOperationException("Unexpected source type.")
        };
        EqualRational((exact, 0), Decode(Value(method.Invoke(null, [value])!)));
    }
    private static (BigInteger Coefficient, int Scale) Decode(decimal value)
    {
        var bits = decimal.GetBits(value);
        var coefficient = new BigInteger((uint)bits[0]) + (new BigInteger((uint)bits[1]) << 32) + (new BigInteger((uint)bits[2]) << 64);
        return (bits[3] < 0 ? -coefficient : coefficient, (bits[3] >> 16) & 0xff);
    }
    private static void EqualRational((BigInteger Coefficient, int Scale) left, (BigInteger Coefficient, int Scale) right) =>
        Assert.Equal(left.Coefficient * BigInteger.Pow(10, right.Scale), right.Coefficient * BigInteger.Pow(10, left.Scale));
    private static int Tag(object value) => (int)value.GetType().GetProperty("__dsharp_tag", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(value)!;
    private static decimal Value(object result)
    {
        Assert.Equal(0, Tag(result));
        return Assert.IsType<decimal>(result.GetType().GetProperty("__dsharp_case_0_item_0", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(result));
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
