using CodeDocs.Model;

namespace CodeDocs.Rendering;

internal sealed record ReferenceTarget(string Id, string Kind);

internal static class DeclarationReferences
{
    // Both live inspection and offline queries include documentation links as well as structural uses.
    internal static IEnumerable<ReferenceTarget> ForQuery(SymbolDocument symbol) =>
        Structural(symbol)
            .Concat(symbol.Documentation.References.Values.Select(id => new ReferenceTarget(id, "Documentation")))
            .Concat(symbol.Declaration.Where(p => p.TargetId != null).Select(p => new ReferenceTarget(p.TargetId!, "Declaration")))
            .Where(r => r.Id != symbol.Id).Distinct()
            .OrderBy(r => r.Id, StringComparer.Ordinal).ThenBy(r => r.Kind, StringComparer.Ordinal);

    internal static IEnumerable<ReferenceTarget> Structural(SymbolDocument symbol)
    {
        foreach (var r in symbol.Relationships)
        {
            if (r.Type.TargetId is { } target) yield return new(target, r.Kind);
            foreach (var child in Children(r.Type))
                if (child.TargetId != null) yield return new(child.TargetId, "Type component");
        }
        if (symbol is MemberDocument { ExtensionTarget: { } receiver })
        {
            if (receiver.TargetId is { } extended) yield return new(extended, "Extension");
            foreach (var child in Children(receiver))
                if (child.TargetId != null) yield return new(child.TargetId, "Type component");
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
