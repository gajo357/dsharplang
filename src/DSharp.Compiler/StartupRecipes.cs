using System.Text;

namespace DSharp.Compiler;

public sealed record StartupSource(string Path, SourceSpan Span);

public sealed record BoundStartupSpecialization(BoundActorDeclaration Actor, StartupSource RegistrationSource,
    StartupSource PredicateSource)
{
    internal string PredicateImplementation { get; init; } = "";
}

public sealed record BoundStartupSubscription(string Id, string Message, string Target,
    StartupSource DeclarationSource, StartupSource MessageSource, StartupSource IdSource);

public sealed record BoundStartupRecipe(string Module, string Entry, BoundActorDeclaration Actor,
    string ResourceInterface, StartupSource EntrySource, StartupSource BindingSource, StartupSource RegistrationSource)
{
    public IReadOnlyList<BoundStartupSpecialization> Specializations { get; internal init; } =
        Array.Empty<BoundStartupSpecialization>();
    public IReadOnlyList<BoundStartupSubscription> Subscriptions { get; internal init; } =
        Array.Empty<BoundStartupSubscription>();
    internal string EntryIdentity { get; init; } = "";
    internal string InterfaceIdentity { get; init; } = "";
}

internal sealed record StartupSpecializationSyntax(Token Registration, Token Actor);

internal sealed record StartupSubscriptionSyntax(Token Declaration, Token Message, Token Id);

internal sealed record StartupTargetSyntax(Token Registration, Token Actor,
    IReadOnlyList<StartupSpecializationSyntax> Specializations, IReadOnlyList<StartupSubscriptionSyntax> Subscriptions);

internal sealed record StartupFunctionSyntax(string Module, Token Name, string EntryIdentity,
    Token ProviderInterface, Token Binding, IReadOnlyList<StartupTargetSyntax> Targets);

internal static class StartupRecipes
{
    private static SourceError Error(Token location, string message, string path = "<source>") =>
        new(new Diagnostic("DS2049", location.OriginPath ?? path, location.Span, message));

    // The startup operations are recognized only after the nominal receiver
    // and provider types have resolved. This function never becomes a D# value.
    public static StartupFunctionSyntax Resolve(FunctionSyntax function, Token sourceName, string module,
        string applicationConfig, string resourceProvider)
    {
        if (function.IsAsync || function.TypeParameters.Count != 0 || function.InferReturnType ||
            function.ReturnType.Text != "Unit" || function.Parameters.Count == 0 ||
            function.Parameters[0].Type.Text != applicationConfig || function.Body is null)
            throw Error(sourceName, "A startup entry must be a synchronous, non-generic Unit function with ApplicationConfig as its first parameter.");

        if (function.Parameters.Count != 2 ||
            !GenericTypes.TryParse(function.Parameters[1].Type.Text, out var provider) ||
            provider.Name != resourceProvider || provider.IsNullable || provider.Arguments.Count != 1)
            throw Error(sourceName, "This startup entry requires one ResourceProvider<T> parameter after ApplicationConfig.");

        var config = function.Parameters[0].Name;
        var providerParameter = function.Parameters[1];
        if (config.Text == providerParameter.Name.Text)
            throw Error(providerParameter.Name, "Startup parameters must have distinct names.");

        Token? binding = null;
        var targets = new List<StartupTargetSyntax>();
        var registered = new HashSet<string>(StringComparer.Ordinal);
        foreach (var statement in function.Body.Statements)
        {
            var subscriptions = new List<StartupSubscriptionSyntax>();
            var reversed = new List<StartupSpecializationSyntax>();
            var callRoot = (statement as ExpressionStatementSyntax)?.Expression;
            while (callRoot is MemberCallSyntax { Member.Text: "SubscribeTo", Receiver: MemberCallSyntax } subscription)
            {
                if (subscription.TypeArguments.Count != 1 || subscription.Arguments.Count != 1)
                    throw Error(subscription.Member, "SubscribeTo requires one explicit message type and one subscription ID.");
                if (subscription.Arguments[0] is not ValueSyntax { Value: var id } ||
                    id.Text.Length < 2 || id.Text[0] != '"' || id.Text[^1] != '"')
                    throw Error(subscription.Arguments[0].Token, "A subscription ID must be an ordinary string literal.");
                subscriptions.Add(new(subscription.Member, subscription.TypeArguments[0], id));
                callRoot = subscription.Receiver;
            }
            while (callRoot is MemberCallSyntax { Member.Text: "SpecializeWith" } candidate)
            {
                RequireActorArgument(candidate);
                reversed.Add(new(candidate.Member, candidate.TypeArguments[0]));
                callRoot = candidate.Receiver;
            }
            if (reversed.Count != 0 && callRoot is MemberCallSyntax { Member.Text: "SubscribeTo" } misplaced)
                throw Error(misplaced.Member, "SubscribeTo must follow all SpecializeWith clauses.");
            if (callRoot is not MemberCallSyntax { Receiver: ValueSyntax receiver } call ||
                receiver.Value.Text != config.Text ||
                (reversed.Count != 0 || subscriptions.Count != 0) && call.Member.Text != "Register")
            {
                var location = statement switch
                {
                    ExpressionStatementSyntax expression => expression.Expression.Token,
                    LetStatementSyntax let => let.Binding.Name,
                    TupleLetStatementSyntax tuple => tuple.Pattern.Token,
                    ReturnStatementSyntax returned => returned.Keyword,
                    _ => sourceName
                };
                throw Error(location, "Use startup capabilities only in top-level Bind and Register statements.");
            }

            switch (call.Member.Text)
            {
                case "Bind":
                    if (call.TypeArguments.Count != 0 || call.Arguments.Count != 1 ||
                        call.Arguments[0] is not ValueSyntax argument || argument.Value.Text != providerParameter.Name.Text)
                        throw Error(call.Member, "Bind requires the startup ResourceProvider<T> parameter directly.");
                    if (binding is not null)
                        throw Error(call.Member, "Duplicate startup resource binding for this interface.");
                    binding = call.Member;
                    break;
                case "Register":
                    RequireActorArgument(call);
                    if (!registered.Add(call.TypeArguments[0].Text))
                        throw Error(call.Member, "Duplicate startup registration for this actor.");
                    reversed.Reverse();
                    subscriptions.Reverse();
                    targets.Add(new(call.Member, call.TypeArguments[0], reversed, subscriptions));
                    break;
                default:
                    throw Error(call.Member, "This startup entry supports only Bind and Register on ApplicationConfig.");
            }
        }

        if (function.Body.Result is not UnitSyntax)
            throw Error(function.Body.Result.Token, "The startup entry must finish with Unit. Use Bind and Register as statements.");
        if (targets.Count == 0)
            throw Error(sourceName, "The startup entry requires at least one default actor registration.");
        if (binding is null)
            throw Error(targets[0].Registration, "Missing startup resource binding for the actor dependency.");

        return new(module, sourceName, function.Name.Text,
            providerParameter.Type with { Text = provider.Arguments[0].ToString() }, binding, targets);
    }

