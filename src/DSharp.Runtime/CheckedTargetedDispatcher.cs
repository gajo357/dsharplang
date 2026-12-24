using System.Reflection;
using System.Text.Json;

namespace DSharp.Runtime;

internal interface ICheckedHostAdmission
{
    bool TryRun(Action submit);
}

internal interface ICheckedTargetedDispatcher : IActorDispatcher
{
    bool Bind(ICheckedHostAdmission host, string target, Type message, Type result);
}

internal interface ITargetedIntakeStore
{
    TimeSpan RetentionHorizon { get; }
    void ValidateReady(string applicationId);
    Guid Accept(TargetedRequest request, Func<string?> selectDefault, TargetedParentFence? parent);
}

internal enum TargetedIntakeProblem
{
    HostUnavailable, MissingContext, InvalidPayload, UnknownTarget, Conflict,
    ParentNotOwned, StoreUnavailable, AcknowledgementUnknown, UnsupportedOperation
}

internal sealed class TargetedIntakeException(TargetedIntakeProblem problem, string? requestedTarget = null)
    : Exception($"Targeted submission failed: {problem}.")
{
    internal TargetedIntakeProblem Problem { get; } = problem;
    internal string? RequestedTarget { get; } = requestedTarget;
}

internal sealed record TargetedParentFence(string InvocationId, string AttemptId, string Token);

// The trusted embedding owns the typed projection in the checked field order.
// The descriptor and existing encoder together define exact comparison bytes.
internal sealed class TargetedJsonContract<T>
{
    private readonly JsonScalarRecordSchema schema;
    private readonly JsonRecordContract codec;
    private readonly Func<T, object?[]> project;

    private TargetedJsonContract(string id, bool unit, JsonScalarRecordSchema schema, Func<T, object?[]> project)
    {
        CheckedTargetedIdentity.Validate(id);
        Id = id;
        this.schema = schema;
        this.project = project;
        var fields = Enumerable.Range(0, schema.Count).Select(schema.FieldAt).ToArray();
        Metadata = new JsonContractIdentity(JsonSerializer.SerializeToUtf8Bytes(new
        {
            id,
            codec = unit ? "unit-json-1" : "flat-record-json-1",
            fields = fields.Select(field => new { name = field.Name, kind = ScalarName(field) }).ToArray()
        }));
        codec = new(Metadata, schema);
    }

    internal string Id { get; }
    internal JsonContractIdentity Metadata { get; }

    internal static TargetedJsonContract<T> Unit(string id)
    {
        var type = typeof(T);
        if (!type.IsValueType || type.IsPrimitive || type.IsEnum ||
            type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Length != 0)
            throw new ArgumentException("The Unit contract requires the checked empty value type.");
        return new(id, true, new([]), static _ => []);
    }

    internal static TargetedJsonContract<T> Record(string id, JsonScalarRecordSchema schema, Func<T, object?[]> project)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(project);
        if (schema.Count == 0) throw new ArgumentException("A flat message record requires fields.", nameof(schema));
        return new(id, false, schema, project);
    }

    internal byte[] Encode(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var fields = project(value);
        var present = Enumerable.Repeat(true, schema.Count).ToArray();
        return codec.Encode(JsonScalarRecord.Create(schema, fields, present)).Payload;
    }

    private static string ScalarName(JsonRecordField field) => (field.Kind, field.Optional) switch
    {
        (JsonRecordFieldKind.Boolean, false) => "bool",
        (JsonRecordFieldKind.Integer, false) => "int32",
        (JsonRecordFieldKind.Int64, false) => "int64",
        (JsonRecordFieldKind.UInt64, false) => "uint64",
        (JsonRecordFieldKind.String, false) => "string",
        (JsonRecordFieldKind.NullableBoolean, false) => "nullable-bool",
        (JsonRecordFieldKind.NullableInteger, false) => "nullable-int32",
        (JsonRecordFieldKind.NullableInt64, false) => "nullable-int64",
        (JsonRecordFieldKind.NullableUInt64, false) => "nullable-uint64",
        (JsonRecordFieldKind.NullableString, false) => "nullable-string",
        _ => throw new ArgumentException("Unsupported field in a targeted intake contract.")
    };
}

internal static class CheckedTargetedIdentity
{
    internal static void Validate(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        if (value.Contains('\0') || !JsonScalarCodec.IsValidUtf16(value))
            throw new ArgumentException("A targeted identity must be well-formed and contain no nulls.");
    }
}

internal sealed class TargetedIntakeRoute<TMessage, TResult>
{
    internal TargetedIntakeRoute(string localKey, string targetId, string implementationId,
        TargetedJsonContract<TMessage> input, TargetedJsonContract<TResult> result)
    {
        CheckedTargetedIdentity.Validate(localKey);
        CheckedTargetedIdentity.Validate(targetId);
        CheckedTargetedIdentity.Validate(implementationId);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(result);
        if (input.Id == result.Id && !input.Metadata.Matches(result.Metadata.Bytes))
            throw new ArgumentException("A contract identity cannot describe two different schemas.");
        LocalKey = localKey;
        TargetId = targetId;
        ImplementationId = implementationId;
        Input = input;
        ContractMetadata = JsonSerializer.SerializeToUtf8Bytes(new[] { input.Metadata.Bytes, result.Metadata.Bytes });
    }

