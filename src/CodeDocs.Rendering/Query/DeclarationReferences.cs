using CodeDocs.Model;

namespace CodeDocs.Rendering;

internal static class DeclarationReferences
{
    internal static IEnumerable<(string Id,string Kind)> From(SymbolDocument symbol)
    {
        foreach (var r in symbol.Relationships)
        {
            if (r.Type.TargetId is { } target) yield return (target, r.Kind);
            foreach (var child in Children(r.Type))
                if (child.TargetId != null) yield return (child.TargetId, "Type component");
        }
        if (symbol is MemberDocument { ExtensionTarget: { } receiver })
        {
            if (receiver.TargetId is { } extended) yield return (extended, "Extension");
            foreach (var child in Children(receiver))
                if (child.TargetId != null) yield return (child.TargetId, "Type component");
        }
    }

    private static IEnumerable<TypeReference> Children(TypeReference t)
    {
        IEnumerable<TypeReference> direct = t.Arguments.Concat(t.TupleElements.Select(e => e.Type))
            .Concat(new[] { t.ContainingType, t.ElementType, t.PointedAtType }.OfType<TypeReference>());
        if (t.FunctionPointer is { } f)
            direct = direct.Append(f.ReturnType).Concat(f.Parameters.Select(x => x.Type));
        foreach (var part in direct)
        {
            yield return part;
            foreach (var nested in Children(part)) yield return nested;
        }
    }
}
