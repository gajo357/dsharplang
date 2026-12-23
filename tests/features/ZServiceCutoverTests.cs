using System.Reflection;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ZServiceCutoverTests
{
    private const string ScopedProvider = """
        module Demo

        interface Recorder { mark(value: int): int }
        resource Child(value: int, recorder: Recorder) {
            read(): int { let ignored = recorder.mark(20)
                value }
            release(): Unit { let ignored = recorder.mark(30)
                () }
        }
        interface Source {
            open(value: int): Result<Child, string>
            openDefault(value: int): Result<Child, string> { open(value) }
            async openAsync(input: Task<int>): Result<Child, string>
        }
        resource Container(recorder: Recorder): Source {
            open(value: int): Result<Child, string> {
                let ignored = recorder.mark(10)
                if value >= 0 { Success(Child(value, recorder)) } else { Error("missing") }
            }
            async openAsync(input: Task<int>): Result<Child, string> {
                let value = await input
                if value >= 0 { Success(Child(value, recorder)) } else { Error("missing") }
            }
            release(): Unit { let ignored = recorder.mark(40)
                () }
        }
        """;

    [Fact]
    public async Task MigratedScopedFactoryDispatchesAndReleasesInOrder()
    {
        const string functions = """
            fn number(value: Result<int, string>): int {
                match value { Success(answer) => answer
                    Error("missing") => -1
                    Error(_) => 0 }
            }
            fn fromDefault(value: int, recorder: Recorder): Result<int, string> {
                using container = Container(recorder)
                using child = container.openDefault(value)?
                Success(child.read() + 2)
            }
            fn answer(value: int, recorder: Recorder): int { number(fromDefault(value, recorder)) }
            async fn delayed(input: Task<int>, recorder: Recorder): Result<int, string> {
                using container = Container(recorder)
                using child = (await container.openAsync(input))?
                Success(child.read() + 2)
            }
            async fn delayedAnswer(input: Task<int>, recorder: Recorder): int {
                number(await delayed(input, recorder))
            }
            """;
        var compiled = DSharpCompiler.Compile(ScopedProvider + "\n" + functions, "scoped-provider.ds");
        Assert.True(compiled.CSharp is not null, string.Join("\n", compiled.Diagnostics));
        Assert.Empty(compiled.Diagnostics);
        await OwnedServiceFactoryTests.WithGenerated(compiled.CSharp!, "Demo", async module =>
        {
            var answer = module.GetMethod("answer", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
            var delayedAnswer = module.GetMethod("delayedAnswer", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
            var observed = new List<int>();
            var recorder = DispatchProxy.Create(answer.GetParameters()[1].ParameterType, typeof(OwnedServiceFactoryTests.TrackerProxy));
            ((OwnedServiceFactoryTests.TrackerProxy)recorder).Mark = value =>
            {
                observed.Add(value);
                return value;
            };
            Assert.Equal(42, Assert.IsType<int>(answer.Invoke(null, [40, recorder])));
            Assert.Equal([10, 20, 30, 40], observed);
            observed.Clear();
            Assert.Equal(-1, Assert.IsType<int>(answer.Invoke(null, [-2, recorder])));
            Assert.Equal([10, 40], observed);
            observed.Clear();
            var gate = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            var pending = Assert.IsAssignableFrom<Task<int>>(delayedAnswer.Invoke(null, [gate.Task, recorder]));
            Assert.False(pending.IsCompleted);
            Assert.Empty(observed);
            gate.SetResult(40);
            Assert.Equal(42, await pending.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.Equal([20, 30, 40], observed);
        });
    }

    [Fact]
    public void CutoverRejectsOldConstructionAndScopedInterfaceEscape()
    {
        const string caption = "module Demo\ninterface Read { value(): int }\n";
        const string implementation = "type Fixed: Read { fn value() { 42 } }\n";
        CheckRejected(caption + "service Fixed: Read { value() { 42 } }", "DS1002");
        CheckRejected(caption + "provider Fixed: Read { value() { 42 } }", "DS1002");
        CheckRejected(caption + implementation + "fn bad(): Read { Fixed() }", "DS2016");
        CheckRejected(caption + "fn bad(): Read { Fixed().value() }", "DS2009");
        CheckRejected(ScopedProvider + "\nfn bad(recorder: Recorder): Source {\n" +
            "    using container = Container(recorder)\n    container\n}", "DS2041");
        CheckRejected(ScopedProvider + "\nfn bad(recorder: Recorder): Unit {\n" +
            "    using container = Container(recorder)\n    let child = container.openDefault(40)\n    ()\n}", "DS2041");
        CheckRejected(ScopedProvider + "\nfn bad(recorder: Recorder): Result<Child, string> {\n" +
            "    using container = Container(recorder)\n    container.openDefault(40)\n}", "DS2041");
        CheckRejected(caption + "type Invalid: Read { other: Read\n fn value() { other.value() } }", "DS2040");
        CheckRejected(caption + implementation + "interface Export { get(): Read { Fixed {} } }\n" +
            "resource Invalid: Export { release(): Unit { () } }", "DS2041");
        CheckRejected(caption + "interface Cleanup { release(): Unit }\n" +
            "resource Invalid: Cleanup { release(): Unit { () } }", "DS2041");

        static void CheckRejected(string source, string code)
        {
            var result = DSharpCompiler.Compile(source, "service-cutover.ds");
            Assert.Null(result.CSharp);
            Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == code &&
                diagnostic.Path == "service-cutover.ds" && diagnostic.Span.Line > 2);
        }
    }
}
