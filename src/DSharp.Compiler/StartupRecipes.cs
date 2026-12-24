using System.Text;

namespace DSharp.Compiler;

public sealed record StartupSource(string Path, SourceSpan Span);

public sealed record BoundStartupRecipe(string Module, string Entry, BoundActorDeclaration Actor,
    string ResourceInterface, StartupSource EntrySource, StartupSource BindingSource, StartupSource RegistrationSource)
{
    internal string EntryIdentity { get; init; } = "";
    internal string InterfaceIdentity { get; init; } = "";
}

internal sealed record StartupFunctionSyntax(string Module, Token Name, string EntryIdentity,
    Token ProviderInterface, Token Binding, Token Registration, Token Actor);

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
        MemberCallSyntax? registration = null;
        foreach (var statement in function.Body.Statements)
        {
            if (statement is not ExpressionStatementSyntax { Expression: MemberCallSyntax { Receiver: ValueSyntax receiver } call } ||
                receiver.Value.Text != config.Text)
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
                    if (call.TypeArguments.Count != 1 || call.Arguments.Count != 0)
                        throw Error(call.Member, "Register requires one explicit actor type and no value arguments.");
                    if (registration is not null)
                        throw Error(call.Member, registration.TypeArguments[0].Text == call.TypeArguments[0].Text
                            ? "Duplicate startup registration for this actor."
                            : "This startup entry supports one default actor registration.");
                    registration = call;
                    break;
                default:
                    throw Error(call.Member, "This startup entry supports only Bind and Register on ApplicationConfig.");
            }
        }

        if (function.Body.Result is not UnitSyntax)
            throw Error(function.Body.Result.Token, "The startup entry must finish with Unit. Use Bind and Register as statements.");
        if (registration is null)
            throw Error(sourceName, "The startup entry requires one default actor registration.");
        if (binding is null)
            throw Error(registration.Member, "Missing startup resource binding for the actor dependency.");

        return new(module, sourceName, function.Name.Text,
            providerParameter.Type with { Text = provider.Arguments[0].ToString() }, binding, registration.Member, registration.TypeArguments[0]);
    }

    public static BoundStartupRecipe Bind(StartupFunctionSyntax startup, ModuleSyntax module,
        IReadOnlyList<BoundActorDeclaration> actors, Func<string, string> displayType, string path)
    {
        var actorIndex = -1;
        for (var index = 0; index < module.Actors.Count; index++)
            if (module.Actors[index].Name.Text == startup.Actor.Text) { actorIndex = index; break; }
        if (actorIndex < 0)
            throw Error(startup.Actor, "Register requires a declared actor type.", path);

        var actor = module.Actors[actorIndex];
        if (actor.Dependencies.Count != 1)
            throw Error(startup.Actor, "This startup entry requires an actor with one interface dependency.", path);
        var resourceInterface = startup.ProviderInterface.Text;
        if (!module.Interfaces.Any(contract => contract.Name.Text == resourceInterface))
            throw Error(startup.ProviderInterface, "ResourceProvider<T> requires a declared interface type.", path);
        var required = actor.Dependencies[0].Type.Text;
        if (required != resourceInterface)
            throw Error(startup.Binding, $"The actor requires a resource binding for '{displayType(required)}'; the startup provider binds '{displayType(resourceInterface)}'.", path);

        StartupSource Location(Token token) => new(token.OriginPath ?? path, token.Span);
        return new(startup.Module, startup.Name.Text, actors[actorIndex], displayType(resourceInterface),
            Location(startup.Name), Location(startup.Binding), Location(startup.Registration))
        {
            EntryIdentity = startup.EntryIdentity,
            InterfaceIdentity = resourceInterface
        };
    }

    public static void EmitHostingTypes(StringBuilder output, string name)
    {
        output.Append($$"""
            public static class {{name}}
            {
                public readonly record struct Source(string Path, int Start, int Length, int Line, int Column);

                public abstract class ResourceProvider<TResource> { }

                public sealed record StartupRecipe<TResource, TMessage, TResult>(string Target, string ResourceInterface,
                    string Message, string Result, global::System.Type ActorType,
                    Source Entry, Source Binding, Source Registration, Source Handle)
                {
                    public global::System.Type ResourceType => typeof(TResource);
                    public global::System.Type MessageType => typeof(TMessage);
                    public global::System.Type ResultType => typeof(TResult);
                    internal bool RequiresDispatcher { get; init; }
                    internal global::System.Func<TResource, object, object> CreateActor { get; init; }
                    internal global::System.Func<object, TMessage, global::System.Threading.Tasks.Task<TResult>> InvokeHandle { get; init; }
                }

                public sealed record Declaration<TResource, TMessage, TResult>(
                    StartupRecipe<TResource, TMessage, TResult> Recipe, ResourceProvider<TResource> Provider);

                public sealed class ApplicationConfig
                {
                    private object declaration;

                    public Declaration<TResource, TMessage, TResult> GetDeclaration<TResource, TMessage, TResult>() =>
                        global::System.Threading.Volatile.Read(ref declaration) as Declaration<TResource, TMessage, TResult>
                            ?? throw new global::System.InvalidOperationException("No startup declaration matches the requested types.");

                    internal void Declare<TResource, TMessage, TResult>(StartupRecipe<TResource, TMessage, TResult> recipe,
                        ResourceProvider<TResource> provider)
                    {
                        global::System.ArgumentNullException.ThrowIfNull(provider);
                        var value = new Declaration<TResource, TMessage, TResult>(recipe, provider);
                        if (global::System.Threading.Interlocked.CompareExchange(ref declaration, value, null) is not null)
                            throw new global::System.InvalidOperationException("This startup receiver has already been configured.");
                    }
                }
            }

            """);
    }
}