    private static void RequireActorArgument(MemberCallSyntax call)
    {
        if (call.TypeArguments.Count != 1 || call.Arguments.Count != 0)
            throw Error(call.Member, $"{call.Member.Text} requires one explicit actor type and no value arguments.");
    }

    public static IReadOnlyList<BoundStartupRecipe> Bind(StartupFunctionSyntax startup, ModuleSyntax module,
        IReadOnlyList<BoundActorDeclaration> actors, Func<string, string> displayType,
        Func<BoundActorDeclaration, BoundFunction> createPredicateBody, Func<string, bool> isTriggerMessage, string path)
    {
        var actorIndexes = module.Actors.Select((actor, index) => (actor.Name.Text, Index: index))
            .ToDictionary(item => item.Text, item => item.Index, StringComparer.Ordinal);
        var resourceInterface = startup.ProviderInterface.Text;
        if (!module.Interfaces.Any(contract => contract.Name.Text == resourceInterface))
            throw Error(startup.ProviderInterface, "ResourceProvider<T> requires a declared interface type.", path);

        var recipes = new List<BoundStartupRecipe>();
        var subscriptionIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var target in startup.Targets)
            recipes.Add(BindTarget(startup, target, module, actors, actorIndexes, displayType, createPredicateBody,
                isTriggerMessage, subscriptionIds, path));
        return recipes.AsReadOnly();
    }

    private static BoundStartupRecipe BindTarget(StartupFunctionSyntax startup, StartupTargetSyntax target,
        ModuleSyntax module, IReadOnlyList<BoundActorDeclaration> actors, IReadOnlyDictionary<string, int> actorIndexes,
        Func<string, string> displayType, Func<BoundActorDeclaration, BoundFunction> createPredicateBody,
        Func<string, bool> isTriggerMessage, HashSet<string> subscriptionIds, string path)
    {
        if (!actorIndexes.TryGetValue(target.Actor.Text, out var actorIndex))
            throw Error(target.Actor, "Register requires a declared actor type.", path);

        var actor = module.Actors[actorIndex];
        if (actor.Dependencies.Count != 1)
            throw Error(target.Actor, "This startup entry requires an actor with one interface dependency.", path);
        var resourceInterface = startup.ProviderInterface.Text;
        var required = actor.Dependencies[0].Type.Text;
        if (required != resourceInterface)
            throw Error(startup.Binding, $"The actor requires a resource binding for '{displayType(required)}'; the startup provider binds '{displayType(resourceInterface)}'.", path);

        StartupSource Location(Token token) => new(token.OriginPath ?? path, token.Span);
        var defaultHandle = actor.Methods.Single(method => method.Name.Text == "Handle");
        var checkedSpecializations = new List<BoundStartupSpecialization>();
        var seen = new HashSet<int> { actorIndex };
        foreach (var item in target.Specializations)
        {
            if (!actorIndexes.TryGetValue(item.Actor.Text, out var index))
                throw Error(item.Actor, "SpecializeWith requires a declared actor type.", path);
            if (!seen.Add(index))
                throw Error(item.Actor, index == actorIndex ? "The default actor cannot specialize itself."
                    : "Duplicate specialization for this actor.", path);

            var candidate = module.Actors[index];
            var handle = candidate.Methods.Single(method => method.Name.Text == "Handle");
            var message = defaultHandle.Parameters[0].Type.Text;
            if (handle.Parameters[0].Type.Text != message || handle.ReturnType.Text != defaultHandle.ReturnType.Text)
                throw Error(item.Actor, "The specialization requires the default actor's exact Handle input and result types.", path);
            if (candidate.Dependencies.Any(dependency => dependency.Type.Text != resourceInterface))
                throw Error(item.Actor, "The specialization requires a resource binding for each of its declared interfaces.", path);

            var predicate = candidate.Methods.SingleOrDefault(method => method.Name.Text == "canHandle");
            if (predicate is not { IsAsync: false, Parameters: [var parameter], ReturnType.Text: "bool" } ||
                parameter.Type.Text != message)
                throw Error(predicate?.Name ?? item.Actor, "In top-level Bind and Register statements, a specialization requires a synchronous canHandle with the exact Handle input and bool result.", path);

            var implementation = createPredicateBody(actors[index]);
            if (implementation.RequiresDispatcher || implementation.Body is not null || implementation.Locals.Count != 0 ||
                implementation.Expression is not { } body || !PurePredicate(body, parameter.Name.Text))
                throw Error(predicate.Name, "A specialization canHandle must be pure: use only immutable message fields, scalar comparisons, and Boolean expressions.", path);

            checkedSpecializations.Add(new(actors[index], Location(item.Registration), Location(predicate.Name))
                { PredicateImplementation = implementation.Name });
        }
        var checkedSubscriptions = new List<BoundStartupSubscription>();
        var expectedMessage = defaultHandle.Parameters[0].Type.Text;
        foreach (var item in target.Subscriptions)
        {
            if (!isTriggerMessage(item.Message.Text))
                throw Error(item.Message, $"A subscription requires Unit or a supported declared record or union message. Expected Handle input '{displayType(expectedMessage)}'.", path);
            if (item.Message.Text != expectedMessage)
                throw Error(item.Message, $"The subscription message must match Handle input '{displayType(expectedMessage)}' exactly.", path);
            var id = Binder.DecodeText(item.Id, item.Id.OriginPath ?? path);
            if (!IsValidSubscriptionId(id))
                throw Error(item.Id, "A subscription ID must be well-formed UTF-16, contain a non-whitespace character, and contain no NUL.", path);
            if (!subscriptionIds.Add(id))
                throw Error(item.Id, "Duplicate subscription ID in this startup entry.", path);
            checkedSubscriptions.Add(new(id, displayType(expectedMessage), actors[actorIndex].Name,
                Location(item.Declaration), Location(item.Message), Location(item.Id)));
        }
        return new(startup.Module, startup.Name.Text, actors[actorIndex], displayType(resourceInterface),
            Location(startup.Name), Location(startup.Binding), Location(target.Registration))
        {
            Specializations = checkedSpecializations.AsReadOnly(),
            Subscriptions = checkedSubscriptions.AsReadOnly(),
            EntryIdentity = startup.EntryIdentity,
            InterfaceIdentity = resourceInterface
        };
    }

    private static bool IsValidSubscriptionId(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Contains('\0')) return false;
        var remaining = id.AsSpan();
        while (!remaining.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(remaining, out _, out var consumed) != System.Buffers.OperationStatus.Done)
                return false;
            remaining = remaining[consumed..];
        }
        return true;
    }

    private static bool PurePredicate(BoundExpression expression, string message) => expression switch
    {
        BoundBool or BoundInt or BoundInteger or BoundDecimal or BoundFloat32 or BoundFloat64 or BoundText => true,
        BoundReference or BoundFieldAccess => ReadsMessage(expression, message),
        BoundUnary { Operator: "!" } unary => PurePredicate(unary.Operand, message),
        BoundUnary { Operator: "-", Operand: BoundInt or BoundInteger or BoundDecimal or BoundFloat32 or BoundFloat64 } => true,
        BoundBinary { Operator: "&&" or "||" } binary =>
            PurePredicate(binary.Left, message) && PurePredicate(binary.Right, message),
        BoundBinary { Operator: "==" or "!=" or "<" or "<=" or ">" or ">=", OperandType:
            "bool" or "string" or "char" or "int" or "long" or "byte" or "sbyte" or "short" or
            "ushort" or "uint" or "ulong" or "float32" or "float" or "decimal" } comparison =>
            PurePredicate(comparison.Left, message) && PurePredicate(comparison.Right, message),
        _ => false
    };

    private static bool ReadsMessage(BoundExpression expression, string message) => expression switch
    {
        BoundReference value => value.Name == message,
        BoundFieldAccess field => ReadsMessage(field.Receiver, message),
        _ => false
    };

    public static void EmitHostingTypes(StringBuilder output, string name)
    {
        output.Append($$"""
            public static class {{name}}
            {
                public readonly record struct Source(string Path, int Start, int Length, int Line, int Column);

                public abstract class ResourceProvider<TResource> { }

                public sealed record SpecializationRecipe(string Actor, global::System.Type ActorType,
                    global::System.Collections.Generic.IReadOnlyList<global::System.Type> ResourceTypes,
                    Source Registration, Source Handle, Source Predicate)
                {
                    internal global::System.Delegate CanHandle { get; init; }
                    internal bool RequiresDispatcher { get; init; }
                    internal global::System.Delegate CreateActor { get; init; }
                    internal global::System.Delegate InvokeHandle { get; init; }
                }

                public sealed record SubscriptionRecipe<TMessage>(string Id, string Message, string Target,
                    Source Declaration, Source MessageSource, Source IdSource)
                {
                    public global::System.Type MessageType => typeof(TMessage);
                }

                public sealed record StartupRecipe<TResource, TMessage, TResult>(string Target, string ResourceInterface,
                    string Message, string Result, global::System.Type ActorType,
                    Source Entry, Source Binding, Source Registration, Source Handle)
                {
                    public global::System.Type ResourceType => typeof(TResource);
                    public global::System.Type MessageType => typeof(TMessage);
                    public global::System.Type ResultType => typeof(TResult);
                    public global::System.Collections.Generic.IReadOnlyList<SpecializationRecipe> Specializations { get; internal init; }
                        = global::System.Array.Empty<SpecializationRecipe>();
                    public global::System.Collections.Generic.IReadOnlyList<SubscriptionRecipe<TMessage>> Subscriptions { get; internal init; }
                        = global::System.Array.Empty<SubscriptionRecipe<TMessage>>();
                    internal bool RequiresDispatcher { get; init; }
                    internal global::System.Func<TResource, object, object> CreateActor { get; init; }
                    internal global::System.Func<object, TMessage, global::System.Threading.Tasks.Task<TResult>> InvokeHandle { get; init; }
                }

                public sealed record Declaration<TResource, TMessage, TResult>(
                    StartupRecipe<TResource, TMessage, TResult> Recipe, ResourceProvider<TResource> Provider);

                public sealed class ApplicationConfig
                {
                    private global::System.Collections.Generic.Dictionary<string, object> declarations;

                    public Declaration<TResource, TMessage, TResult> GetDeclaration<TResource, TMessage, TResult>()
                    {
                        var current = global::System.Threading.Volatile.Read(ref declarations);
                        return (current?.Count == 1 ? global::System.Linq.Enumerable.Single(current.Values) : null)
                            as Declaration<TResource, TMessage, TResult>
                            ?? throw new global::System.InvalidOperationException("No startup declaration matches the requested types.");
                    }

                    public Declaration<TResource, TMessage, TResult> GetDeclaration<TResource, TMessage, TResult>(string target)
                    {
                        global::System.ArgumentNullException.ThrowIfNull(target);
                        var current = global::System.Threading.Volatile.Read(ref declarations);
                        return current is not null && current.TryGetValue(target, out var value) &&
                            value is Declaration<TResource, TMessage, TResult> declaration
                            ? declaration : throw new global::System.InvalidOperationException("No startup declaration matches the requested target and types.");
                    }

                    internal void Declare(global::System.Collections.Generic.Dictionary<string, object> recipes)
                    {
                        if (global::System.Threading.Interlocked.CompareExchange(ref declarations, recipes, null) is not null)
                            throw new global::System.InvalidOperationException("This startup receiver has already been configured.");
                    }
                }
            }

            """);
    }
}
