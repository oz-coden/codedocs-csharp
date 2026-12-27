using CodeDocs.Model;

namespace CodeDocs.Rendering;

// Project the compiler model once for both JSON and Brotli. Keys describe API positions;
// neither rendered signatures nor source locations, XML, or sibling overloads define equality.
internal sealed class ApiContract
{
    private readonly Dictionary<string,string> fields = new(StringComparer.Ordinal);
    private readonly List<string> attributes = [];

    internal static (Dictionary<string,string> Fields, string[] Attributes) Create(SymbolDocument symbol)
    {
        var contract = new ApiContract();
        contract.fields.Add("kind", SymbolKinds.Key(symbol));
        contract.fields.Add("accessibility", symbol.Accessibility);
        contract.Set("modifiers", symbol.Modifiers);
        contract.Attributes("", symbol.Attributes);
        contract.Generics("generic", symbol.GenericParameters);
        if (symbol is TypeDocument type)
        {
            if (type.BaseType != null) contract.fields.Add("baseType", TypeName(type.BaseType));
            if (type.EnumUnderlyingType != null) contract.fields.Add("enumUnderlyingType", TypeName(type.EnumUnderlyingType));
            contract.Set("interfaces", type.Interfaces.Select(TypeName));
            if (type.DelegateSignature is { } invoke)
            {
                contract.Attributes("invoke.", invoke.Attributes);
                contract.Member(invoke);
            }
        }
        else contract.Member((MemberDocument)symbol);
        return (contract.fields, contract.attributes.ToArray());
    }

    internal static string[] ChangedFields(Dictionary<string, string> before, Dictionary<string, string> after)
    {
        // Older v1 exports have no enum storage metadata. An unknown type is not evidence of a change.
        bool Known(string field) => field != "enumUnderlyingType" || before.ContainsKey(field) && after.ContainsKey(field);
        return before.Keys.Union(after.Keys, StringComparer.Ordinal)
            .Where(field => Known(field) && before.GetValueOrDefault(field) != after.GetValueOrDefault(field))
            .Order(StringComparer.Ordinal).ToArray();
    }

    internal static string TypeName(TypeReference type) =>
        string.IsNullOrEmpty(type.QualifiedName) ? type.Display : type.QualifiedName;

    private void Set(string key, IEnumerable<string> values)
    {
        var items = values.Order(StringComparer.Ordinal).ToArray();
        if (items.Length > 0) fields.Add(key, string.Join(", ", items));
    }

    private void Member(MemberDocument member)
    {
        if (member.ValueType != null) fields.Add("valueType", TypeName(member.ValueType));
        if (member.ReturnRefKind is { } refKind and not "None") fields.Add("returnRef", refKind);
        if (member.ConstantValue != null) fields.Add("constant", member.ConstantValue);
        if (member.IsPrimaryConstructor) fields.Add("primaryConstructor", "true");
        if (member.IsExtensionMethod) fields.Add("extension", "true");
        if (member.ExtensionReceiver is { } receiver) Parameter("receiver", receiver);
        Set("implements", member.ExplicitImplementations);
        Generics("extensionGeneric", member.ExtensionTypeParameters);
        for (var i = 0; i < member.Parameters.Count; i++)
            Parameter($"parameter[{i}]", member.Parameters[i]);

        foreach (var accessor in member.AccessorDetails)
        {
            var key = "accessor." + accessor.Kind;
            fields.Add(key + ".accessibility", accessor.Accessibility);
            Set(key + ".modifiers", accessor.Modifiers);
            Attributes(key + ".", accessor.Attributes);
            for (var i = 0; i < accessor.Parameters.Count; i++)
                Attributes($"{key}.parameter[{i}].", accessor.Parameters[i].Attributes);
        }
        // init and set share a compiler method kind.
        Set("accessors", member.Accessors);
    }

    private void Parameter(string key, ParameterDocument parameter)
    {
        fields.Add(key + ".type", TypeName(parameter.Type));
        fields.Add(key + ".name", parameter.Name);
        if (parameter.RefKind != "None") fields.Add(key + ".ref", parameter.RefKind);
        if (parameter.ScopedKind != "None") fields.Add(key + ".scope", parameter.ScopedKind);
        if (parameter.IsParams) fields.Add(key + ".params", "true");
        if (parameter.IsOptional) fields.Add(key + ".optional", "true");
        if (parameter.DefaultValue != null) fields.Add(key + ".default", parameter.DefaultValue);
        Attributes(key + ".", parameter.Attributes);
    }

    private void Generics(string prefix, IReadOnlyList<GenericParameterDocument> parameters)
    {
        for (var i = 0; i < parameters.Count; i++)
        {
            var parameter = parameters[i];
            var key = $"{prefix}[{i}]";
            fields.Add(key + ".name", parameter.Name);
            if (parameter.Variance != "None") fields.Add(key + ".variance", parameter.Variance);
            Set(key + ".constraints", parameter.ConstraintDetails.Count == 0 ? parameter.ConstraintItems :
                parameter.ConstraintDetails.Select(c => c.Type == null ? c.Display : TypeName(c.Type)));
            Attributes(key + ".", parameter.Attributes);
        }
    }

    private void Attributes(string prefix, IReadOnlyList<AttributeDocument> source)
    {
        if (source.Count == 0) return;
        foreach (var group in source.GroupBy(a => a.Target, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var slot = 0;
            foreach (var item in group.OrderBy(AttributeValue, StringComparer.Ordinal))
            {
                fields.Add($"{prefix}attribute.{group.Key}[{slot++}]", AttributeValue(item));
                attributes.Add(prefix + group.Key + ": " + item.Display);
            }
        }
    }

    private static string AttributeValue(AttributeDocument attribute)
    {
        if (attribute.Type == null) return attribute.Display;
        IEnumerable<string> positional = attribute.ConstructorValues.Count == 0
            ? attribute.ConstructorArguments : attribute.ConstructorValues.Select(Constant);
        var named = attribute.NamedValues.Count == 0
            ? attribute.NamedArguments.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + " = " + p.Value)
            : attribute.NamedValues.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + " = " + Constant(p.Value));
        return TypeName(attribute.Type) + "(" + string.Join(", ", positional.Concat(named)) + ")";
    }

    private static string Constant(ConstantDocument value)
    {
        var text = value.IsNull ? "null"
            : value.ReferencedType != null ? "typeof(" + TypeName(value.ReferencedType) + ")"
            : value.Kind == "Array" ? "[" + string.Join(", ", value.Elements.Select(Constant)) + "]"
            : value.Display;
        return value.Type == null ? text : "(" + TypeName(value.Type) + ")" + text;
    }
}
