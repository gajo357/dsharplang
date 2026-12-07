using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.Loader;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class UniqueBareExtensionValueTests
{
    [Fact]
    public async Task UniqueBareImmutableExtensionsInferValuesAndPreservePrecedence()
    {
        const string source = """
            module Demo
            type Invoice { value: int }
            type Holder { add: int }
            fn make(mark: (int)->int): Invoice {
                let ignored = mark(1)
                Invoice { value = 40 }
            }
            extend Invoice {
                fn add(self, value: int): int { self.value + value }
                fn sum(self, first: int, second: int): int { self.value + first + second }
                fn get(self): int { self.value + 2 }
                fn exact(self): int { 42 }
                fn exact(self, value: int): int { self.value + value }
                fn produce(self): (int)->int { (value: int) => value + 100 }
                fn produce(self, value: int): int { self.value + value }
                async fn watch(self, mark: (int)->int, gate: Task<int>): int {
                    let ignored = mark(2)
                    self.value + await gate
                }
            }
            extend string? {
                fn lengthOr(self, fallback: int): int { if self == null { fallback } else { 0 } }
            }
            extend Holder { fn add(self, amount: int): int { self.add + amount } }
            fn factory(mark: (int)->int): (int)->int {
                let partial = make(mark).add
                partial
            }
            fn asyncFactory(mark: (int)->int): ((int)->int, Task<int>)->Task<int> {
                let partial = make(mark).watch
                partial
            }
            fn answer(): bool {
                let invoice = Invoice { value = 40 }
                let add = invoice.add
                let sum = invoice.sum
                let zero = invoice.get
                let full = invoice.exact()
                let callable = invoice.produce()
                let text: string? = null
                let nullPartial = text.lengthOr
                let holder = Holder { add = 42 }
                add(2) == 42 && add(3) == 43 && sum(1,1) == 42 && zero() == 42 && full == 42 && callable(2) == 102 && nullPartial(42) == 42 && holder.add == 42
            }
            """;
        var compiled = DSharpCompiler.Compile(source, "unique-bare-extension.ds");
        Assert.True(compiled.CSharp is not null, string.Join("\n", compiled.Diagnostics));
        Assert.Empty(compiled.Diagnostics);
        await WithGenerated(compiled.CSharp!, "Demo", async type =>
        {
            Assert.Equal(true, Method(type, "answer").Invoke(null, null));
            var events = new List<int>();
            var factory = Method(type, "factory");
            var mark = Adapt(factory.GetParameters()[0].ParameterType, value => { events.Add(value); return value; });
            var add = Assert.IsAssignableFrom<Delegate>(factory.Invoke(null, [mark]));
            Assert.Equal(new[] { 1 }, events);
            Assert.Equal(42, add.DynamicInvoke(2));
            Assert.Equal(43, add.DynamicInvoke(3));
            Assert.Equal(new[] { 1 }, events);
            var asyncFactory = Method(type, "asyncFactory");
            var asyncMark = Adapt(asyncFactory.GetParameters()[0].ParameterType, value => { events.Add(value); return value; });
            var watch = Assert.IsAssignableFrom<Delegate>(asyncFactory.Invoke(null, [asyncMark]));
            Assert.Equal(new[] { 1, 1 }, events);
            var callbackType = watch.GetType().GetMethod("Invoke")!.GetParameters()[0].ParameterType;
            var callback = Adapt(callbackType, value => { events.Add(value); return value; });
            var gate = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            var pending = Assert.IsAssignableFrom<Task<int>>(watch.DynamicInvoke(callback, gate.Task));
            Assert.Equal(new[] { 1, 1, 2 }, events);
            Assert.False(pending.IsCompleted);
            gate.SetResult(2);
            Assert.Equal(42, await pending.WaitAsync(TimeSpan.FromSeconds(10)));
        });
        await ImportedAndRejected();
    }

    private static async Task ImportedAndRejected()
    {
        var model = new SourceFile("model.ds", "module Model\ntype Invoice { value: int }");
        var pricing = new SourceFile("pricing.ds", "module Pricing\nimport Model\nextend Invoice { fn add(self, fee: int): int { self.value + fee } }");
        var app = new SourceFile("app.ds", "module App\nimport Model\nimport Pricing\nfn answer(): int { let p = Invoice { value = 40 }.add\n p(2) }");
        var result = DSharpCompiler.Compile([model, pricing, app]);
        Assert.True(result.CSharp is not null, string.Join("\n", result.Diagnostics));
        await WithGenerated(result.CSharp!, "App", type => { Assert.Equal(42, Method(type, "answer").Invoke(null, null)); return Task.CompletedTask; });
        var hidden = new SourceFile("hidden.ds", "module App\nimport Model\nfn bad(): int { let p = Invoice { value = 40 }.add\n p(2) }");
        Assert.Null(DSharpCompiler.Compile([model, pricing, hidden]).CSharp);
        var other = new SourceFile("other.ds", "module Other\nimport Model\nextend Invoice { fn add(self, fee: int): int { self.value + fee + 1 } }");
        foreach (var imports in new[] { "import Pricing\nimport Other", "import Other\nimport Pricing" })
        {
            var ambiguous = new SourceFile("ambiguous.ds", "module App\nimport Model\n" + imports + "\nfn bad(): Unit { let p = Invoice { value = 40 }.add\n () }");
            var rejected = DSharpCompiler.Compile([model, pricing, other, ambiguous]);
            Assert.Null(rejected.CSharp);
            Assert.Contains(rejected.Diagnostics, diagnostic => diagnostic.Code == "DS2018");
        }
        var unsafeReceiver = DSharpCompiler.Compile("""
            module Invalid
            interface Provider { get(): int }
            service S: Provider { get() { 42 } }
            extend Provider { fn add(self, value: int): int { self.get() + value } }
            fn bad(p: Provider): Unit { let f = p.add
                () }
            """, "unsafe-extension.ds");
        Assert.Null(unsafeReceiver.CSharp);
        Assert.NotEmpty(unsafeReceiver.Diagnostics);
        var intrinsicCollision = DSharpCompiler.Compile("""
            module Invalid
            extend List<int> { fn get(self, name: string): int { 42 } }
            fn bad(): Unit { let value = [1].get
                () }
            """, "intrinsic-precedence.ds");
        Assert.Null(intrinsicCollision.CSharp);
        Assert.NotEmpty(intrinsicCollision.Diagnostics);
    }

    private static MethodInfo Method(Type type, string name) => type.GetMethod(name,
        BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
    private static Delegate Adapt(Type delegateType, Func<int,int> callback)
    {
        var value = Expression.Parameter(typeof(int), "value");
        return Expression.Lambda(delegateType, Expression.Invoke(Expression.Constant(callback), value), value).Compile();
    }
    private static async Task WithGenerated(string csharp, string module, Func<Type, Task> verify)
    {
        var assemblyName = "DSharpUniqueEmpty_" + Guid.NewGuid().ToString("N");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-unique-bare-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.cs"), csharp);
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net11.0</TargetFramework><AssemblyName>" + assemblyName + "</AssemblyName><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup></Project>");
            await File.WriteAllTextAsync(Path.Combine(directory, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}");
            await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var argument in new[] { "build", "Generated.csproj", "--nologo", "--verbosity", "quiet" }) start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Generated extension host timed out."); }
            Assert.True(process.ExitCode == 0, await stdout + await stderr);
            var context = new AssemblyLoadContext("unique-bare-extension-" + Guid.NewGuid(), isCollectible: false);
            var assembly = context.LoadFromAssemblyPath(Path.Combine(directory, "bin/Debug/net11.0", assemblyName + ".dll"));
            await verify(Assert.Single(assembly.GetTypes(), candidate => candidate.Name == module));
        }
        finally { Directory.Delete(directory, true); }
    }
}
