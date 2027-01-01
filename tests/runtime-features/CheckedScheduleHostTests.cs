using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class CheckedScheduleHostTests
{
    private const string Target = "Reports.Default";
    private const string TargetId = "report";
    private const string DescriptorName = "hourly";
    private const string ScheduleName = "report-hourly";
    private const string ZoneName = "Test/PlusOne";
    private static readonly DateTimeOffset Activation = new(2026, 6, 15, 0, 0, 0, TimeSpan.Zero);
    private static readonly TargetedJsonContract<int> Result = TargetedJsonContract<int>.Scalar("report-result");
    private static readonly JsonScalarRecordSchema Schema = new([new("count", JsonRecordFieldKind.Integer)]);
    private static readonly ConfigurationRegistration Settings =
        new(new([]), [new("test", null)], [], defaults: "{}"u8.ToArray());

    [Fact]
    public async Task CheckedDescriptorIsInertWithoutAnExplicitDeclaration()
    {
        var app = new TestHost();
        var hostRoute = app.Route with
        {
            CronDescriptors = [Descriptor with { Expression = "opaque until registered" }]
        };

        Assert.Null(await app.Start(hostRoute, null));
        Assert.True(app.Host.IsReady);
        Assert.Null(app.Host.GetSchedule(ScheduleName, app.Store));
        Assert.Equal(0, app.Encodes);
        Assert.Equal(0, app.ActorCalls);
        Assert.Equal(0, app.Store.Accepted);
        await app.Host.StopAsync();
    }

    [Fact]
    public async Task UsesTheBoundUnitCodec()
    {
        var provider = new Provider();
        var store = new Intake();
        var intake = new TargetedIntakeRoute<Unit, int>(Target, TargetId, "report-default",
            TargetedJsonContract<Unit>.Unit("report-unit"), Result);
        var dispatcher = new CheckedTargetedDispatcher<Unit, int>("reports", intake, store);
        var host = new CheckedApplicationHost<IProvider, Unit, int>();
        var route = new CheckedHostDeclaration<IProvider, Unit, int>(Target, "Provider", provider, false,
            (_, _) => throw new InvalidOperationException("Schedule startup cannot create an actor."),
            (_, _) => Task.FromResult(0))
        {
            DefaultActorType = typeof(Actor), CronDescriptors = [Descriptor with { MessageType = typeof(Unit) }]
        };

        Assert.Null(await host.StartRoutesWithSchedulesAsync(provider, _ => [route], Settings, "test", [],
            (value, _, _) => ValueTask.FromResult(new OpenedHostProvider<IProvider>(value, static () => ValueTask.CompletedTask)),
            new("reports", store, [Declaration(0) with { Message = new Unit() }]), dispatcher: dispatcher));

        var binding = Assert.IsType<FrozenHostSchedule>(host.GetSchedule(ScheduleName, store));
        Assert.Equal("{}", System.Text.Encoding.UTF8.GetString(binding.Message.Payload));
        Assert.Equal(typeof(Unit), binding.Descriptor.MessageType);
        Assert.Equal(0, store.Accepted);
        await host.StopAsync();
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("application")]
    [InlineData("store")]
    [InlineData("target")]
    [InlineData("target id")]
    [InlineData("actor")]
    [InlineData("input")]
    [InlineData("descriptor")]
    [InlineData("descriptor type")]
    [InlineData("no executable")]
    [InlineData("specialized")]
    [InlineData("codec")]
    [InlineData("encode failure")]
    [InlineData("cron")]
    [InlineData("missing rules")]
    [InlineData("wrong rules")]
    [InlineData("coverage")]
    [InlineData("activation offset")]
    [InlineData("recovery")]
    public async Task InvalidDeclarationsDoNotReachStoreOrProvider(string problem)
    {
        var app = new TestHost(cannotDecode: problem == "codec", encodeFails: problem == "encode failure");
        var route = problem switch
        {
            "descriptor type" => app.Route with { CronDescriptors = [Descriptor with { MessageType = typeof(OtherRequest) }] },
            "no executable" => app.Route with { CreateActor = null, InvokeHandle = null },
            "specialized" => app.Route with
            {
                Specializations = [new("Reports.Special", typeof(OtherActor), [])
                {
                    CanHandle = (Func<Request, bool>)(_ => throw new InvalidOperationException("No selection at startup."))
                }]
            },
            "cron" => app.Route with { CronDescriptors = [Descriptor with { Expression = "@hourly" }] },
            _ => app.Route
        };
        var initial = Declaration(9);
        var schedule = problem switch
        {
            "target" => initial with { Target = "Reports.Missing" },
            "target id" => initial with { PublicTargetId = "another-report" },
            "actor" => initial with { ActorType = typeof(OtherActor) },
            "input" => initial with { Message = new OtherRequest(9) },
            "descriptor" => initial with { DescriptorName = "missing" },
            "missing rules" => initial with { ZoneName = ZoneName },
            "wrong rules" => initial with
            {
                ZoneName = ZoneName, Rules = Rules("new"), ExpectedCalendar = new(ZoneName, Rules("old").Artifact)
            },
            "coverage" => initial with { ZoneName = ZoneName, Rules = Rules("test"), ActivatedAt = Activation.AddYears(2) },
            "activation offset" => initial with { ActivatedAt = Activation.ToOffset(TimeSpan.FromHours(1)) },
            "recovery" => initial with { RecoveryPolicy = null! },
            _ => initial
        };
        var set = new CheckedHostScheduleSet(problem == "application" ? "other-app" : "reports",
            problem == "store" ? new Intake() : app.Store,
            problem == "duplicate" ? [schedule, schedule with { Revision = "rev-2" }] : [schedule]);

        var failure = await app.Start(route, set);

        Assert.Equal(new HostStartupFailure(HostStartupFailureKind.Registration), failure);
        Assert.False(app.Host.IsReady);
        Assert.Null(app.Host.GetSchedule(ScheduleName, app.Store));
        Assert.Equal(0, app.Opens);
        Assert.Equal(0, app.ActorCalls);
        Assert.Equal(0, app.Store.Validations);
        Assert.Equal(0, app.Store.Accepted);
        await app.Host.StopAsync();
    }

    [Fact]
    public async Task PublishesOnlyFrozenBindingsAtReadinessAndKeepsThemLocalToTheHost()
    {
        var app = new TestHost();
        var other = new TestHost();
        var beforeReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var timeout = TimeSpan.FromSeconds(15);
        var rules = Rules("test");
        var policy = ScheduleRecoveryPolicy.CatchUp(3, TimeSpan.FromHours(2));
        var selected = Declaration(9) with
        {
            ZoneName = ZoneName, Rules = rules, ExpectedCalendar = new(ZoneName, rules.Artifact), RecoveryPolicy = policy
        };
        CheckedHostCronDescriptor[] descriptors = [Descriptor];
        CheckedHostSchedule[] declarations = [selected];
        var startup = app.Start(app.Route with { CronDescriptors = descriptors },
            new("reports", app.Store, declarations), async token =>
            {
                beforeReady.SetResult();
                await allowReady.Task.WaitAsync(timeout, token);
            });
        await beforeReady.Task.WaitAsync(timeout);
        Assert.False(app.Host.IsReady);
        Assert.Null(app.Host.GetSchedule(ScheduleName, app.Store));

        descriptors[0] = Descriptor with { Expression = "42 * * * *" };
        declarations[0] = selected with { Name = "replacement", Message = new Request(-1) };
        Assert.Null(await other.Start(other.Route, new("reports", other.Store, [Declaration(17)])));
        allowReady.SetResult();
        Assert.Null(await startup.WaitAsync(timeout));

        var binding = Assert.IsType<FrozenHostSchedule>(app.Host.GetSchedule(ScheduleName, app.Store));
        Assert.Equal(("reports", ScheduleName, "rev-1", TargetId, "report-default"),
            (binding.ApplicationId, binding.Name, binding.Revision, binding.PublicTargetId, binding.ImplementationId));
        Assert.Equal(Descriptor, binding.Descriptor);
        Assert.Equal(Activation, binding.ActivatedAt);
        Assert.Same(policy, binding.RecoveryPolicy);
        Assert.Equal(new ScheduleCalendarIdentity(ZoneName, rules.Artifact), binding.Calendar.Identity);
        Assert.True(binding.Calendar.MatchesInstant(Activation));
        Assert.False(binding.Calendar.MatchesInstant(Activation.AddMinutes(42)));
        Assert.True(binding.Message.Identity.AsSpan().SequenceEqual(app.IntakeRoute.ContractMetadata.Span));
        var returned = binding.Message.Payload;
        returned.AsSpan().Clear();
        Assert.Equal(new Request(9), app.IntakeRoute.Input.Decode(binding.Message.Payload));
        var otherBinding = Assert.IsType<FrozenHostSchedule>(other.Host.GetSchedule(ScheduleName, other.Store));
        Assert.Equal(new Request(17), other.IntakeRoute.Input.Decode(otherBinding.Message.Payload));
        Assert.True(otherBinding.Calendar.MatchesInstant(Activation));
        Assert.Null(app.Host.GetSchedule(ScheduleName, other.Store));
        Assert.Null(app.Host.GetSchedule("replacement", app.Store));
        Assert.Equal(1, app.Encodes);
        Assert.Equal(0, app.ActorCalls);
        Assert.Equal(0, app.Store.Accepted);
        await app.Host.StopAsync();
        Assert.Null(app.Host.GetSchedule(ScheduleName, app.Store));
        Assert.Same(otherBinding, other.Host.GetSchedule(ScheduleName, other.Store));
        await other.Host.StopAsync();
    }

    private static CheckedHostCronDescriptor Descriptor =>
        new(DescriptorName, typeof(Actor), typeof(Request), "0 * * * *");

    private static CheckedHostSchedule Declaration(int count) =>
        new(ScheduleName, "rev-1", Target, TargetId, typeof(Actor), DescriptorName,
            new Request(count), Activation, ScheduleRecoveryPolicy.Skip);

    private static ScheduleRuleSnapshot Rules(string release) => new(release,
        [new(ZoneName, Activation.AddDays(3), [new(Activation.AddDays(-3), 3_600)])], []);

    private sealed class TestHost
    {
        private readonly Provider provider = new();
        private readonly CheckedTargetedDispatcher dispatcher;
        internal CheckedApplicationHost<IProvider, Request, int> Host { get; } = new();
        internal Intake Store { get; } = new();
        internal TargetedIntakeRoute<Request, int> IntakeRoute { get; }
        internal CheckedHostDeclaration<IProvider, Request, int> Route { get; }
        internal int Opens;
        internal int Encodes;
        internal int ActorCalls;

        internal TestHost(bool cannotDecode = false, bool encodeFails = false)
        {
            var input = cannotDecode
                ? TargetedJsonContract<Request>.Record("report-input", Schema, Project)
                : TargetedJsonContract<Request>.InputRecord("report-input", Schema, Project,
                    fields => new((int)fields.ValueAt(0)!));
            IntakeRoute = new(Target, TargetId, "report-default", input, Result);
            dispatcher = new CheckedTargetedDispatcher<Request, int>("reports", IntakeRoute, Store);
            Route = new(Target, "Provider", provider, false, (_, _) =>
            {
                ActorCalls++;
                return new Actor();
            }, (_, request) => Task.FromResult(request.Count))
            {
                DefaultActorType = typeof(Actor), CronDescriptors = [Descriptor]
            };

            object?[] Project(Request request)
            {
                Encodes++;
                if (encodeFails) throw new InvalidOperationException("Encoding failed.");
                return [request.Count];
            }
        }

        internal Task<HostStartupFailure?> Start(CheckedHostDeclaration<IProvider, Request, int> route,
            CheckedHostScheduleSet? set, Func<CancellationToken, Task>? opening = null)
        {
            return set is null
                ? Host.StartAsync(provider, _ => route, Settings, "test", [], Open, dispatcher: dispatcher)
                : Host.StartRoutesWithSchedulesAsync(provider, _ => [route], Settings, "test", [], Open, set,
                    dispatcher: dispatcher);

            async ValueTask<OpenedHostProvider<IProvider>> Open(Provider value, JsonScalarRecord _, CancellationToken token)
            {
                Opens++;
                if (opening is not null) await opening(token);
                return new(value, static () => ValueTask.CompletedTask);
            }
        }
    }

    private sealed class Intake : ITargetedIntakeStore
    {
        internal int Validations;
        internal int Accepted;
        public TimeSpan RetentionHorizon => TimeSpan.FromHours(1);
        public void ValidateReady(string applicationId)
        {
            Assert.Equal("reports", applicationId);
            Validations++;
        }
        public Guid Accept(TargetedRequest request, Func<string?> selectImplementation, TargetedParentFence? parent)
        {
            Accepted++;
            throw new InvalidOperationException("Schedule startup cannot create an invocation.");
        }
    }

    private sealed record Request(int Count);
    private sealed record OtherRequest(int Count);
    private readonly record struct Unit;
    private sealed class Actor;
    private sealed class OtherActor;
    private interface IProvider;
    private sealed class Provider : IProvider;
}
