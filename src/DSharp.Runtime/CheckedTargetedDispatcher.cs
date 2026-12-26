using System.Collections.Frozen;
using System.Reflection;
using System.Text.Json;

namespace DSharp.Runtime;

internal interface ICheckedHostAdmission
{
    bool TryRun(Action submit);
}

internal interface ICheckedTargetedDispatcher : IActorDispatcher
{
    bool Bind<TInput>(ICheckedHostAdmission host, string target, Type result,
        IReadOnlyList<CheckedHostSpecialization> specializations, Func<TInput, CheckedSelection> select);
}

internal interface ITargetedIntakeStore
{
    TimeSpan RetentionHorizon { get; }
    void ValidateReady(string applicationId);
    Guid Accept(TargetedRequest request, Func<string?> selectImplementation, TargetedParentFence? parent);
}

internal enum TargetedIntakeProblem
{
    HostUnavailable, MissingContext, InvalidPayload, UnknownTarget, Conflict,
    ParentNotOwned, StoreUnavailable, AcknowledgementUnknown, UnsupportedOperation, PredicateFault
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
    private readonly Func<T, byte[]> encode;
    private readonly Func<ReadOnlyMemory<byte>, T>? decode;

    private TargetedJsonContract(string id, bool unit, JsonScalarRecordSchema schema, Func<T, object?[]> project,
        Func<JsonScalarRecord, T>? materialize = null)
    {
        CheckedTargetedIdentity.Validate(id);
        Id = id;
        AcceptsInput = true;
        var fields = Enumerable.Range(0, schema.Count).Select(schema.FieldAt).ToArray();
        Metadata = new JsonContractIdentity(JsonSerializer.SerializeToUtf8Bytes(new
        {
            id,
            codec = unit ? "unit-json-1" : "flat-record-json-1",
            fields = fields.Select(field => new { name = field.Name, kind = ScalarName(field) }).ToArray()
        }));
        var codec = new JsonRecordContract(Metadata, schema);
        encode = value =>
        {
            ArgumentNullException.ThrowIfNull(value);
            var present = Enumerable.Repeat(true, schema.Count).ToArray();
            return codec.Encode(JsonScalarRecord.Create(schema, project(value), present)).Payload;
        };
        if (materialize is not null)
        {
            decode = payload =>
            {
                var validated = JsonValidatedRecordPayload.Decode(schema, payload);
                if (!validated.IsSuccess) throw new InvalidOperationException("The stored targeted payload is invalid.");
                return materialize(validated.Value.Value);
            };
        }
    }

    private TargetedJsonContract(string id, JsonContractIdentity metadata, Func<T, byte[]> encode)
    {
        Id = id;
        Metadata = metadata;
        this.encode = encode;
    }

    internal string Id { get; }
    internal JsonContractIdentity Metadata { get; }
    internal bool AcceptsInput { get; }
    internal bool CanDecode => decode is not null;

    internal static TargetedJsonContract<T> Unit(string id)
    {
        var type = typeof(T);
        if (!type.IsValueType || type.IsPrimitive || type.IsEnum ||
            type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Length != 0)
            throw new ArgumentException("The Unit contract requires the checked empty value type.");
        return new(id, true, new([]), static _ => [], static _ => default!);
    }

    internal static TargetedJsonContract<T> Record(string id, JsonScalarRecordSchema schema, Func<T, object?[]> project)
        => CreateRecord(id, schema, project, null);

    internal static TargetedJsonContract<T> InputRecord(string id, JsonScalarRecordSchema schema,
        Func<T, object?[]> project, Func<JsonScalarRecord, T> materialize)
    {
        ArgumentNullException.ThrowIfNull(materialize);
        return CreateRecord(id, schema, project, materialize);
    }

