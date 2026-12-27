using CodeDocs.Model;

namespace CodeDocs.Analysis;

// Derive each edge from the same bound data exported on the declaration.
internal sealed class SymbolRelationships(string? memberId = null)
{
    private readonly List<Relationship> items = [];
    internal IReadOnlyList<Relationship> Items => items;

    internal void Add(string kind, TypeReference type) => items.Add(new(kind, type, memberId));

    internal void AddDelegate(MemberDocument invoke)
    {
        // Invoke is part of the delegate type, not a separately addressable declaration.
        foreach (var edge in invoke.Relationships) Add(edge.Kind, edge.Type);
    }

    internal void AddParameters(IEnumerable<ParameterDocument> parameters, bool constructor)
    {
        foreach (var parameter in parameters)
        {
            Add(constructor ? "ConstructorParameter" : "Parameter", parameter.Type);
            AddAttributes(parameter.Attributes);
        }
    }

    internal void AddGenerics(IEnumerable<GenericParameterDocument> parameters)
    {
        foreach (var parameter in parameters)
        {
            foreach (var constraint in parameter.ConstraintDetails)
                if (constraint.Type != null) Add("GenericConstraint", constraint.Type);
            AddAttributes(parameter.Attributes);
        }
    }

    internal void AddAttributes(IEnumerable<AttributeDocument> attributes)
    {
        foreach (var attribute in attributes)
        {
            if (attribute.Type != null) Add("Attribute", attribute.Type);
            foreach (var value in attribute.ConstructorValues.Concat(attribute.NamedValues.Values))
                AddConstant(value);
        }
    }

    private void AddConstant(ConstantDocument value)
    {
        if (value.Type != null) Add("AttributeArgument", value.Type);
        if (value.ReferencedType != null) Add("AttributeArgument", value.ReferencedType);
        foreach (var element in value.Elements) AddConstant(element);
    }
}
