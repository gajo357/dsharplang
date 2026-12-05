using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class NumericToByteTests
{
    private static readonly (string DSharp, Type Clr, object[] Values)[] Inputs = [
        ("sbyte", typeof(sbyte), [sbyte.MinValue, (sbyte)-1, (sbyte)0, (sbyte)1, sbyte.MaxValue]),
        ("byte", typeof(byte), [(byte)0, (byte)1, (byte)254, byte.MaxValue]),
        ("short", typeof(short), [short.MinValue, (short)-1, (short)0, (short)1, (short)255, (short)256, short.MaxValue]),
        ("ushort", typeof(ushort), [(ushort)0, (ushort)1, (ushort)255, (ushort)256, ushort.MaxValue]),
        ("int", typeof(int), [int.MinValue, -1, 0, 1, 255, 256, int.MaxValue]),
        ("uint", typeof(uint), [0U, 1U, 255U, 256U, uint.MaxValue]),
        ("long", typeof(long), [long.MinValue, -1L, 0L, 1L, 255L, 256L, long.MaxValue]),
        ("ulong", typeof(ulong), [0UL, 1UL, 255UL, 256UL, ulong.MaxValue]),
        ("float32", typeof(float), [float.NaN, float.NegativeInfinity, float.PositiveInfinity, float.MinValue, float.BitDecrement(-1f), -1f, float.BitIncrement(-1f), -0.9f, -float.Epsilon, -0f, 0f, float.Epsilon, 0.9f, 1f, 255f, float.BitDecrement(256f), 256f, float.MaxValue]),
        ("float", typeof(double), [double.NaN, double.NegativeInfinity, double.PositiveInfinity, double.MinValue, double.BitDecrement(-1d), -1d, double.BitIncrement(-1d), -0.9d, -double.Epsilon, -0d, 0d, double.Epsilon, 0.9d, 1d, 255d, double.BitDecrement(256d), 256d, double.MaxValue]),
        ("decimal", typeof(decimal), [decimal.MinValue, -1m, -0.9999999999999999999999999999m, -0.9m, 0m, 0.9m, 1m, 255m, 255.99999999999999999999999999m, 255.999m, 256m, decimal.MaxValue])
    ];

    [Fact]
    public async Task AllNumericSourcesUseExactTruncationAndTypedResults()
    {
        var functions = string.Join("\n", Inputs.Select((input, i) =>
            $"fn convert{i}(value: {input.DSharp}): Result<byte, ValueError> {{ Numeric.toByte(value) }}"));
        var source = "module Demo\nimport Numeric\n" + functions + "\nfn unqualified(): Result<byte, ValueError> { toByte(255) }\nfn fault(): Result<byte, ValueError> { Numeric.toByte(1 / 0) }";
        var compilation = DSharpCompiler.Compile(source, "numeric-byte.ds");
        Assert.True(compilation.CSharp is not null && compilation.Diagnostics.Count == 0, string.Join("; ", compilation.Diagnostics));
        await WithGenerated(compilation.CSharp!, type =>
        {
            var executed = 0;
            for (var i = 0; i < Inputs.Length; i++)
            {
                var method = type.GetMethod("convert" + i, BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);
                Assert.True(method is not null, $"Missing convert{i}; methods: {string.Join(", ", type.GetMethods().Select(m => m.Name))}");
                Assert.Equal(Inputs[i].Clr, method.GetParameters().Single().ParameterType);
                foreach (var input in Inputs[i].Values)
                {
                    var result = method.Invoke(null, [input])!;
                    var tag = Tag(result);
                    if (input is double d && !double.IsFinite(d) || input is float f && !float.IsFinite(f))
                    {
                        Assert.Equal(1, tag);
                        Assert.Equal(2, Tag(Item(result, 1)));
                    }
                    else
                    {
                        var exact = input switch
                        {
                            double value => BinaryTruncate(value),
                            float value => BinaryTruncate((double)value),
                            decimal value => DecimalTruncate(value),
                            _ => new BigInteger(Convert.ToDecimal(input))
                        };
                        if (exact < 0 || exact > 255)
                        {
                            Assert.Equal(1, tag);
                            Assert.Equal(1, Tag(Item(result, 1)));
                        }
                        else
                        {
                            Assert.Equal(0, tag);
                            Assert.Equal((byte)exact, Assert.IsType<byte>(Item(result, 0)));
                        }
                    }
                    executed++;
                }
            }
            Assert.True(executed >= 80);
            var direct = type.GetMethod("unqualified", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!.Invoke(null, null)!;
            Assert.Equal((byte)255, Assert.IsType<byte>(Item(direct, 0)));
            var fault = Assert.Throws<TargetInvocationException>(() => type.GetMethod("fault", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!.Invoke(null, null));
            Assert.IsType<DivideByZeroException>(fault.InnerException);
        });
    }

    [Fact]
    public async Task ArgumentIsEvaluatedExactlyOnce()
    {
        const string source = """
            module Demo
            import Numeric
            fn tick(): int { 42 }
            fn once(): Result<byte, ValueError> { Numeric.toByte(tick()) }
            fn inferred() { Numeric.toByte(42) }
            fn early(): Result<byte, ValueError> { Numeric.toByte(if true { return Error(ValueError.NonFinite) } else { 1 }) }
            async fn number(): int { 42 }
            async fn asyncRun(): Result<byte, ValueError> { Numeric.toByte(await number()) }
            """;
        var compiled = DSharpCompiler.Compile(source, "numeric-once.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0, string.Join("; ", compiled.Diagnostics));
        var wrapper = Assert.Single(Regex.Matches(compiled.CSharp!, @"public static int @tick\(\) => (?<container>[A-Za-z_][A-Za-z0-9_]*)\.@(?<target>__dsharp_module_symbol_[0-9]+)\(\);").Cast<Match>());
        var target = wrapper.Groups["target"].Value;
        var signature = "    public static int @" + target + "()";
        Assert.Single(Regex.Matches(compiled.CSharp!, Regex.Escape(signature)).Cast<Match>());
        var replacement = "    private static int __numericTestCount;\n" +
            "    public static int __numericTestRead() => __numericTestCount;\n" +
            "    public static int @" + target + "() { __numericTestCount++; return @" + target + "_original(); }\n" +
            "    public static int @" + target + "_original()";
        var instrumented = compiled.CSharp!.Replace(signature, replacement, StringComparison.Ordinal);
        await WithGenerated(instrumented, type =>
        {
            var once = type.GetMethod("once", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!.Invoke(null, null)!;
            Assert.Equal((byte)42, Assert.IsType<byte>(Item(once, 0)));
            var count = type.Assembly.GetTypes().Select(t => t.GetMethod("__numericTestRead", BindingFlags.Public | BindingFlags.Static))
                .Single(m => m is not null)!;
            Assert.Equal(1, count.Invoke(null, null));
            var inferred = type.GetMethod("inferred", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!.Invoke(null, null)!;
            Assert.Equal((byte)42, Assert.IsType<byte>(Item(inferred, 0)));
            var early = type.GetMethod("early", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!.Invoke(null, null)!;
            Assert.Equal(2, Tag(Item(early, 1)));
            var pending = (Task)type.GetMethod("asyncRun", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!.Invoke(null, null)!;
            pending.GetAwaiter().GetResult();
            var asyncResult = pending.GetType().GetProperty("Result")!.GetValue(pending)!;
            Assert.Equal((byte)42, Assert.IsType<byte>(Item(asyncResult, 0)));
        });
    }

    [Fact]
    public async Task ExplicitImportAndOrdinaryLookupArePreserved()
    {
        var sources = new[]
        {
            new SourceFile("numeric.ds", "module Numeric\nfn toByte(value: int): int { value + 1 }"),
            new SourceFile("app.ds", "module App\nimport Numeric\nfn run(): int { Numeric.toByte(41) }")
        };
        var userModule = DSharpCompiler.Compile(sources);
        Assert.True(userModule.CSharp is not null && userModule.Diagnostics.Count == 0, string.Join("; ", userModule.Diagnostics));
        await WithGenerated(userModule.CSharp!, type =>
            Assert.Equal(42, type.GetMethod("run", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!.Invoke(null, null)), "App");

        var local = DSharpCompiler.Compile("module Demo\nimport Numeric\nfn toByte(value: int): int { value + 1 }\nfn run(): int { toByte(41) }");
        Assert.True(local.CSharp is not null && local.Diagnostics.Count == 0, string.Join("; ", local.Diagnostics));
        await WithGenerated(local.CSharp!, type =>
            Assert.Equal(42, type.GetMethod("run", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!.Invoke(null, null)));

        var acrossModules = DSharpCompiler.Compile(new[]
        {
            new SourceFile("lib.ds", "module Lib\nimport Numeric\nfn make(): Result<byte, ValueError> { Numeric.toByte(255) }"),
            new SourceFile("app.ds", "module App\nimport Lib\nfn run(): bool { match make() { Success(value) => value == 255\n Error(_) => false } }")
        });
        Assert.True(acrossModules.CSharp is not null && acrossModules.Diagnostics.Count == 0, string.Join("; ", acrossModules.Diagnostics));
        await WithGenerated(acrossModules.CSharp!, type =>
            Assert.Equal(true, type.GetMethod("run", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!.Invoke(null, null)), "App");

        var ambiguous = DSharpCompiler.Compile(new[]
        {
            new SourceFile("other.ds", "module Other\nfn toByte(value: int): int { value }"),
            new SourceFile("app.ds", "module App\nimport Other\nimport Numeric\nfn run(): int { toByte(1) }")
        });
        Assert.Null(ambiguous.CSharp);
        Assert.Contains(ambiguous.Diagnostics, d => d.Code == "DS2031");
    }

    [Fact]
    public async Task UserUnionNamedNumericRemainsAvailableInUnrelatedFiles()
    {
        const string user = "module App\ntype Numeric { | Mine(int)\n | Empty }\nfn run(): int { match Numeric.Mine(42) { Numeric.Mine(value) => value\n Numeric.Empty => 0 } }\nfn empty(): bool { Numeric.Empty == Numeric.Empty }";
        foreach (var other in new[]
        {
            "module Other\nfn answer(): int { 1 }",
            "module Other\nimport Numeric\nfn answer(): Result<byte, ValueError> { Numeric.toByte(1) }"
        })
        {
            var compilation = DSharpCompiler.Compile(new[] { new SourceFile("user.ds", user), new SourceFile("other.ds", other) });
            Assert.True(compilation.CSharp is not null && compilation.Diagnostics.Count == 0, string.Join("; ", compilation.Diagnostics));
            await WithGenerated(compilation.CSharp!, type =>
            {
                Assert.Equal(42, type.GetMethod("run", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!.Invoke(null, null));
                Assert.Equal(true, type.GetMethod("empty", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!.Invoke(null, null));
            }, "App");
        }
    }

    [Fact]
    public void InvalidCallsAndUnimportedNamesAreRejected()
    {
        string[] programs = [
            "module Demo\nfn run(): Result<byte, ValueError> { Numeric.toByte(1) }",
            "module Demo\nimport Numeric\nfn run(): Result<byte, ValueError> { Numeric.toByte() }",
            "module Demo\nimport Numeric\nfn run(): Result<byte, ValueError> { Numeric.toByte(1, 2) }",
            "module Demo\nimport Numeric\nfn run(): Result<byte, ValueError> { Numeric.toByte(true) }",
            "module Demo\nimport Numeric\nfn run(): Result<byte, ValueError> { Numeric.toByte(null) }",
            "module Demo\nimport Numeric\nfn run(value: int?): Result<byte, ValueError> { Numeric.toByte(value) }",
            "module Demo\nimport Numeric\nfn run<T>(value: T): Result<byte, ValueError> { Numeric.toByte(value) }",
            "module Demo\nimport Numeric\nfn run(): Result<byte, ValueError> { Numeric.toByte<int>(1) }",
            "module Demo\nimport Numeric\nfn run(): Result<byte, ValueError> { let Numeric = 1\n Numeric.toByte(1) }",
            "module Demo\nimport Numeric\nfn run(): Result<byte, ValueError> { Numeric.toInt(1) }",
            "module Demo\nimport Numeric\nfn run<Numeric>(): Result<byte, ValueError> { Numeric.toByte(1) }",
            "module Demo\nimport Numeric\ntype ValueError { | Mine }\nfn run(): Result<byte, ValueError> { Numeric.toByte(1) }",
            "module Demo\nimport Numeric\ntype Numeric { value: int }\nfn run(): Result<byte, ValueError> { Numeric.toByte(1) }",
            "module Demo\nimport Numeric\nfn Numeric(): int { 1 }\nfn run(): Result<byte, ValueError> { Numeric.toByte(1) }",
            "module Demo\nimport Numeric\nfn run(): Result<int, ValueError> { Numeric.toByte(1) }",
            "module Demo\nimport Numeric\nfn run(): int { Numeric.toByte(1) }"
        ];
        foreach (var source in programs)
        {
            var result = DSharpCompiler.Compile(source, "numeric-invalid.ds");
            Assert.True(result.CSharp is null && result.Diagnostics.Count > 0, $"Expected rejection: {source}");
            Assert.All(result.Diagnostics, d => Assert.Equal("numeric-invalid.ds", d.Path));
        }
        var missingImport = DSharpCompiler.Compile(new[]
        {
            new SourceFile("other.ds", "module Other\nfn x(): int { 1 }"),
            new SourceFile("app.ds", "module App\nimport Other\nfn run(): Result<byte, ValueError> { Numeric.toByte(1) }")
        });
        Assert.Null(missingImport.CSharp);
        Assert.Contains(missingImport.Diagnostics, d => d.Code == "DS2007" && d.Path == "app.ds");
        foreach (var call in new[] { "Numeric.toByte(1)", "toByte(1)" })
        {
            var fileScoped = DSharpCompiler.Compile(new[]
            {
                new SourceFile("other.ds", "module Other\nimport Numeric\nfn x(): Result<byte, ValueError> { Numeric.toByte(1) }"),
                new SourceFile("app.ds", "module App\nimport Other\nfn run(): Result<byte, ValueError> { " + call + " }")
            });
            Assert.Null(fileScoped.CSharp);
            Assert.Contains(fileScoped.Diagnostics, d => d.Path == "app.ds" &&
                d.Code == (call.StartsWith("Numeric.", StringComparison.Ordinal) ? "DS2032" : "DS2009"));
        }
        foreach (var body in new[]
        {
            "fn run(): int { let Numeric = 1\n Numeric.toByte(1) }",
            "fn run<Numeric>(value: Numeric): int { Numeric.toByte(1) }"
        })
        {
            var shadowed = DSharpCompiler.Compile(new[]
            {
                new SourceFile("a.ds", "module A\nfn Numeric(): int { 1 }"),
                new SourceFile("b.ds", "module B\nfn Numeric(): int { 2 }"),
                new SourceFile("app.ds", "module App\nimport A\nimport B\nimport Numeric\n" + body)
            });
            Assert.Null(shadowed.CSharp);
            Assert.NotEmpty(shadowed.Diagnostics);
            Assert.DoesNotContain(shadowed.Diagnostics, d => d.Code == "DS2031");
        }
    }

    [Fact]
    public async Task CliReportsTheSameInvalidCallsAndAcceptsAValidCall()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "DSharp.slnx"))) current = current.Parent;
        Assert.NotNull(current);
        var cli = Path.Combine(current.FullName, "src/DSharp.Cli/bin/Release/net11.0/dsharp.dll");
        Assert.True(File.Exists(cli), $"Built CLI missing: {cli}");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-numeric-cli-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string[] invalid = [
                "module Demo\nimport Numeric\nfn run(): Result<byte, ValueError> { Numeric.toByte(true) }",
                "module Demo\nimport Numeric\nfn run(): Result<byte, ValueError> { Numeric.toByte() }",
                "module Demo\nfn run(): Result<byte, ValueError> { Numeric.toByte(1) }"
            ];
            foreach (var source in invalid)
            {
                var path = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".ds");
                await File.WriteAllTextAsync(path, source);
                var compilation = DSharpCompiler.Compile(source, path);
                Assert.Null(compilation.CSharp);
                var diagnostic = Assert.Single(compilation.Diagnostics);
                var expected = $"{diagnostic.Path}({diagnostic.Span.Line},{diagnostic.Span.Column}): {diagnostic.Code}: {diagnostic.Message}{Environment.NewLine}";
                var check = await RunCli(cli, directory, "check", path);
                Assert.Equal(1, check.ExitCode);
                Assert.Equal("", check.Stdout);
                Assert.Equal(expected, check.Stderr);
                var output = Path.Combine(directory, Guid.NewGuid().ToString("N"));
                var compile = await RunCli(cli, directory, "compile", path, output);
                Assert.Equal(1, compile.ExitCode);
                Assert.Equal("", compile.Stdout);
                Assert.Equal(expected, compile.Stderr);
                Assert.False(Directory.Exists(output));
            }
            var validPath = Path.Combine(directory, "valid.ds");
            await File.WriteAllTextAsync(validPath, "module Demo\nimport Numeric\nfn run(): Result<byte, ValueError> { Numeric.toByte(42) }");
            var valid = await RunCli(cli, directory, "check", validPath);
            Assert.Equal(0, valid.ExitCode);
            Assert.Equal("", valid.Stdout);
            Assert.Equal("", valid.Stderr);
            await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            var validOutput = Path.Combine(directory, "valid-output");
            var compiledValid = await RunCli(cli, directory, "compile", validPath, validOutput);
            Assert.True(compiledValid.ExitCode == 0, compiledValid.Stdout + compiledValid.Stderr);
            Assert.True(File.Exists(Path.Combine(validOutput, "Generated.cs")));
        }
        finally { Directory.Delete(directory, true); }
    }

    private static async Task<(int ExitCode, string Stdout, string Stderr)> RunCli(string cli, string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        start.Environment.Remove("DSHARP_RUNTIME_ASSEMBLY");
        start.ArgumentList.Add(cli);
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Numeric CLI check timed out."); }
        return (process.ExitCode, await stdout, await stderr);
    }

    private static int Tag(object value) => (int)value.GetType().GetProperty("__dsharp_tag", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(value)!;
    private static object Item(object value, int tag) => value.GetType().GetProperty($"__dsharp_case_{tag}_item_0", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(value)!;
    private static BigInteger BinaryTruncate(double value)
    {
        var bits = (ulong)BitConverter.DoubleToInt64Bits(value);
        var exponent = (int)((bits >> 52) & 0x7ff);
        var coefficient = new BigInteger(bits & ((1UL << 52) - 1));
        if (exponent != 0) coefficient += BigInteger.One << 52;
        var shift = exponent == 0 ? -1074 : exponent - 1023 - 52;
        var whole = shift >= 0 ? coefficient << shift : coefficient >> -shift;
        return (bits >> 63) == 0 ? whole : -whole;
    }
    private static BigInteger DecimalTruncate(decimal value)
    {
        var bits = decimal.GetBits(value);
        var coefficient = new BigInteger((uint)bits[0]) + (new BigInteger((uint)bits[1]) << 32) + (new BigInteger((uint)bits[2]) << 64);
        var whole = coefficient / BigInteger.Pow(10, (bits[3] >> 16) & 0x7f);
        return bits[3] < 0 ? -whole : whole;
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
