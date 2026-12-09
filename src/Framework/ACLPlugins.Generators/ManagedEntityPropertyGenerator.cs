using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace ACLPlugins.Generators
{
    [Generator(LanguageNames.CSharp)]
    public sealed class ManagedEntityPropertyGenerator : IIncrementalGenerator
    {
        private const string Ns = "ACLPlugins.Core.Framework.";
        private const string ManagedEntityFullName = Ns + "ManagedEntity";
        private const string ManagedPropertyAttr = Ns + "ManagedPropertyAttribute";
        private const string RefIdAttr = Ns + "RefIdAttribute";
        private const string ParentIdAttr = Ns + "ParentIdAttribute";
        private const string RefAttr = Ns + "RefAttribute";
        private const string ChildrenAttr = Ns + "ChildrenAttribute";
        private const string ComputedAttr = Ns + "ComputedAttribute";

        private static readonly DiagnosticDescriptor InvalidDeclaration = new(
            id: "ACLGEN001",
            title: "托管属性声明无效",
            messageFormat: "{0}",
            category: "ACLPlugins.Generators",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var results = context.SyntaxProvider.CreateSyntaxProvider(
                predicate: static (node, _) => node is PropertyDeclarationSyntax prop
                    && (prop.AttributeLists.Count > 0 || prop.Modifiers.Any(SyntaxKind.PartialKeyword)),
                transform: static (ctx, ct) => Extract(ctx, ct))
                .Where(static r => r is not null);

            context.RegisterSourceOutput(results.Collect(), static (spc, items) => Emit(spc, items!));
        }

        private static ExtractResult? Extract(GeneratorSyntaxContext ctx, System.Threading.CancellationToken ct)
        {
            var propSyntax = (PropertyDeclarationSyntax)ctx.Node;
            if (ctx.SemanticModel.GetDeclaredSymbol(propSyntax, ct) is not IPropertySymbol prop)
                return null;
            if (prop.ContainingType is null)
                return null;

            var location = propSyntax.Identifier.GetLocation();
            ExtractResult Fail(string message) => ExtractResult.Error(message, location);

            foreach (var attr in prop.GetAttributes())
            {
                switch (attr.AttributeClass?.ToDisplayString())
                {
                    case ManagedPropertyAttr:
                    {
                        string? defaultLiteral = null;
                        foreach (var kv in attr.NamedArguments)
                        {
                            if (kv.Key == "DefaultValue" && !kv.Value.IsNull)
                                defaultLiteral = FormatTypedConstant(kv.Value);
                        }
                        return ExtractResult.Ok(CreateSpec(prop, PropKind.Managed, defaultLiteral: defaultLiteral));
                    }
                    case RefIdAttr:
                    {
                        var refType = attr.ConstructorArguments.Length > 0
                            ? FormatTypedConstant(attr.ConstructorArguments[0])
                            : "global::ACLPlugins.Core.Framework.ReferenceType.Normal";
                        return ExtractResult.Ok(CreateSpec(prop, PropKind.RefId, referenceTypeExpr: refType));
                    }
                    case ParentIdAttr:
                    {
                        return ExtractResult.Ok(CreateSpec(
                            prop,
                            PropKind.RefId,
                            referenceTypeExpr: "global::ACLPlugins.Core.Framework.ReferenceType.Parent"));
                    }
                    case RefAttr:
                    {
                        var segments = ParsePathSegments(attr.ConstructorArguments);
                        if (segments.Length >= 2)
                            return ExtractResult.Ok(CreateSpec(prop, PropKind.RefProperty, pathSegments: segments));

                        if (!IsManagedEntity(prop.Type))
                            return Fail($"{prop.Name}：标量属性上的 [Ref] 至少要有导航和叶子两段路径（如 [Ref(nameof(Nav), nameof(Nav.Field))]）。");

                        var fkName = segments.Length == 1 ? segments[0] : prop.Name + "Id";
                        return ExtractResult.Ok(CreateSpec(prop, PropKind.Ref, foreignKeyName: fkName));
                    }
                    case ChildrenAttr:
                    {
                        if (prop.Type is not INamedTypeSymbol { IsGenericType: true, TypeArguments.Length: 1 } named)
                            return Fail($"{prop.Name}：[Children] 只能用在 List<T> 属性上。");
                        if (prop.IsPartialDefinition && prop.SetMethod is not null)
                            return Fail($"{prop.Name}：[Children] 集合属性只写 getter（{{ get; }}），不要声明 set。");
                        var itemType = named.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                        var aggregate = true;
                        foreach (var kv in attr.NamedArguments)
                        {
                            if (kv.Key == "Aggregate" && kv.Value.Value is bool b)
                                aggregate = b;
                        }
                        return ExtractResult.Ok(CreateSpec(
                            prop,
                            PropKind.Children,
                            childItemType: itemType,
                            aggregate: aggregate));
                    }
                    case ComputedAttr:
                    {
                        if (prop.IsPartialDefinition)
                            return Fail($"{prop.Name}：[Computed] 属性要写成表达式体，不能写 partial。");
                        return ExtractResult.Ok(CreateSpec(prop, PropKind.Computed));
                    }
                }
            }

            // 约定优于配置：ManagedEntity 子类中的 partial 属性未标显式特性时，按属性类型自动推断：
            // 1. List<TChild> (TChild : ManagedEntity) -> 聚合子表 Children
            // 2. RefEntity (T : ManagedEntity) 且同类型存在 NameId 外键 -> 引用实体 Ref（不存在同名外键则报错提示显式标 [Ref(nameof(FkId))]）
            // 3. 其余标量 partial 属性 -> 本表物理列 ManagedProperty（仅 get 时生成只读托管属性）
            if (prop.IsPartialDefinition && !prop.IsOverride && IsManagedEntity(prop.ContainingType))
            {
                if (prop.Type is INamedTypeSymbol { IsGenericType: true, Name: "List", TypeArguments.Length: 1 } listType
                    && IsManagedEntity(listType.TypeArguments[0]))
                {
                    if (prop.SetMethod is not null)
                        return Fail($"{prop.Name}：子表集合属性只写 getter（{{ get; }}），不要声明 set。");
                    var itemType = listType.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                    return ExtractResult.Ok(CreateSpec(prop, PropKind.Children, childItemType: itemType, aggregate: true));
                }

                if (IsManagedEntity(prop.Type))
                {
                    var fkName = prop.Name + "Id";
                    if (!HasForeignKeyMember(prop.ContainingType, fkName))
                        return Fail($"{prop.Name}：找不到默认外键 {fkName}，请用 [Ref(nameof(外键属性))] 显式指定。");
                    return ExtractResult.Ok(CreateSpec(prop, PropKind.Ref, foreignKeyName: fkName));
                }

                return ExtractResult.Ok(CreateSpec(prop, PropKind.Managed));
            }

            return null;
        }

        private static bool IsManagedEntity(ITypeSymbol? symbol)
        {
            for (var t = symbol as INamedTypeSymbol; t is not null; t = t.BaseType)
            {
                if (t.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString() == ManagedEntityFullName)
                    return true;
            }
            return false;
        }

        private static bool HasForeignKeyMember(INamedTypeSymbol type, string fkName)
        {
            for (var t = type; t is not null; t = t.BaseType)
            {
                if (t.GetMembers(fkName).OfType<IPropertySymbol>().Any())
                    return true;
            }
            return false;
        }

        private static readonly SymbolDisplayFormat NullableFullFormat =
            SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
                SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers |
                SymbolDisplayMiscellaneousOptions.UseSpecialTypes |
                SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

        private static readonly SymbolDisplayFormat NonNullableFullFormat =
            SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
                SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers |
                SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

        private static PropertySpec CreateSpec(
            IPropertySymbol prop,
            PropKind kind,
            string? defaultLiteral = null,
            string? referenceTypeExpr = null,
            string? foreignKeyName = null,
            ImmutableArray<string> pathSegments = default,
            string? childItemType = null,
            bool aggregate = true)
        {
            var type = prop.ContainingType;
            var ns = type.ContainingNamespace.IsGlobalNamespace ? "" : type.ContainingNamespace.ToDisplayString();

            var chain = new List<string>();
            for (var t = type; t is not null; t = t.ContainingType)
                chain.Insert(0, TypeDeclarationHeader(t));

            return new PropertySpec(
                ns,
                chain.ToImmutableArray(),
                type.ToDisplayString(NonNullableFullFormat),
                HintName(type),
                prop.Name,
                prop.Type.ToDisplayString(NullableFullFormat),
                prop.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(NonNullableFullFormat),
                Modifiers(prop),
                prop.IsPartialDefinition,
                prop.SetMethod is not null,
                kind,
                defaultLiteral,
                referenceTypeExpr,
                foreignKeyName,
                pathSegments.IsDefault ? ImmutableArray<string>.Empty : pathSegments,
                childItemType,
                aggregate);
        }

        private static string TypeDeclarationHeader(INamedTypeSymbol t)
        {
            var keyword = t.IsRecord
                ? (t.TypeKind == TypeKind.Struct ? "record struct" : "record")
                : t.TypeKind == TypeKind.Struct ? "struct" : "class";
            var typeParams = t.TypeParameters.Length == 0
                ? ""
                : "<" + string.Join(", ", t.TypeParameters.Select(p => p.Name)) + ">";
            return $"partial {keyword} {t.Name}{typeParams}";
        }

        private static string HintName(INamedTypeSymbol t)
        {
            var name = t.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat).Replace("global::", "");
            var sb = new StringBuilder(name.Length);
            foreach (var c in name)
                sb.Append(char.IsLetterOrDigit(c) || c == '.' ? c : '_');
            return sb.Append(".ManagedProperties.g.cs").ToString();
        }

        private static string Modifiers(IPropertySymbol prop)
        {
            var parts = new List<string> { SyntaxFacts.GetText(prop.DeclaredAccessibility) };
            if (prop.IsOverride) parts.Add(prop.IsSealed ? "sealed override" : "override");
            else if (prop.IsVirtual) parts.Add("virtual");
            return string.Join(" ", parts.Where(p => p.Length > 0));
        }

        private static void Emit(SourceProductionContext spc, ImmutableArray<ExtractResult> items)
        {
            if (items.IsDefaultOrEmpty) return;

            foreach (var item in items)
                if (item.ErrorMessage is not null)
                    spc.ReportDiagnostic(Diagnostic.Create(InvalidDeclaration, item.ErrorLocation, item.ErrorMessage));

            var specs = items.Where(i => i.Spec is not null).Select(i => i.Spec!);
            foreach (var group in specs.GroupBy(s => s.FullTypeName, StringComparer.Ordinal))
            {
                var first = group.First();
                var sb = new StringBuilder();
                sb.AppendLine("// <auto-generated/>");
                sb.AppendLine("#nullable enable");
                sb.AppendLine("using ACLPlugins.Core.Framework;");
                sb.AppendLine();

                if (!string.IsNullOrEmpty(first.Namespace))
                    sb.Append("namespace ").Append(first.Namespace).AppendLine(";").AppendLine();

                foreach (var header in first.TypeChain)
                    sb.AppendLine(header).AppendLine("{");

                // 静态字段初始化顺序：本表列与外键 → 引用实体 → 路径投影 / 子表 / 计算列
                foreach (var p in group.OrderBy(static x => (int)x.Kind))
                    EmitProperty(sb, p);

                for (var i = 0; i < first.TypeChain.Length; i++)
                    sb.AppendLine("}");

                spc.AddSource(first.HintName, SourceText.From(sb.ToString(), Encoding.UTF8));
            }
        }

        private static void EmitProperty(StringBuilder sb, PropertySpec p)
        {
            var fieldName = p.PropertyName + "Property";
            var owner = p.FullTypeName;
            switch (p.Kind)
            {
                case PropKind.Managed:
                {
                    var metadata = p.DefaultLiteral is not null
                        ? $", new PropertyMetadata<{p.PropertyType}> {{ DefaultValue = ({p.PropertyType}){p.DefaultLiteral} }}"
                        : "";
                    sb.AppendLine($"    public static readonly Property<{p.PropertyType}> {fieldName} = P<{owner}>.Register(e => e.{p.PropertyName}{metadata});");
                    EmitScalarAccessors(sb, p, fieldName);
                    break;
                }
                case PropKind.RefId:
                {
                    sb.AppendLine($"    public static readonly RefIdProperty<{p.PropertyType}> {fieldName} = P<{owner}>.RegisterRefId(e => e.{p.PropertyName}, {p.ReferenceTypeExpr});");
                    EmitScalarAccessors(sb, p, fieldName);
                    break;
                }
                case PropKind.Ref:
                {
                    var fkField = p.ForeignKeyName!.EndsWith("Property", StringComparison.Ordinal)
                        ? p.ForeignKeyName
                        : p.ForeignKeyName + "Property";
                    sb.AppendLine($"    public static readonly RefEntityProperty<{p.NonNullablePropertyType}> {fieldName} = P<{owner}>.RegisterRef(e => e.{p.PropertyName}!, {fkField});");
                    if (p.IsPartial)
                    {
                        sb.AppendLine($"    {p.Modifiers} partial {p.PropertyType} {p.PropertyName}");
                        sb.AppendLine("    {");
                        sb.AppendLine($"        get => GetRefEntity({fieldName});");
                        if (p.HasSetter)
                            sb.AppendLine($"        set => SetRefEntity({fieldName}, value!);");
                        sb.AppendLine("    }");
                    }
                    break;
                }
                case PropKind.RefProperty:
                {
                    var chain = new StringBuilder("e");
                    for (var i = 0; i < p.PathSegments.Length; i++)
                    {
                        chain.Append('.').Append(p.PathSegments[i]).Append('!');
                    }
                    sb.AppendLine($"    public static readonly RefProperty<{p.PropertyType}> {fieldName} = P<{owner}>.RegisterRefProperty(e => e.{p.PropertyName}, e => {chain});");
                    if (p.IsPartial)
                        sb.AppendLine($"    {p.Modifiers} partial {p.PropertyType} {p.PropertyName} => GetProperty({fieldName});");
                    break;
                }
                case PropKind.Children:
                {
                    var register = p.Aggregate ? "RegisterChildren" : "RegisterNavigationList";
                    sb.AppendLine($"    public static readonly ListProperty<{p.PropertyType}> {fieldName} = P<{owner}>.{register}(e => e.{p.PropertyName});");
                    if (p.IsPartial)
                        sb.AppendLine($"    {p.Modifiers} partial {p.PropertyType} {p.PropertyName} => GetLazyList<{p.PropertyType}, {p.ChildItemType}>({fieldName});");
                    break;
                }
                case PropKind.Computed:
                {
                    sb.AppendLine($"    public static readonly ComputedProperty<{p.PropertyType}> {fieldName} = P<{owner}>.RegisterComputed(e => e.{p.PropertyName}, e => e.{p.PropertyName});");
                    break;
                }
            }
            sb.AppendLine();
        }

        private static void EmitScalarAccessors(StringBuilder sb, PropertySpec p, string fieldName)
        {
            if (!p.IsPartial) return;
            sb.AppendLine($"    {p.Modifiers} partial {p.PropertyType} {p.PropertyName}");
            sb.AppendLine("    {");
            sb.AppendLine($"        get => GetProperty({fieldName});");
            if (p.HasSetter)
                sb.AppendLine($"        set => SetProperty({fieldName}, value);");
            sb.AppendLine("    }");
        }

        private static ImmutableArray<string> ParsePathSegments(ImmutableArray<TypedConstant> args)
        {
            if (args.IsDefaultOrEmpty) return ImmutableArray<string>.Empty;
            var builder = ImmutableArray.CreateBuilder<string>();
            var first = args[0];
            var items = first.Kind == TypedConstantKind.Array ? first.Values : ImmutableArray.Create(first);
            foreach (var item in items)
            {
                if (item.Value is not string s || string.IsNullOrWhiteSpace(s)) continue;
                foreach (var part in s.Split(new[] { '.' }, StringSplitOptions.RemoveEmptyEntries))
                    builder.Add(part.Trim());
            }
            return builder.ToImmutable();
        }

        private static string FormatTypedConstant(TypedConstant tc)
        {
            if (tc.IsNull) return "default!";
            if (tc.Type?.TypeKind == TypeKind.Enum)
                return $"({tc.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}){tc.Value}";
            return tc.Value switch
            {
                string s => SymbolDisplay.FormatLiteral(s, true),
                char c => SymbolDisplay.FormatLiteral(c, true),
                bool b => b ? "true" : "false",
                float f => f.ToString("R", CultureInfo.InvariantCulture) + "f",
                double d => d.ToString("R", CultureInfo.InvariantCulture) + "d",
                decimal m => m.ToString(CultureInfo.InvariantCulture) + "m",
                long l => l.ToString(CultureInfo.InvariantCulture) + "L",
                ulong ul => ul.ToString(CultureInfo.InvariantCulture) + "UL",
                IFormattable fmt => fmt.ToString(null, CultureInfo.InvariantCulture),
                _ => tc.Value?.ToString() ?? "default!"
            };
        }

        private enum PropKind
        {
            Managed = 1,
            RefId = 2,
            Ref = 3,
            RefProperty = 4,
            Children = 5,
            Computed = 6
        }

        private sealed class ExtractResult : IEquatable<ExtractResult>
        {
            public PropertySpec? Spec { get; private set; }
            public string? ErrorMessage { get; private set; }
            public Location? ErrorLocation { get; private set; }

            public static ExtractResult Ok(PropertySpec spec) => new() { Spec = spec };
            public static ExtractResult Error(string message, Location location) => new() { ErrorMessage = message, ErrorLocation = location };

            public bool Equals(ExtractResult? other)
            {
                if (ReferenceEquals(this, other)) return true;
                if (other is null) return false;
                return Equals(Spec, other.Spec) && string.Equals(ErrorMessage, other.ErrorMessage, StringComparison.Ordinal);
            }

            public override bool Equals(object? obj) => Equals(obj as ExtractResult);
            public override int GetHashCode() => (Spec?.GetHashCode() ?? 0) ^ (ErrorMessage?.GetHashCode() ?? 0);
        }

        private sealed class PropertySpec : IEquatable<PropertySpec>
        {
            public string Namespace { get; }
            public ImmutableArray<string> TypeChain { get; }
            public string FullTypeName { get; }
            public string HintName { get; }
            public string PropertyName { get; }
            public string PropertyType { get; }
            public string NonNullablePropertyType { get; }
            public string Modifiers { get; }
            public bool IsPartial { get; }
            public bool HasSetter { get; }
            public PropKind Kind { get; }
            public string? DefaultLiteral { get; }
            public string? ReferenceTypeExpr { get; }
            public string? ForeignKeyName { get; }
            public ImmutableArray<string> PathSegments { get; }
            public string? ChildItemType { get; }
            public bool Aggregate { get; }

            public PropertySpec(
                string ns,
                ImmutableArray<string> typeChain,
                string fullTypeName,
                string hintName,
                string propertyName,
                string propertyType,
                string nonNullablePropertyType,
                string modifiers,
                bool isPartial,
                bool hasSetter,
                PropKind kind,
                string? defaultLiteral,
                string? referenceTypeExpr,
                string? foreignKeyName,
                ImmutableArray<string> pathSegments,
                string? childItemType,
                bool aggregate)
            {
                Namespace = ns;
                TypeChain = typeChain;
                FullTypeName = fullTypeName;
                HintName = hintName;
                PropertyName = propertyName;
                PropertyType = propertyType;
                NonNullablePropertyType = nonNullablePropertyType;
                Modifiers = modifiers;
                IsPartial = isPartial;
                HasSetter = hasSetter;
                Kind = kind;
                DefaultLiteral = defaultLiteral;
                ReferenceTypeExpr = referenceTypeExpr;
                ForeignKeyName = foreignKeyName;
                PathSegments = pathSegments;
                ChildItemType = childItemType;
                Aggregate = aggregate;
            }

            public bool Equals(PropertySpec? other)
            {
                if (ReferenceEquals(this, other)) return true;
                if (other is null) return false;
                return Namespace == other.Namespace
                    && FullTypeName == other.FullTypeName
                    && HintName == other.HintName
                    && PropertyName == other.PropertyName
                    && PropertyType == other.PropertyType
                    && NonNullablePropertyType == other.NonNullablePropertyType
                    && Modifiers == other.Modifiers
                    && IsPartial == other.IsPartial
                    && HasSetter == other.HasSetter
                    && Kind == other.Kind
                    && DefaultLiteral == other.DefaultLiteral
                    && ReferenceTypeExpr == other.ReferenceTypeExpr
                    && ForeignKeyName == other.ForeignKeyName
                    && ChildItemType == other.ChildItemType
                    && Aggregate == other.Aggregate
                    && TypeChain.SequenceEqual(other.TypeChain, StringComparer.Ordinal)
                    && PathSegments.SequenceEqual(other.PathSegments, StringComparer.Ordinal);
            }

            public override bool Equals(object? obj) => Equals(obj as PropertySpec);
            public override int GetHashCode() => (FullTypeName.GetHashCode() * 397) ^ PropertyName.GetHashCode() ^ (int)Kind;
        }
    }
}
