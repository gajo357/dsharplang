using System.Collections.Frozen;
using System.Reflection;
using System.Text.Json;

namespace DSharp.Runtime;

internal interface ICheckedHostAdmission
{
    bool TryRun(Action submit);
    PublicationAcceptResult AcceptPublication<TMessage>(ICheckedPublicationIntakeStore store,
        string submissionId, TargetedJsonContract<TMessage> input, TMessage message);
}

internal interface ITargetedIntakeStore
{
    TimeSpan RetentionHorizon { get; }
    void ValidateReady(string applicationId);
    void ValidateReady(string applicationId, IReadOnlySet<string> publicTargetIds) => ValidateReady(applicationId);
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

internal abstract class CheckedTargetedRoute(string localKey, string targetId,
    string inputId, JsonContractIdentity input, string resultId, JsonContractIdentity result)
{
    internal string LocalKey { get; } = localKey;
    internal string TargetId { get; } = targetId;
    internal IEnumerable<KeyValuePair<string, JsonContractIdentity>> Contracts =>
        [new(inputId, input), new(resultId, result)];

    internal abstract bool AcceptsPublicationInput(ReadOnlySpan<byte> metadata);
    internal abstract string? SelectedImplementation(CheckedSelection selection);
}

internal sealed class CheckedTargetedRoute<TMessage, TResult> : CheckedTargetedRoute
{
    private readonly FrozenDictionary<Type, string> specializationIds;

    internal CheckedTargetedRoute(TargetedIntakeRoute<TMessage, TResult> route,
        IReadOnlyDictionary<Type, string>? specializationIds = null)
        : base(route.LocalKey, route.TargetId, route.Input.Id, route.Input.Metadata, route.Result.Id, route.Result.Metadata)
    {
        Route = route;
        this.specializationIds = specializationIds?.ToFrozenDictionary() ?? FrozenDictionary<Type, string>.Empty;
    }

    internal TargetedIntakeRoute<TMessage, TResult> Route { get; }

    internal string SpecializationId(Type type) => specializationIds[type];

    internal override bool AcceptsPublicationInput(ReadOnlySpan<byte> metadata) =>
        Route.Input.CanDecode && Route.Input.Metadata.Matches(metadata);

    internal override string? SelectedImplementation(CheckedSelection selection) =>
        selection.SelectedActor == Route.LocalKey ? Route.ImplementationId
            : specializationIds.GetValueOrDefault(selection.ActorType!);

    internal Delegate? Bind(IReadOnlyList<CheckedHostSpecialization> specializations, Func<TMessage, CheckedSelection> select)
    {
        if (specializations.Count != specializationIds.Count) return null;
        var identities = new HashSet<string>(StringComparer.Ordinal) { Route.ImplementationId };
        foreach (var candidate in specializations)
        {
            if (candidate.CanHandle is null || !specializationIds.TryGetValue(candidate.ActorType, out var id) ||
                !identities.Add(id)) return null;
            CheckedTargetedIdentity.Validate(id);
        }
        return (TargetedIntakeRoute<TMessage, TResult> requested, TMessage message) => Select(requested, message, select);
    }

    private string? Select(TargetedIntakeRoute<TMessage, TResult> requested, TMessage message,
        Func<TMessage, CheckedSelection> select)
    {
        if (requested.TargetId != Route.TargetId ||
            !requested.ContractMetadata.Span.SequenceEqual(Route.ContractMetadata.Span)) return null;
        if (specializationIds.Count == 0) return Route.ImplementationId;

        var selection = select(message);
        if (selection.Status == CheckedSelectionStatus.PredicateFault)
            throw new TargetedIntakeException(TargetedIntakeProblem.PredicateFault, requested.TargetId);
        if (selection.Status != CheckedSelectionStatus.Selected) return null;
        return SelectedImplementation(selection);
    }
}

internal class CheckedTargetedDispatcher : IActorDispatcher
{
    private sealed record BoundAdmission(ICheckedHostAdmission Host, FrozenDictionary<string, Delegate> Selectors);