    private static TargetedJsonContract<T> CreateRecord(string id, JsonScalarRecordSchema schema,
        Func<T, object?[]> project, Func<JsonScalarRecord, T>? materialize)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(project);
        if (schema.Count == 0) throw new ArgumentException("A flat message record requires fields.", nameof(schema));
        return new(id, false, schema, project, materialize);
    }

    internal static TargetedJsonContract<T> Scalar(string id, bool nullableString = false)
    {
        CheckedTargetedIdentity.Validate(id);
        var type = typeof(T);
        if (nullableString && type != typeof(string))
            throw new ArgumentException("The nullable string option requires a string result.", nameof(nullableString));
        if (type == typeof(bool)) return ForScalar<bool>("bool", JsonScalarCodec.EncodeBoolean);
        if (type == typeof(int)) return ForScalar<int>("int32", JsonScalarCodec.EncodeInteger);
        if (type == typeof(long)) return ForScalar<long>("int64", JsonScalarCodec.EncodeInt64);
        if (type == typeof(ulong)) return ForScalar<ulong>("uint64", JsonScalarCodec.EncodeUInt64);
        if (type == typeof(string)) return nullableString
            ? ForScalar<string?>("nullable-string", JsonScalarCodec.EncodeNullableString)
            : ForScalar<string>("string", JsonScalarCodec.EncodeString);
        if (type == typeof(bool?)) return ForScalar<bool?>("nullable-bool", JsonScalarCodec.EncodeNullableBoolean);
        if (type == typeof(int?)) return ForScalar<int?>("nullable-int32", JsonScalarCodec.EncodeNullableInteger);
        if (type == typeof(long?)) return ForScalar<long?>("nullable-int64", JsonScalarCodec.EncodeNullableInt64);
        if (type == typeof(ulong?)) return ForScalar<ulong?>("nullable-uint64", JsonScalarCodec.EncodeNullableUInt64);
        throw new ArgumentException("Unsupported targeted result scalar.");

        TargetedJsonContract<T> ForScalar<TScalar>(string kind, Func<TScalar, byte[]> write)
        {
            var metadata = new JsonContractIdentity(JsonSerializer.SerializeToUtf8Bytes(new { id, codec = "scalar-json-1", kind }));
            return new(id, metadata, (Func<T, byte[]>)(Delegate)write);
        }
    }

    internal static TargetedJsonContract<T> Result(string id, JsonScalarRecordSchema success,
        JsonScalarRecordSchema error, Func<T, (bool IsSuccess, JsonScalarRecord Payload)> project)
    {
        CheckedTargetedIdentity.Validate(id);
        ArgumentNullException.ThrowIfNull(success);
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(project);
        var schema = new JsonTaggedUnionSchema([new("Success", success), new("Error", error)]);
        var metadata = new JsonContractIdentity(JsonSerializer.SerializeToUtf8Bytes(new
        {
            id,
            codec = "tagged-result-json-1",
            shape = JsonSchemaFingerprint.ForUnion(schema)
        }));
        var codec = new JsonUnionContract(metadata, schema);
        return new(id, metadata, value =>
        {
            ArgumentNullException.ThrowIfNull(value);
            var (isSuccess, payload) = project(value);
            return codec.Encode(JsonTaggedUnion.Create(schema, isSuccess ? 0 : 1, payload)).Payload;
        });
    }

    internal byte[] Encode(T value) => encode(value);

    internal T Decode(ReadOnlyMemory<byte> payload) => (decode ??
        throw new InvalidOperationException("The targeted contract has no input decoder."))(payload);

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
        if (!input.AcceptsInput) throw new ArgumentException("The targeted intake input must be Unit or a flat record.", nameof(input));
        if (input.Id == result.Id && !input.Metadata.Matches(result.Metadata.Bytes))
            throw new ArgumentException("A contract identity cannot describe two different schemas.");
        LocalKey = localKey;
        TargetId = targetId;
        ImplementationId = implementationId;
        Input = input;
        Result = result;
        ContractMetadata = JsonSerializer.SerializeToUtf8Bytes(new[] { input.Metadata.Bytes, result.Metadata.Bytes });
    }

    internal string LocalKey { get; }
    internal string TargetId { get; }
    internal string ImplementationId { get; }
    internal TargetedJsonContract<TMessage> Input { get; }
    internal TargetedJsonContract<TResult> Result { get; }
    internal ReadOnlyMemory<byte> ContractMetadata { get; }
}

internal sealed class CheckedTargetedDispatcher<TMessage, TResult> : ICheckedTargetedDispatcher
{
    private sealed record BoundAdmission(ICheckedHostAdmission Host, Func<TMessage, CheckedSelection> Select);