    internal string LocalKey { get; }
    internal string TargetId { get; }
    internal string ImplementationId { get; }
    internal TargetedJsonContract<TMessage> Input { get; }
    internal ReadOnlyMemory<byte> ContractMetadata { get; }
}

internal sealed class CheckedTargetedDispatcher<TMessage, TResult> : ICheckedTargetedDispatcher
{
    private readonly string applicationId;
    private readonly TargetedIntakeRoute<TMessage, TResult> current;
    private readonly ITargetedIntakeStore store;
    private ICheckedHostAdmission? host;

    internal CheckedTargetedDispatcher(string applicationId, TargetedIntakeRoute<TMessage, TResult> current, ITargetedIntakeStore store)
    {
        CheckedTargetedIdentity.Validate(applicationId);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(store);
        if (store.RetentionHorizon <= TimeSpan.Zero || store.RetentionHorizon == TimeSpan.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(store), "A finite positive submission retention horizon is required.");
        this.applicationId = applicationId;
        this.current = current;
        this.store = store;
    }

    internal TimeSpan RetentionHorizon => store.RetentionHorizon;

    bool ICheckedTargetedDispatcher.Bind(ICheckedHostAdmission owner, string target, Type message, Type result)
    {
        if (target != current.LocalKey || message != typeof(TMessage) || result != typeof(TResult)) return false;
        store.ValidateReady(applicationId);
        return Interlocked.CompareExchange(ref host, owner, null) is null;
    }

    internal IActorDispatcher ForSubmission(string id, TargetedIntakeRoute<TMessage, TResult> requested)
    {
        CheckedTargetedIdentity.Validate(id);
        ArgumentNullException.ThrowIfNull(requested);
        return new Submission(this, id, requested);
    }

    internal InvocationReceipt AcceptAwaited(string id, TargetedIntakeRoute<TMessage, TResult> requested,
        TMessage message, TargetedParentFence parent)
    {
        CheckedTargetedIdentity.Validate(id);
        ArgumentNullException.ThrowIfNull(requested);
        ArgumentNullException.ThrowIfNull(parent);
        CheckedTargetedIdentity.Validate(parent.InvocationId);
        CheckedTargetedIdentity.Validate(parent.AttemptId);
        CheckedTargetedIdentity.Validate(parent.Token);
        return Accept(id, requested, message, parent);
    }

    private InvocationReceipt Accept(string id, TargetedIntakeRoute<TMessage, TResult> requested, TMessage message,
        TargetedParentFence? parent = null)
    {
        var admittedHost = Volatile.Read(ref host);
        var invocation = Guid.Empty;
        if (admittedHost is null || !admittedHost.TryRun(() =>
        {
            byte[] payload;
            try { payload = requested.Input.Encode(message); }
            catch (Exception) { throw new TargetedIntakeException(TargetedIntakeProblem.InvalidPayload, requested.TargetId); }
            var operation = parent is null ? TargetedOperation.Dispatch : TargetedOperation.Invoke;
            var request = new TargetedRequest(applicationId, id, operation, requested.TargetId,
                payload, requested.ContractMetadata.ToArray(), [], parent?.InvocationId, parent?.AttemptId);
            invocation = store.Accept(request, () => requested.TargetId == current.TargetId &&
                requested.LocalKey == current.LocalKey && requested.ContractMetadata.Span.SequenceEqual(current.ContractMetadata.Span)
                ? current.ImplementationId : null, parent);
        })) throw new TargetedIntakeException(TargetedIntakeProblem.HostUnavailable, requested.TargetId);
        return new InvocationReceipt(invocation);
    }

    public Task<InvocationReceipt> Dispatch<T, R>(ActorRoute<T, R> route, T message) =>
        Task.FromException<InvocationReceipt>(new TargetedIntakeException(TargetedIntakeProblem.MissingContext));

    public Task<R> Invoke<T, R>(ActorRoute<T, R> route, T message) => Unsupported<R>();
    public Task<PublicationReceipt> Publish<T>(MessageContract<T> contract, T message) => Unsupported<PublicationReceipt>();

    private static Task<T> Unsupported<T>() =>
        Task.FromException<T>(new TargetedIntakeException(TargetedIntakeProblem.UnsupportedOperation));

    private sealed class Submission(CheckedTargetedDispatcher<TMessage, TResult> owner, string id,
        TargetedIntakeRoute<TMessage, TResult> requested) : IActorDispatcher
    {
        public Task<InvocationReceipt> Dispatch<T, R>(ActorRoute<T, R> route, T message)
        {
            if ((object?)route is not ActorRoute<TMessage, TResult> typed || typed.Key != requested.LocalKey)
                return Task.FromException<InvocationReceipt>(new TargetedIntakeException(TargetedIntakeProblem.UnknownTarget, requested.TargetId));
            try { return Task.FromResult(owner.Accept(id, requested, (TMessage)(object?)message!)); }
            catch (TargetedIntakeException failure) { return Task.FromException<InvocationReceipt>(failure); }
        }

        public Task<R> Invoke<T, R>(ActorRoute<T, R> route, T message) => Unsupported<R>();
        public Task<PublicationReceipt> Publish<T>(MessageContract<T> contract, T message) => Unsupported<PublicationReceipt>();
    }
}