    private readonly string applicationId;
    private readonly ITargetedIntakeStore store;
    private readonly FrozenDictionary<string, CheckedTargetedRoute> routes;
    private readonly FrozenSet<string> publicTargetIds;
    private readonly object bindingGate = new();
    private BoundAdmission? admission;

    internal CheckedTargetedDispatcher(string applicationId, ITargetedIntakeStore store,
        IReadOnlyList<CheckedTargetedRoute> routes)
    {
        CheckedTargetedIdentity.Validate(applicationId);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(routes);
        if (store.RetentionHorizon <= TimeSpan.Zero || store.RetentionHorizon == TimeSpan.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(store), "A finite positive submission retention horizon is required.");
        var localRoutes = new Dictionary<string, CheckedTargetedRoute>(StringComparer.Ordinal);
        var targetIds = new HashSet<string>(StringComparer.Ordinal);
        var contracts = new Dictionary<string, JsonContractIdentity>(StringComparer.Ordinal);
        foreach (var route in routes)
        {
            ArgumentNullException.ThrowIfNull(route);
            if (!localRoutes.TryAdd(route.LocalKey, route) || !targetIds.Add(route.TargetId))
                throw new ArgumentException("The same public target is bound more than once.", nameof(routes));
            foreach (var (id, metadata) in route.Contracts)
                if (!contracts.TryAdd(id, metadata) && !contracts[id].Matches(metadata.Bytes))
                    throw new ArgumentException("A contract identity cannot describe two different schemas.", nameof(routes));
        }
        this.applicationId = applicationId;
        this.store = store;
        this.routes = localRoutes.ToFrozenDictionary(StringComparer.Ordinal);
        publicTargetIds = targetIds.ToFrozenSet(StringComparer.Ordinal);
    }

    internal string ApplicationId => applicationId;
    internal TimeSpan RetentionHorizon => store.RetentionHorizon;

    internal bool UsesStore(ITargetedIntakeStore intake) => ReferenceEquals(store, intake);

    internal CheckedTargetedRoute GetRoute(string localKey) => routes[localKey];

    internal CheckedTargetedRoute? FindRoute(string localKey) => routes.GetValueOrDefault(localKey);

    internal bool Bind<TResource>(ICheckedHostAdmission host,
        IReadOnlyDictionary<string, CheckedHostRegistration<TResource>> declarations) where TResource : class
    {
        if (routes.Count != declarations.Count || Volatile.Read(ref admission) is not null) return false;
        var selectors = new Dictionary<string, Delegate>(StringComparer.Ordinal);
        foreach (var (key, declaration) in declarations)
        {
            if (!routes.TryGetValue(key, out var route) || declaration.BindTargeted(route) is not { } select)
                return false;
            selectors.Add(key, select);
        }
        var binding = new BoundAdmission(host, selectors.ToFrozenDictionary(StringComparer.Ordinal));
        lock (bindingGate)
        {
            if (admission is not null) return false;
            store.ValidateReady(applicationId, publicTargetIds);
            Volatile.Write(ref admission, binding);
        }
        return true;
    }

    internal IActorDispatcher ForRouteSubmission<TMessage, TResult>(string id, TargetedIntakeRoute<TMessage, TResult> requested)
    {
        CheckedTargetedIdentity.Validate(id);
        ArgumentNullException.ThrowIfNull(requested);
        return new Submission<TMessage, TResult>(this, id, requested);
    }

    // The embedding supplies both the compiler's local descriptor and the
    // reviewed durable codec. A local key alone has no storage semantics.
    internal IActorDispatcher ForPublicationSubmission<TMessage>(string id,
        MessageContract<TMessage> contract, TargetedJsonContract<TMessage> input)
    {
        CheckedTargetedIdentity.Validate(id);
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(input);
        return new PublicationSubmission<TMessage>(this, id, contract, input);
    }

    private PublicationReceipt AcceptPublication<TMessage>(string id, TargetedJsonContract<TMessage> input, TMessage message)
    {
        if (Volatile.Read(ref admission) is not { } bound || store is not ICheckedPublicationIntakeStore publications)
            throw new CheckedPublicationException(CheckedPublicationProblem.HostUnavailable);
        var result = bound.Host.AcceptPublication(publications, id, input, message);
        return result switch
        {
            { Kind: PublicationAcceptKind.Created or PublicationAcceptKind.Existing, Record: { } record }
                when record.PublicationId != Guid.Empty => new PublicationReceipt(record.PublicationId),
            { Kind: PublicationAcceptKind.Conflict } => throw new CheckedPublicationException(CheckedPublicationProblem.Conflict),
            _ => throw new CheckedPublicationException(CheckedPublicationProblem.StoreUnavailable)
        };
    }