    private readonly string applicationId;
    private readonly TargetedIntakeRoute<TMessage, TResult> current;
    private readonly ITargetedIntakeStore store;
    private readonly FrozenDictionary<Type, string> specializationIds;
    private BoundAdmission? admission;

    internal CheckedTargetedDispatcher(string applicationId, TargetedIntakeRoute<TMessage, TResult> current, ITargetedIntakeStore store)
        : this(applicationId, current, store, FrozenDictionary<Type, string>.Empty) { }

    internal CheckedTargetedDispatcher(string applicationId, TargetedIntakeRoute<TMessage, TResult> current,
        ITargetedIntakeStore store, IReadOnlyDictionary<Type, string> specializationIds)
    {
        CheckedTargetedIdentity.Validate(applicationId);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(specializationIds);
        if (store.RetentionHorizon <= TimeSpan.Zero || store.RetentionHorizon == TimeSpan.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(store), "A finite positive submission retention horizon is required.");
        this.applicationId = applicationId;
        this.current = current;
        this.store = store;
        this.specializationIds = specializationIds.ToFrozenDictionary();
    }

    internal TimeSpan RetentionHorizon => store.RetentionHorizon;

    internal TargetedIntakeRoute<TMessage, TResult> CurrentRoute => current;

    internal string SpecializationId(Type type) => specializationIds[type];

    internal TargetedIntakeRoute<TMessage, TResult>? RouteFor(ITargetedIntakeStore intake) =>
        ReferenceEquals(store, intake) ? current : null;

    bool ICheckedTargetedDispatcher.Bind<TInput>(ICheckedHostAdmission owner, string target, Type result,
        IReadOnlyList<CheckedHostSpecialization> specializations, Func<TInput, CheckedSelection> select)
    {
        if (target != current.LocalKey || typeof(TInput) != typeof(TMessage) || result != typeof(TResult) ||
            select is not Func<TMessage, CheckedSelection> checkedSelect || specializations.Count != specializationIds.Count)
            return false;
        var identities = new HashSet<string>(StringComparer.Ordinal) { current.ImplementationId };
        foreach (var candidate in specializations)
        {
            if (candidate.CanHandle is null || !specializationIds.TryGetValue(candidate.ActorType, out var id) ||
                !identities.Add(id)) return false;
            CheckedTargetedIdentity.Validate(id);
        }
        store.ValidateReady(applicationId);
        return Interlocked.CompareExchange(ref admission, new(owner, checkedSelect), null) is null;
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
        var bound = Volatile.Read(ref admission);
        var invocation = Guid.Empty;
        if (bound is null || !bound.Host.TryRun(() =>
        {
            byte[] payload;
            try { payload = requested.Input.Encode(message); }
            catch (Exception) { throw new TargetedIntakeException(TargetedIntakeProblem.InvalidPayload, requested.TargetId); }
            var operation = parent is null ? TargetedOperation.Dispatch : TargetedOperation.Invoke;
            var request = new TargetedRequest(applicationId, id, operation, requested.TargetId,
                payload, requested.ContractMetadata.ToArray(), [], parent?.InvocationId, parent?.AttemptId);
            invocation = store.Accept(request, () => SelectImplementation(bound, requested, message), parent);
        })) throw new TargetedIntakeException(TargetedIntakeProblem.HostUnavailable, requested.TargetId);
        return new InvocationReceipt(invocation);
    }

    private string? SelectImplementation(BoundAdmission bound, TargetedIntakeRoute<TMessage, TResult> requested, TMessage message)
    {
        if (requested.TargetId != current.TargetId || requested.LocalKey != current.LocalKey ||
            !requested.ContractMetadata.Span.SequenceEqual(current.ContractMetadata.Span)) return null;
        if (specializationIds.Count == 0) return current.ImplementationId;

        var selection = bound.Select(message);
        if (selection.Status == CheckedSelectionStatus.PredicateFault)
            throw new TargetedIntakeException(TargetedIntakeProblem.PredicateFault, requested.TargetId);
        if (selection.Status != CheckedSelectionStatus.Selected) return null;
        return selection.SelectedActor == current.LocalKey ? current.ImplementationId
            : specializationIds.GetValueOrDefault(selection.ActorType!);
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
