namespace DSharp.Compiler;

// Resolve each file in its own import/lexical context before passing a single
// collision-free program to the existing binder. Names are collected first so
// forward and cross-file references do not depend on input order.
internal static class MultiFileResolver
{
    private sealed record Symbol(string Module, string Name, string Internal, string Kind, Token Location, string? Union = null);

    public static ModuleResolution Resolve(IReadOnlyList<ModuleSyntax> files)
    {
        if (files.Count == 0) throw new ArgumentException("At least one source file is required.", nameof(files));
        var modules = files.Select(f => f.Name.Text).ToHashSet(StringComparer.Ordinal);
        var symbols = new List<Symbol>();
        var serial = 0;
        var occupied = new HashSet<string>(StringComparer.Ordinal);
        void CollectNames(object? node)
        {
            if (node is null || node is string) return;
            if (node is Token token)
            {
                occupied.Add(token.Text);
                // Type tokens may contain several identifiers, for example
                // `Envelope<__dsharp_module_symbol_0<int>>`. Reserve each
                // constituent as well as the whole token: otherwise a fresh
                // internal symbol could make an unresolved source name refer
                // to a declaration from an unimported module.
                if (GenericTypes.TryParse(token.Text, out var shape))
                {
                    void ReserveTypeNames(TypeShape item)
                    {
                        occupied.Add(item.Name);
                        foreach (var argument in item.Arguments) ReserveTypeNames(argument);
                    }
                    ReserveTypeNames(shape);
                }
                return;
            }
            if (node is System.Collections.IEnumerable list)
            {
                foreach (var item in list) CollectNames(item);
                return;
            }
            var type = node.GetType();
            if (!type.Name.EndsWith("Syntax", StringComparison.Ordinal)) return;
            foreach (var property in type.GetProperties())
                if (property.GetIndexParameters().Length == 0) CollectNames(property.GetValue(node));
        }
        foreach (var file in files) CollectNames(file);
        string Fresh()
        {
            string name;
            do name = "__dsharp_module_symbol_" + serial++.ToString(System.Globalization.CultureInfo.InvariantCulture);
            while (!occupied.Add(name));
            return name;
        }
        string Path(Token token) => token.OriginPath ?? "<source>";
        void Fail(Token token, string code, string message) => throw new SourceError(new(code, Path(token), token.Span, message));
        void Add(string module, string name, string kind, Token location, string? union = null, string? nameOverride = null)
        {
            if (kind == "actor" && name == "Unit")
                Fail(location, "DS2042", "Unit is reserved and cannot name an actor.");
            static bool IsType(string symbolKind) => symbolKind is "record" or "union" or "interface" or "provider" or "resource" or "actor";
            static bool IsValue(string symbolKind) => symbolKind is "function" or "record" or "provider" or "resource";
            var same = symbols.FirstOrDefault(s => s.Module == module && s.Name == name &&
                ((kind == "case" && s.Kind == "case" && s.Union == union) ||
                 (kind != "case" && s.Kind != "case" &&
                    (kind == s.Kind || IsType(kind) && IsType(s.Kind) || IsValue(kind) && IsValue(s.Kind) ||
                     kind == "actor" && s.Kind == "function" || kind == "function" && s.Kind == "actor"))));
            if (same is not null)
                Fail(location, "DS2001", $"Duplicate declaration '{module}.{name}'; first declared at {Path(same.Location)}({same.Location.Span.Line},{same.Location.Span.Column}).");
            symbols.Add(new(module, name, nameOverride ?? Fresh(), kind, location, union));
        }
        // Stable identities across file order, important for deterministic output.
        foreach (var file in files.OrderBy(f => f.Name.Text, StringComparer.Ordinal).ThenBy(f => Path(f.Name), StringComparer.Ordinal))
        {
            foreach (var function in file.Functions) Add(file.Name.Text, function.Name.Text, "function", function.Name);
            foreach (var record in file.Records) Add(file.Name.Text, record.Name.Text, "record", record.Name);
            foreach (var union in file.Unions) Add(file.Name.Text, union.Name.Text, "union", union.Name);
            foreach (var contract in file.Interfaces) Add(file.Name.Text, contract.Name.Text, "interface", contract.Name);
            foreach (var provider in file.Implementations) Add(file.Name.Text, provider.Name.Text, "provider", provider.Name);
            foreach (var resource in file.Resources) Add(file.Name.Text, resource.Name.Text, "resource", resource.Name);
            foreach (var actor in file.Actors) Add(file.Name.Text, actor.Name.Text, "actor", actor.Name);
        }
        foreach (var file in files.OrderBy(f => f.Name.Text, StringComparer.Ordinal).ThenBy(f => Path(f.Name), StringComparer.Ordinal))
            foreach (var union in file.Unions)
            {
                var declared = symbols.Single(s => s.Module == file.Name.Text && s.Kind == "union" && s.Name == union.Name.Text);
                foreach (var item in union.Cases) Add(file.Name.Text, item.Name.Text, "case", item.Name, declared.Internal);
            }
        // Standard Numeric is a real explicit import, not a global implicit
        // qualifier. A source module of that name keeps ordinary precedence.
        string? numericByteSymbol = null;
        string? numericFloatSymbol = null;
        string? numericFloat32Symbol = null;
        string? numericDecimalSymbol = null;
        if (!modules.Contains("Numeric") && files.Any(file => file.Imports.Any(import => import.Text == "Numeric")))
        {
            modules.Add("Numeric");
            var numericLocation = new Token("toByte", new SourceSpan(0, 0, 1, 1)) { OriginPath = "<standard:Numeric>" };
            Add("Numeric", "toByte", "function", numericLocation);
            numericByteSymbol = symbols.Single(symbol => symbol.Module == "Numeric" && symbol.Name == "toByte").Internal;
            Add("Numeric", "toFloat", "function", numericLocation with { Text = "toFloat" });
            numericFloatSymbol = symbols.Single(symbol => symbol.Module == "Numeric" && symbol.Name == "toFloat").Internal;
            Add("Numeric", "toFloat32", "function", numericLocation with { Text = "toFloat32" });
            numericFloat32Symbol = symbols.Single(symbol => symbol.Module == "Numeric" && symbol.Name == "toFloat32").Internal;
            Add("Numeric", "toDecimal", "function", numericLocation with { Text = "toDecimal" });
            numericDecimalSymbol = symbols.Single(symbol => symbol.Module == "Numeric" && symbol.Name == "toDecimal").Internal;
        }
        // Extension methods are not ordinary module symbols and do not
        // participate in unqualified function lookup. Give each declaration a
        // stable private identity so same-name extensions can coexist and be
        // selected by the binder using exact applicability.
        var extensionSymbols = new List<(string Module, ExtensionMethodSyntax Method, string Internal)>();
        foreach (var file in files.OrderBy(f => f.Name.Text, StringComparer.Ordinal).ThenBy(f => Path(f.Name), StringComparer.Ordinal))
            foreach (var extension in file.Extensions)
                foreach (var method in extension.Methods)
                    extensionSymbols.Add((file.Name.Text, method, Fresh()));
        var exports = symbols.Where(s => s.Kind == "function" && s.Internal != numericByteSymbol && s.Internal != numericFloatSymbol && s.Internal != numericFloat32Symbol && s.Internal != numericDecimalSymbol).Select(s => new ModuleExport(s.Module, s.Name, s.Internal)).ToArray();
        const string hostingModule = "DSharp.Hosting";
        var hostingAvailable = !modules.Contains(hostingModule) && files.Any(file => file.Imports.Any(import => import.Text == hostingModule));
        if (hostingAvailable) modules.Add(hostingModule);
        var applicationConfig = hostingAvailable ? Fresh() : null;
        var resourceProvider = hostingAvailable ? Fresh() : null;
        StartupFunctionSyntax? startup = null;
        var functions = new List<FunctionSyntax>();
        var records = new List<RecordDeclarationSyntax>();
        var unions = new List<UnionDeclarationSyntax>();
        var interfaces = new List<InterfaceDeclarationSyntax>();
        var implementations = new List<ProviderTypeSyntax>();
        var resources = new List<ResourceDeclarationSyntax>();
        var actors = new List<ActorDeclarationSyntax>();
        var extensions = new List<ExtensionDeclarationSyntax>();
        foreach (var file in files)
        {
            var current = file.Name.Text;
            var imports = file.Imports.Select(i => i.Text).Distinct(StringComparer.Ordinal).ToArray();
            foreach (var import in file.Imports)
                if (!modules.Contains(import.Text)) Fail(import, "DS2030", $"Unknown imported module '{import.Text}'.");
            bool Visible(string module) => module == current || imports.Contains(module, StringComparer.Ordinal);
            IReadOnlyList<string> VisibleExtensions(string methodName) => extensionSymbols
                .Where(symbol => Visible(symbol.Module) && symbol.Method.Name.Text == methodName)
                .Select(symbol => symbol.Internal).Distinct(StringComparer.Ordinal).ToArray();
            Symbol? Select(Token location, IEnumerable<Symbol> choices)
            {
                var candidates = choices.Distinct().ToArray();
                if (candidates.Length > 1)
                    Fail(location, "DS2031", $"Ambiguous name '{location.Text}': " + string.Join(", ", candidates.OrderBy(s => s.Module, StringComparer.Ordinal).ThenBy(s => s.Union, StringComparer.Ordinal).Select(s => $"{s.Module}.{s.Name} at {Path(s.Location)}({s.Location.Span.Line},{s.Location.Span.Column})")) + ".");
                return candidates.SingleOrDefault();
            }
            Symbol? Lookup(Token location, string name, Func<Symbol, bool> filter)
            {
                var local = symbols.Where(s => s.Module == current && s.Name == name && filter(s)).ToArray();
                if (local.Length != 0) return Select(location, local);
                return Select(location, symbols.Where(s => imports.Contains(s.Module, StringComparer.Ordinal) && s.Name == name && filter(s)));
            }
            Symbol? Qualified(Token location, string module, string name, Func<Symbol, bool> filter)
            {
                if (!Visible(module)) { Fail(location, "DS2032", $"Module '{module}' is not imported in this file."); return null; }
                return Select(location, symbols.Where(s => s.Module == module && s.Name == name && filter(s)));
            }
            Token Rename(Token token, string name) => token with { Text = name };
            Token ResolveType(Token token, IReadOnlySet<string> parameters, bool startupParameter = false)
            {
                if (!GenericTypes.TryParse(token.Text, out var type)) return token;
                TypeShape Visit(TypeShape shape, bool topLevel)
                {
                    var name = shape.Name;
                    if (!shape.IsFunction && !shape.IsTuple && !parameters.Contains(name) && name is not
                        ("sbyte" or "byte" or "short" or "ushort" or "int" or "uint" or "long" or "ulong" or "decimal" or "float32" or "float" or "bool" or "char" or "string" or "Unit"))
                    {
                        var dot = name.LastIndexOf('.');
                        var found = dot < 0 ? Lookup(token, name, s => s.Kind is "record" or "union" or "interface" or "provider" or "resource" or "actor") :
                            Qualified(token, name[..dot], name[(dot + 1)..], s => s.Kind is "record" or "union" or "interface" or "provider" or "resource" or "actor");
                        if (found is not null) name = found.Internal;
                        else if (hostingAvailable && imports.Contains(hostingModule, StringComparer.Ordinal) &&
                            name is "ApplicationConfig" or "ResourceProvider" or "DSharp.Hosting.ApplicationConfig" or "DSharp.Hosting.ResourceProvider")
                        {
                            if (!startupParameter || !topLevel)
                                Fail(token, "DS2049", "Hosting capabilities are available only as direct startup parameters.");
                            name = name.EndsWith(".ApplicationConfig", StringComparison.Ordinal) || name == "ApplicationConfig"
                                ? applicationConfig! : resourceProvider!;
                        }
                    }
                    return shape with { Name = name, Arguments = shape.Arguments.Select(argument => Visit(argument, false)).ToArray() };
                }
                return token with { Text = Visit(type, true).ToString() };
            }
            Token[] Types(IReadOnlyList<Token> values, IReadOnlySet<string> typeParameters) => values.Select(t => ResolveType(t, typeParameters)).ToArray();
            Symbol? ValueName(Token location) => Lookup(location, location.Text, s => s.Kind is "function" or "record" or "case" or "provider" or "resource");
            ExpressionSyntax CaseValue(Symbol value, Token name) => new FieldAccessSyntax(new ValueSyntax(Rename(name, value.Union!)), Rename(name, value.Internal));
            ExpressionSyntax CaseCall(Symbol value, Token name, Token open, IReadOnlyList<ExpressionSyntax> args, IReadOnlyList<Token> typeArgs) =>
                new MemberCallSyntax(new ValueSyntax(Rename(name, value.Union!)), Rename(name, value.Internal), open, args) { TypeArguments = typeArgs };
            Token CaseName(Symbol union, Token name)
            {
                var item = symbols.FirstOrDefault(s => s.Kind == "case" && s.Union == union.Internal && s.Name == name.Text);
                return item is null ? name : Rename(name, item.Internal);
            }
            bool PathParts(ExpressionSyntax expression, out List<Token> parts)
            {
                parts = new List<Token>();
                var buffer = new List<Token>();
                bool Flatten(ExpressionSyntax item)
                {
                    if (item is ValueSyntax value && value.Value.Text.Length > 0 && (char.IsAsciiLetter(value.Value.Text[0]) || value.Value.Text[0] == '_')) { buffer.Add(value.Value); return true; }
                    if (item is FieldAccessSyntax access && Flatten(access.Receiver)) { buffer.Add(access.Field); return true; }
                    return false;
                }
                if (!Flatten(expression)) return false;
                parts = buffer; return true;
            }
            Symbol? ResolvePath(IReadOnlyList<Token> parts, IReadOnlySet<string> lexical, Func<Symbol, bool> filter)
            {
                if (parts.Count < 2 || lexical.Contains(parts[0].Text)) return null;
                var module = string.Join(".", parts.Take(parts.Count - 1).Select(p => p.Text));
                // Recognize only exact module prefixes; normal value/member lookup
                // takes precedence and unknown paths are left for binder diagnostics.
                if (!modules.Contains(module)) return null;
                return Qualified(parts[^1], module, parts[^1].Text, filter);
            }
            PatternSyntax Pattern(PatternSyntax pattern, HashSet<string> scope, IReadOnlySet<string> typeParameters)
            {
                if (pattern is NamePatternSyntax name)
                {
                    if (scope.Contains(name.Name.Text)) return pattern;
                    var found = ValueName(name.Name);
                    if (found?.Kind == "case") return new CasePatternSyntax(Rename(name.Name, found.Union!), Rename(name.Name, found.Internal), Array.Empty<PatternSyntax>());
                    scope.Add(name.Name.Text); return pattern;
                }
                if (pattern is CasePatternSyntax c)
                {
                    Token? qualifier = c.Qualifier;
                    var caseName = c.Name;
                    if (qualifier is null)
                    {
                        var found = ValueName(c.Name);
                        if (found?.Kind == "case") { qualifier = Rename(c.Name, found.Union!); caseName = Rename(c.Name, found.Internal); }
                    }
                    else
                    {
                        var firstPart = qualifier.Text.Split('.')[0];
                        if (scope.Contains(firstPart) || typeParameters.Contains(firstPart))
                            return c with { Arguments = c.Arguments.Select(a => Pattern(a, scope, typeParameters)).ToArray() };
                        var dot = qualifier.Text.LastIndexOf('.');
                        var found = dot < 0 ? Lookup(qualifier, qualifier.Text, s => s.Kind == "union") : Qualified(qualifier, qualifier.Text[..dot], qualifier.Text[(dot + 1)..], s => s.Kind == "union");
                        if (found is not null) { qualifier = Rename(qualifier, found.Internal); caseName = CaseName(found, c.Name); }
                    }
                    return c with { Qualifier = qualifier, Name = caseName, Arguments = c.Arguments.Select(a => Pattern(a, scope, typeParameters)).ToArray() };
                }
                return pattern;
            }
            BlockSyntax Block(BlockSyntax block, HashSet<string> outer, IReadOnlySet<string> typeParameters)
            {
                var scope = new HashSet<string>(outer, StringComparer.Ordinal);
                var statements = new List<StatementSyntax>(); var bindings = new List<LetBindingSyntax>();
                foreach (var statement in block.Statements)
                {
                    switch (statement)
                    {
                        case LetStatementSyntax let:
                            var binding = let.Binding with { Annotation = let.Binding.Annotation is null ? null : ResolveType(let.Binding.Annotation, typeParameters), Expression = Expression(let.Binding.Expression ?? new ValueSyntax(let.Binding.Initializer), scope, typeParameters) };
                            bindings.Add(binding); statements.Add(new LetStatementSyntax(binding)); scope.Add(binding.Name.Text); break;
                        case TupleLetStatementSyntax tuple:
                            statements.Add(tuple with { Annotation = tuple.Annotation is null ? null : ResolveType(tuple.Annotation, typeParameters), Value = Expression(tuple.Value, scope, typeParameters) });
                            foreach (var name in tuple.Pattern.Names) scope.Add(name.Text); break;
                        case ReturnStatementSyntax returned: statements.Add(returned with { Value = Expression(returned.Value, scope, typeParameters) }); break;
                        case ExpressionStatementSyntax expression: statements.Add(expression with { Expression = Expression(expression.Expression, scope, typeParameters) }); break;
                    }
                }
                return new BlockSyntax(bindings, Expression(block.Result, scope, typeParameters)) { Statements = statements };
            }
            ExpressionSyntax Expression(ExpressionSyntax expression, HashSet<string> scope, IReadOnlySet<string> typeParameters)
            {
                switch (expression)
                {
                    case ValueSyntax value:
                        if (scope.Contains(value.Value.Text)) return value;
                        var foundValue = ValueName(value.Value);
                        return foundValue?.Kind switch { "function" or "provider" or "resource" => new ValueSyntax(Rename(value.Value, foundValue.Internal)), "case" => CaseValue(foundValue, value.Value), _ => value };
                    case CallSyntax call:
                        var callArguments = call.Arguments.Select(a => Expression(a, scope, typeParameters)).ToArray();
                        var callTypes = Types(call.TypeArguments, typeParameters);
                        if (scope.Contains(call.Name.Text)) return call with { Arguments = callArguments, TypeArguments = callTypes };
                        var foundCall = ValueName(call.Name);
                        // A visible ordinary nominal name must retain its resolved
                        // identity before the binder considers contextual actor
                        // operations. Otherwise a renamed type named Invoke or
                        // Dispatch would silently become the built-in operation.
                        if (call.Name.Text is "Invoke" or "Dispatch" && !typeParameters.Contains(call.Name.Text))
                        {
                            var nominal = foundCall is null or { Kind: "record" }
                                ? Lookup(call.Name, call.Name.Text, s => s.Kind is "record" or "union" or "interface" or "actor") : null;
                            if (nominal is not null)
                                return call with { Name = Rename(call.Name, nominal.Internal), Arguments = callArguments, TypeArguments = callTypes };
                        }
                        // An unconstrained type parameter cannot name a provider
                        // constructor; preserve the source spelling so binding
                        // applies the same rule as single-file compilation.
                        if (foundCall?.Kind is "provider" or "resource" && typeParameters.Contains(call.Name.Text))
                            return call with { Arguments = callArguments, TypeArguments = callTypes };
                        // A visible nominal type shadows a standard builder
                        // constructor. Preserve its identity so the binder
                        // cannot mistake a user record or union for the
                        // intrinsic merely because their source names agree.
                        if ((call.Name.Text is "MutableList" or "MutableMap") && !typeParameters.Contains(call.Name.Text))
                        {
                            var builderType = foundCall?.Kind == "record" ? foundCall :
                                foundCall is null ? Lookup(call.Name, call.Name.Text, s => s.Kind is "union" or "interface" or "actor") : null;
                            if (builderType is not null)
                                return call with { Name = Rename(call.Name, builderType.Internal), Arguments = callArguments, TypeArguments = callTypes };
                        }
                        return foundCall?.Kind switch { "function" or "provider" or "resource" => call with { Name = Rename(call.Name, foundCall.Internal), Arguments = callArguments, TypeArguments = callTypes }, "case" => CaseCall(foundCall, call.Name, call.OpenParen, callArguments, callTypes), _ => call with { Arguments = callArguments, TypeArguments = callTypes } };
                    case ConditionalMemberCallSyntax conditionalMember:
                        // The receiver is a value expression, never a module or
                        // type qualifier. Apply the same file-scoped extension
                        // visibility and generic resolution as ordinary calls.
                        return conditionalMember with
                        {
                            Receiver = Expression(conditionalMember.Receiver, scope, typeParameters),
                            Arguments = conditionalMember.Arguments.Select(a => Expression(a, scope, typeParameters)).ToArray(),
                            TypeArguments = Types(conditionalMember.TypeArguments, typeParameters),
                            ExtensionCandidates = VisibleExtensions(conditionalMember.Member.Text)
                        };
                    case MemberCallSyntax member:
                        var memberArgs = member.Arguments.Select(a => Expression(a, scope, typeParameters)).ToArray();
                        var memberTypes = Types(member.TypeArguments, typeParameters);
                        // Extension lookup is file-scoped, unlike the unified
                        // binder's global declaration table. Attach only the
                        // current module and this file's direct imports.
                        member = member with { ExtensionCandidates = VisibleExtensions(member.Member.Text) };
                        if (PathParts(member.Receiver, out var prefix))
                        {
                            var path = prefix.Append(member.Member).ToArray();
                            // Module qualification selects a module function or
                            // provider constructor. A case uses its declaring
                            // union as an additional qualifier.
                            if (numericByteSymbol is not null && prefix.Count == 1 && prefix[0].Text == "Numeric" &&
                                !scope.Contains("Numeric") && typeParameters.Contains("Numeric"))
                                return member with { Arguments = memberArgs, TypeArguments = memberTypes };
                            var numericShadow = numericByteSymbol is not null && prefix.Count == 1 && prefix[0].Text == "Numeric" &&
                                !scope.Contains("Numeric") && (ValueName(prefix[0]) is not null ||
                                 Lookup(prefix[0], "Numeric", s => s.Kind is "union" or "interface" or "actor") is not null);
                            var qualified = numericShadow ? null : ResolvePath(path, scope, s => s.Kind is "function" or "provider" or "resource");
                            if (qualified?.Kind is "function" or "provider" or "resource") return new CallSyntax(Rename(member.Member, qualified.Internal), member.OpenParen, memberArgs) { TypeArguments = memberTypes };
                            if (prefix.Count >= 2 && !scope.Contains(prefix[0].Text))
                            {
                                var module = string.Join(".", prefix.Take(prefix.Count - 1).Select(p => p.Text));
                                if (modules.Contains(module))
                                {
                                    var union = Qualified(prefix[^1], module, prefix[^1].Text, s => s.Kind == "union");
                                    if (union is not null) return member with { Receiver = new ValueSyntax(Rename(prefix[^1], union.Internal)), Member = CaseName(union, member.Member), Arguments = memberArgs, TypeArguments = memberTypes };
                                }
                            }
                            if (prefix.Count == 1 && !scope.Contains(prefix[0].Text))
                            {
                                // A type parameter shadows both the standard
                                // collection qualifier and visible nominal types.
                                if ((prefix[0].Text is "Map" or "Set") && typeParameters.Contains(prefix[0].Text))
                                    return member with { Arguments = memberArgs, TypeArguments = memberTypes };
                                var union = Lookup(prefix[0], prefix[0].Text, s => s.Kind == "union");
                                if (union is not null) return member with { Receiver = new ValueSyntax(Rename(prefix[0], union.Internal)), Member = CaseName(union, member.Member), Arguments = memberArgs, TypeArguments = memberTypes };
                                // A visible source type also shadows an intrinsic
                                // factory qualifier; preserve its identity so the
                                // binder does not silently select standard Map or Set.
                                if ((prefix[0].Text is "Map" or "Set") && !typeParameters.Contains(prefix[0].Text))
                                {
                                    var visible = ValueName(prefix[0]);
                                    var nominal = visible?.Kind is "record" or "provider" or "resource" ? visible :
                                        visible is null ? Lookup(prefix[0], prefix[0].Text, s => s.Kind is "interface" or "actor") : null;
                                    if (nominal is not null) return member with { Receiver = new ValueSyntax(Rename(prefix[0], nominal.Internal)), Arguments = memberArgs, TypeArguments = memberTypes };
                                }
                            }
                        }
                        return member with { Receiver = Expression(member.Receiver, scope, typeParameters), Arguments = memberArgs, TypeArguments = memberTypes };
                    case FieldAccessSyntax field:
                        if (PathParts(field, out var fieldPath))
                        {
                            if (numericByteSymbol is not null && fieldPath.Count == 2 && fieldPath[0].Text == "Numeric" &&
                                !scope.Contains("Numeric") && typeParameters.Contains("Numeric"))
                                return field with { ExtensionCandidates = VisibleExtensions(field.Field.Text) };
                            var numericFieldShadow = numericByteSymbol is not null && fieldPath.Count == 2 && fieldPath[0].Text == "Numeric" &&
                                !scope.Contains("Numeric") && (ValueName(fieldPath[0]) is not null ||
                                 Lookup(fieldPath[0], "Numeric", s => s.Kind is "union" or "interface" or "actor") is not null);
                            var qualified = numericFieldShadow ? null : ResolvePath(fieldPath, scope, s => s.Kind is "function" or "provider" or "resource");
                            if (qualified?.Kind is "function" or "provider" or "resource") return new ValueSyntax(Rename(field.Field, qualified.Internal));
                            if (fieldPath.Count >= 3 && !scope.Contains(fieldPath[0].Text))
                            {
                                var module = string.Join(".", fieldPath.Take(fieldPath.Count - 2).Select(p => p.Text));
                                if (modules.Contains(module))
                                {
                                    var union = Qualified(fieldPath[^2], module, fieldPath[^2].Text, s => s.Kind == "union");
                                    if (union is not null) return field with { Receiver = new ValueSyntax(Rename(fieldPath[^2], union.Internal)), Field = CaseName(union, field.Field) };
                                }
                            }
                            if (field.Receiver is ValueSyntax qualifier && !scope.Contains(qualifier.Value.Text))
                            {
                                var union = Lookup(qualifier.Value, qualifier.Value.Text, s => s.Kind == "union");
                                if (union is not null) return field with { Receiver = new ValueSyntax(Rename(qualifier.Value, union.Internal)), Field = CaseName(union, field.Field) };
                            }
                        }
                        // Qualified symbols and union cases above retain their
                        // ordinary meaning. For a value receiver, keep this
                        // file's direct-import extension visibility available
                        // to contextual method-value binding.
                        return field with
                        {
                            Receiver = Expression(field.Receiver, scope, typeParameters),
                            ExtensionCandidates = VisibleExtensions(field.Field.Text)
                        };
                    case RecordConstructionSyntax record:
                        var recordType = Lookup(record.Name, record.Name.Text, s => s.Kind is "record" or "provider");
                        if (recordType?.Kind == "provider" &&
                            (scope.Contains(record.Name.Text) || typeParameters.Contains(record.Name.Text)))
                            recordType = null;
                        return record with { Name = recordType is null ? record.Name : Rename(record.Name, recordType.Internal), Fields = record.Fields.Select(f => f with { Value = Expression(f.Value, scope, typeParameters) }).ToArray() };
                    case QualifiedRecordConstructionSyntax record:
                        if (!PathParts(record.Receiver, out var recordPrefix) || scope.Contains(recordPrefix[0].Text))
                            Fail(record.Name, "DS2032", "Record construction requires a visible imported module.");
                        var recordModule = string.Join(".", recordPrefix.Select(p => p.Text));
                        var qualifiedRecord = Qualified(record.Name, recordModule, record.Name.Text, s => s.Kind is "record" or "provider");
                        if (qualifiedRecord is null) Fail(record.Name, "DS2030", "Unknown record type in imported module.");
                        return new RecordConstructionSyntax(Rename(record.Name, qualifiedRecord!.Internal), record.Fields.Select(f => f with { Value = Expression(f.Value, scope, typeParameters) }).ToArray());
                    case GroupSyntax group: return group with { Inner = Expression(group.Inner, scope, typeParameters) };
                    case InterpolationSyntax interpolation:
                        return interpolation with { Holes = interpolation.Holes.Select(hole => Expression(hole, scope, typeParameters)).ToArray() };
                    case TupleSyntax tuple: return tuple with { Elements = tuple.Elements.Select(a => Expression(a, scope, typeParameters)).ToArray() };
                    case ListSyntax list: return list with { Elements = list.Elements.Select(a => Expression(a, scope, typeParameters)).ToArray() };
                    case InvokeSyntax invocation: return invocation with { Receiver = Expression(invocation.Receiver, scope, typeParameters), Arguments = invocation.Arguments.Select(a => Expression(a, scope, typeParameters)).ToArray() };
                    case UnarySyntax unary: return unary with { Operand = Expression(unary.Operand, scope, typeParameters) };
                    case AwaitSyntax awaited: return awaited with { Operand = Expression(awaited.Operand, scope, typeParameters) };
                    case BinarySyntax binary: return binary with { Left = Expression(binary.Left, scope, typeParameters), Right = Expression(binary.Right, scope, typeParameters) };
                    case CoalesceSyntax coalesce: return coalesce with { Left = Expression(coalesce.Left, scope, typeParameters), Right = Expression(coalesce.Right, scope, typeParameters) };
                    case PipeSyntax pipe: return pipe with { Left = Expression(pipe.Left, scope, typeParameters), Right = Expression(pipe.Right, scope, typeParameters) };
                    case PropagateSyntax propagation: return propagation with { Operand = Expression(propagation.Operand, scope, typeParameters) };
                    case ConditionalFieldAccessSyntax optional: return optional with { Receiver = Expression(optional.Receiver, scope, typeParameters) };
                    case RecordUpdateSyntax update: return update with { Receiver = Expression(update.Receiver, scope, typeParameters), Fields = update.Fields.Select(f => f with { Value = Expression(f.Value, scope, typeParameters) }).ToArray() };
                    case IfSyntax conditional: return conditional with { Condition = Expression(conditional.Condition, scope, typeParameters), Then = Block(conditional.Then, scope, typeParameters), Else = Block(conditional.Else, scope, typeParameters) };
                    case UsingSyntax resourceUse:
                        // The newly scoped name exists only inside the body, not
                        // in its initializer. Declaration-style scopes are lowered
                        // to the same body representation by the parser.
                        var usingScope = new HashSet<string>(scope, StringComparer.Ordinal) { resourceUse.Name.Text };
                        return resourceUse with { Acquisition = Expression(resourceUse.Acquisition, scope, typeParameters), Body = Block(resourceUse.Body, usingScope, typeParameters) };
                    case ForSyntax loop:
                        var loopScope = new HashSet<string>(scope, StringComparer.Ordinal) { loop.Name.Text };
                        return loop with { Source = Expression(loop.Source, scope, typeParameters), Body = Block(loop.Body, loopScope, typeParameters) };
                    case LambdaSyntax lambda:
                        var lambdaScope = new HashSet<string>(scope, StringComparer.Ordinal);
                        foreach (var p in lambda.Parameters) lambdaScope.Add(p.Name.Text);
                        return lambda with { Parameters = lambda.Parameters.Select(p => p with { Type = p.Type is null ? null : ResolveType(p.Type, typeParameters) }).ToArray(), Body = Block(lambda.Body, lambdaScope, typeParameters) };
                    case MatchSyntax match:
                        return match with { Scrutinee = Expression(match.Scrutinee, scope, typeParameters), Arms = match.Arms.Select(arm => { var inner = new HashSet<string>(scope, StringComparer.Ordinal); var pattern = Pattern(arm.Pattern, inner, typeParameters); return arm with { Pattern = pattern, Guard = arm.Guard is null ? null : Expression(arm.Guard, inner, typeParameters), Value = Expression(arm.Value, inner, typeParameters) }; }).ToArray() };
                    default: return expression;
                }
            }
            foreach (var record in file.Records)
            {
                var symbol = symbols.Single(s => s.Module == current && s.Kind == "record" && s.Name == record.Name.Text);
                var parameters = record.TypeParameters.Select(t => t.Text).ToHashSet(StringComparer.Ordinal);
                records.Add(record with { Name = Rename(record.Name, symbol.Internal), Fields = record.Fields.Select(f => f with { Type = ResolveType(f.Type, parameters) }).ToArray() });
            }
            foreach (var union in file.Unions)
            {
                var symbol = symbols.Single(s => s.Module == current && s.Kind == "union" && s.Name == union.Name.Text);
                var parameters = union.TypeParameters.Select(t => t.Text).ToHashSet(StringComparer.Ordinal);
                unions.Add(union with { Name = Rename(union.Name, symbol.Internal), Cases = union.Cases.Select(c => c with { Name = CaseName(symbol, c.Name), PayloadTypes = Types(c.PayloadTypes, parameters) }).ToArray() });
            }
            foreach (var contract in file.Interfaces)
            {
                var symbol = symbols.Single(s => s.Module == current && s.Kind == "interface" && s.Name == contract.Name.Text);
                var typeParameters = new HashSet<string>(StringComparer.Ordinal);
                interfaces.Add(contract with
                {
                    Name = Rename(contract.Name, symbol.Internal),
                    Methods = contract.Methods.Select(method =>
                    {
                        // Same-interface calls are implicit receiver calls, so
                        // do not rewrite them to identically named module or
                        // imported functions. Parameters remain lexical names
                        // and the rest is resolved in this declaring file.
                        var scope = contract.Methods.Select(item => item.Name.Text).ToHashSet(StringComparer.Ordinal);
                        foreach (var parameter in method.Parameters) scope.Add(parameter.Name.Text);
                        return method with
                        {
                            Parameters = method.Parameters.Select(parameter => parameter with { Type = ResolveType(parameter.Type, typeParameters) }).ToArray(),
                            ReturnType = ResolveType(method.ReturnType, typeParameters),
                            Body = method.Body is null ? null : Block(method.Body, scope, typeParameters)
                        };
                    }).ToArray()
                });
            }
            foreach (var provider in file.Implementations)
            {
                var symbol = symbols.Single(s => s.Module == current && s.Kind == "provider" && s.Name == provider.Name.Text);
                var typeParameters = new HashSet<string>(StringComparer.Ordinal);
                var dependencies = provider.Dependencies.Select(dependency => dependency with
                    { Type = ResolveType(dependency.Type, typeParameters) }).ToArray();
                implementations.Add(provider with
                {
                    Name = Rename(provider.Name, symbol.Internal),
                    Dependencies = dependencies,
                    Interfaces = Types(provider.Interfaces, typeParameters),
                    Methods = provider.Methods.Select(method =>
                    {
                        var scope = dependencies.Select(dependency => dependency.Name.Text).ToHashSet(StringComparer.Ordinal);
                        foreach (var parameter in method.Parameters) scope.Add(parameter.Name.Text);
                        return method with
                        {
                            Parameters = method.Parameters.Select(parameter => parameter with
                                { Type = parameter.Type is null ? null : ResolveType(parameter.Type, typeParameters) }).ToArray(),
                            ReturnType = method.ReturnType is null ? null : ResolveType(method.ReturnType, typeParameters),
                            Body = Block(method.Body, scope, typeParameters)
                        };
                    }).ToArray()
                });
            }
            foreach (var resource in file.Resources)
            {
                var symbol = symbols.Single(s => s.Module == current && s.Kind == "resource" && s.Name == resource.Name.Text);
                var typeParameters = new HashSet<string>(StringComparer.Ordinal);
                var dependencies = resource.Dependencies.Select(dependency => dependency with
                    { Type = ResolveType(dependency.Type, typeParameters) }).ToArray();
                resources.Add(resource with
                {
                    Name = Rename(resource.Name, symbol.Internal),
                    Dependencies = dependencies,
                    Interfaces = Types(resource.Interfaces, typeParameters),
                    Methods = resource.Methods.Select(method =>
                    {
                        var scope = dependencies.Select(dependency => dependency.Name.Text).ToHashSet(StringComparer.Ordinal);
                        foreach (var parameter in method.Parameters) scope.Add(parameter.Name.Text);
                        return method with
                        {
                            Parameters = method.Parameters.Select(parameter => parameter with
                                { Type = parameter.Type is null ? null : ResolveType(parameter.Type, typeParameters) }).ToArray(),
                            ReturnType = method.ReturnType is null ? null : ResolveType(method.ReturnType, typeParameters),
                            Body = Block(method.Body, scope, typeParameters)
                        };
                    }).ToArray()
                });
            }
            foreach (var actor in file.Actors)
            {
                var symbol = symbols.Single(s => s.Module == current && s.Kind == "actor" && s.Name == actor.Name.Text);
                var typeParameters = new HashSet<string>(StringComparer.Ordinal);
                var dependencies = actor.Dependencies.Select(dependency => dependency with
                    { Type = ResolveType(dependency.Type, typeParameters) }).ToArray();
                T WithTriggerHandleContext<T>(Func<T> resolve)
                {
                    try { return resolve(); }
                    catch (SourceError error) when (error.Diagnostic.Code is "DS2031" or "DS2032")
                    {
                        // Preserve the specific import/ambiguity error and its
                        // location while showing the source-facing contract.
                        var handles = actor.Methods.Where(method => method.Name.Text == "Handle").ToArray();
                        if (handles.Length != 1 || handles[0].Parameters.Count != 1) throw;
                        var handle = handles[0];
                        var diagnostic = error.Diagnostic;
                        throw new SourceError(diagnostic with
                        {
                            Message = diagnostic.Message + $" Expected Handle({handle.Parameters[0].Type.Text}): {handle.ReturnType.Text} declared at {Path(handle.Name)}({handle.Name.Span.Line},{handle.Name.Span.Column})."
                        });
                    }
                }
                Token ResolveTriggerMessageType(Token messageType) =>
                    WithTriggerHandleContext(() => ResolveType(messageType, typeParameters));
                string? ResolveHttpFunction(Token name) => WithTriggerHandleContext(() =>
                {
                    var dot = name.Text.LastIndexOf('.');
                    // Actor-local names shadow module/imported values. They are
                    // not ordinary module functions, so leave them for the
                    // binder's HTTP-callable diagnostic rather than searching
                    // past the shadow or reporting unrelated import ambiguity.
                    var firstDot = name.Text.IndexOf('.');
                    var root = firstDot < 0 ? name.Text : name.Text[..firstDot];
                    if (actor.Methods.Any(method => method.Name.Text == root) ||
                        actor.Dependencies.Any(dependency => dependency.Name.Text == root)) return null;
                    var found = dot < 0
                        ? ValueName(name)
                        : Qualified(name, name.Text[..dot], name.Text[(dot + 1)..],
                            item => item.Kind is "function" or "record" or "case" or "provider" or "resource");
                    // A nearer non-function value shadows an imported function;
                    // ambiguity across value kinds must be reported as usual.
                    return found?.Kind == "function" ? found.Internal : null;
                });
                actors.Add(actor with
                {
                    Name = Rename(actor.Name, symbol.Internal),
                    Dependencies = dependencies,
                    QueueBindings = actor.QueueBindings.Select(binding => binding with
                        { MessageType = ResolveTriggerMessageType(binding.MessageType) }).ToArray(),
                    EventBindings = actor.EventBindings.Select(binding => binding with
                        { MessageType = ResolveTriggerMessageType(binding.MessageType) }).ToArray(),
                    CronBindings = actor.CronBindings.Select(binding => binding with
                        { MessageType = ResolveTriggerMessageType(binding.MessageType) }).ToArray(),
                    HttpBindings = actor.HttpBindings.Select(binding => binding with
                    {
                        ResponseType = ResolveTriggerMessageType(binding.ResponseType),
                        BinderIdentity = ResolveHttpFunction(binding.Binder),
                        BindingMapperIdentity = ResolveHttpFunction(binding.BindingMapper),
                        SuccessMapperIdentity = ResolveHttpFunction(binding.SuccessMapper),
                        BusinessMapperIdentity = ResolveHttpFunction(binding.BusinessMapper),
                        ReferencesResolved = true
                    }).ToArray(),
                    HttpPlainBindings = actor.HttpPlainBindings.Select(binding => binding with
                    {
                        ResponseType = ResolveTriggerMessageType(binding.ResponseType),
                        BinderIdentity = ResolveHttpFunction(binding.Binder),
                        BindingMapperIdentity = ResolveHttpFunction(binding.BindingMapper),
                        SuccessMapperIdentity = ResolveHttpFunction(binding.SuccessMapper),
                        ReferencesResolved = true
                    }).ToArray(),
                    Methods = actor.Methods.Select(method =>
                    {
                        // Actor helpers belong to the actor, not to an imported
                        // or module-level function with the same source name.
                        var scope = actor.Methods.Select(item => item.Name.Text).ToHashSet(StringComparer.Ordinal);
                        foreach (var dependency in dependencies) scope.Add(dependency.Name.Text);
                        foreach (var parameter in method.Parameters) scope.Add(parameter.Name.Text);
                        return method with
                        {
                            Parameters = method.Parameters.Select(parameter => parameter with
                                { Type = ResolveType(parameter.Type, typeParameters) }).ToArray(),
                            ReturnType = ResolveType(method.ReturnType, typeParameters),
                            Body = Block(method.Body, scope, typeParameters)
                        };
                    }).ToArray()
                });
            }
            foreach (var extension in file.Extensions)
            {
                var typeParameters = new HashSet<string>(StringComparer.Ordinal);
                extensions.Add(extension with
                {
                    Target = ResolveType(extension.Target, typeParameters),
                    Methods = extension.Methods.Select(method =>
                    {
                        var identity = extensionSymbols.Single(symbol => ReferenceEquals(symbol.Method, method));
                        var scope = method.Parameters.Select(parameter => parameter.Name.Text).ToHashSet(StringComparer.Ordinal);
                        return method with
                        {
                            InternalName = identity.Internal,
                            OriginModule = current,
                            SelfAnnotation = method.SelfAnnotation is null ? null : ResolveType(method.SelfAnnotation, typeParameters),
                            Parameters = method.Parameters.Select(parameter => parameter with
                                { Type = ResolveType(parameter.Type, typeParameters) }).ToArray(),
                            ReturnType = ResolveType(method.ReturnType, typeParameters),
                            Body = Block(method.Body, scope, typeParameters)
                        };
                    }).ToArray()
                });
            }
            foreach (var function in file.Functions)
            {
                var symbol = symbols.Single(s => s.Module == current && s.Kind == "function" && s.Name == function.Name.Text);
                var parameters = function.TypeParameters.Select(t => t.Text).ToHashSet(StringComparer.Ordinal);
                var scope = function.Parameters.Select(p => p.Name.Text).ToHashSet(StringComparer.Ordinal);
                var body = function.Body is null ? null : Block(function.Body, scope, parameters);
                var returnType = ResolveType(function.ReturnType, parameters);
                var resolvedParameters = function.Parameters.Select(p => p with { Type = ResolveType(p.Type, parameters, startupParameter: true) }).ToArray();
                var resolved = function with { Name = Rename(function.Name, symbol.Internal), ReturnType = returnType, Parameters = resolvedParameters, Body = body, Expression = body?.Result ?? (function.Expression is null ? null : Expression(function.Expression, scope, parameters)), Bindings = body?.Bindings ?? function.Bindings };
                if (hostingAvailable && resolvedParameters.Any(parameter => GenericTypes.TryParse(parameter.Type.Text, out var type) &&
                    (type.Name == applicationConfig || type.Name == resourceProvider)))
                {
                    if (startup is not null) Fail(function.Name, "DS2049", "Only one startup entry is allowed per compilation.");
                    startup = StartupRecipes.Resolve(resolved, function.Name, current, applicationConfig!, resourceProvider!);
                }
                else functions.Add(resolved);
            }
        }
        var typeDisplayNames = symbols.Where(symbol => symbol.Kind is "interface" or "provider" or "resource" or "actor")
            .ToDictionary(symbol => symbol.Internal, symbol => symbol.Module + "." + symbol.Name, StringComparer.Ordinal);
        // Actor metadata exposes source names for all nominal types, without
        // changing the diagnostic display policy of existing declarations.
        var actorTypeDisplayNames = symbols.Where(symbol => symbol.Kind is "record" or "union" or "interface" or "provider" or "resource" or "actor")
            .ToDictionary(symbol => symbol.Internal, symbol => symbol.Module + "." + symbol.Name, StringComparer.Ordinal);
        return new ModuleResolution(new ModuleSyntax(files[0].Name, functions)
            { Records = records, Unions = unions, Interfaces = interfaces, Implementations = implementations, Resources = resources, Actors = actors, Extensions = extensions, TypeDisplayNames = typeDisplayNames, ActorTypeDisplayNames = actorTypeDisplayNames, NumericByteSymbol = numericByteSymbol, NumericFloatSymbol = numericFloatSymbol, NumericFloat32Symbol = numericFloat32Symbol, NumericDecimalSymbol = numericDecimalSymbol, Startup = startup }, exports);
    }
}
