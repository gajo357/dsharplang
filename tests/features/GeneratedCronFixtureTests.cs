using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class GeneratedCronFixtureTests
{
    [Fact]
    public void ChecksTheDescriptorAndEmitsAnExecutableStartupRecipe()
    {
        var compilation = DSharpCompiler.Compile(Source, "cron-restart.ds");
        Assert.Empty(compilation.Diagnostics);
        var recipe = Assert.IsType<BoundStartupRecipe>(compilation.Startup);
        Assert.Equal("CronRestart.Reminder", recipe.Actor.Name);
        var cron = Assert.Single(recipe.Actor.CronBindings);
        Assert.Equal(("nightly", "* * * * *", "CronRestart.Request"), (cron.ScheduleName, cron.Expression, cron.MessageType));
        Assert.Equal(recipe.Actor.InputType, cron.MessageType);
        Assert.Empty(recipe.Specializations);
        Assert.NotNull(compilation.CSharp);
        Assert.Contains("CreateActor = static (resource, dispatcher) => new __DSharp_Functions.__DSharp_Actor_0(resource)", compilation.CSharp);
        Assert.Contains("InvokeHandle = static (actor, message) => ((__DSharp_Functions.__DSharp_Actor_0)actor).__dsharp_handle(message)",
            compilation.CSharp);
    }

    internal const string Source = """
        module CronRestart
        import DSharp.Hosting

        type Request { amount: int }
        interface Reader { read(value: int): int }

        actor Reminder(reader: Reader) {
            trigger Cron<Request>("nightly", "* * * * *")
            Handle(message: Request): int { reader.read(message.amount) + 1 }
        }

        fn configure(config: ApplicationConfig, provider: ResourceProvider<Reader>): Unit {
            config.Bind(provider)
            config.Register<Reminder>()
            ()
        }
        """ + "\n";
}