    private protected InvocationReceipt Accept<TMessage, TResult>(string id, TargetedIntakeRoute<TMessage, TResult> requested,
        TMessage message, TargetedParentFence? parent = null)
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
            var select = bound.Selectors.GetValueOrDefault(requested.LocalKey) as Func<TargetedIntakeRoute<TMessage, TResult>, TMessage, string?>;
            invocation = store.Accept(request, () => select?.Invoke(requested, message), parent);
        })) throw new TargetedIntakeException(TargetedIntakeProblem.HostUnavailable, requested.TargetId);
        return new InvocationReceipt(invocation);
    }

    public Task<InvocationReceipt> Dispatch<T, R>(ActorRoute<T, R> route, T message) =>
        Task.FromException<InvocationReceipt>(new TargetedIntakeException(TargetedIntakeProblem.MissingContext));

    public Task<R> Invoke<T, R>(ActorRoute<T, R> route, T message) => Unsupported<R>();
    public Task<PublicationReceipt> Publish<T>(MessageContract<T> contract, T message) => Unsupported<PublicationReceipt>();

    private static Task<T> Unsupported<T>() =>
        Task.FromException<T>(new TargetedIntakeException(TargetedIntakeProblem.UnsupportedOperation));

    private sealed class Submission<TMessage, TResult>(CheckedTargetedDispatcher owner, string id,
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

    private sealed class PublicationSubmission<TMessage>(CheckedTargetedDispatcher owner, string id,
        MessageContract<TMessage> expected, TargetedJsonContract<TMessage> input) : IActorDispatcher
    {
        public Task<InvocationReceipt> Dispatch<T, R>(ActorRoute<T, R> route, T message) => Unsupported<InvocationReceipt>();
        public Task<R> Invoke<T, R>(ActorRoute<T, R> route, T message) => Unsupported<R>();

        public Task<PublicationReceipt> Publish<T>(MessageContract<T> contract, T message)
        {
            if ((object?)contract is not MessageContract<TMessage> typed || typed.Key != expected.Key)
                return Task.FromException<PublicationReceipt>(new CheckedPublicationException(CheckedPublicationProblem.IncompatibleContract));

            try { return Task.FromResult(owner.AcceptPublication(id, input, (TMessage)(object?)message!)); }
            catch (CheckedPublicationException failure) { return Task.FromException<PublicationReceipt>(failure); }
            catch (PublicationStoreUncertainException)
            {
                return Task.FromException<PublicationReceipt>(new CheckedPublicationException(CheckedPublicationProblem.AcknowledgementUnknown));
            }
            catch (Exception)
            {
                return Task.FromException<PublicationReceipt>(new CheckedPublicationException(CheckedPublicationProblem.StoreUnavailable));
            }
        }
    }
}

internal sealed class CheckedTargetedDispatcher<TMessage, TResult> : CheckedTargetedDispatcher
{
    internal CheckedTargetedDispatcher(string applicationId, TargetedIntakeRoute<TMessage, TResult> current, ITargetedIntakeStore store)
        : this(applicationId, current, store, FrozenDictionary<Type, string>.Empty) { }

    internal CheckedTargetedDispatcher(string applicationId, TargetedIntakeRoute<TMessage, TResult> current,
        ITargetedIntakeStore store, IReadOnlyDictionary<Type, string> specializationIds)
        : base(applicationId, store, [new CheckedTargetedRoute<TMessage, TResult>(
            current ?? throw new ArgumentNullException(nameof(current)),
            specializationIds ?? throw new ArgumentNullException(nameof(specializationIds)))]) { }

    internal IActorDispatcher ForSubmission(string id, TargetedIntakeRoute<TMessage, TResult> requested) =>
        ForRouteSubmission(id, requested);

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
}
