using NetTopologySuite.IO;

// This consumer needs only the external assembly. Its API choices can be
// checked using the generated WKTReader and Geometry declarations.
var reader = new WKTReader();
var a = reader.Read("POLYGON ((0 0, 4 0, 4 3, 0 3, 0 0))");
var b = reader.Read("POLYGON ((2 1, 6 1, 6 4, 2 4, 2 1))");
var inside = reader.Read("POINT (2 1)");
var outside = reader.Read("POINT (7 7)");

if (!a.IsValid || !b.IsValid || !a.Contains(inside) || a.Contains(outside))
    throw new InvalidOperationException("Unexpected containment or validity.");
if (a.Area != 12 || a.Intersection(b).Area != 4 || a.Union(b).Area != 20 || a.Distance(outside) != 5)
    throw new InvalidOperationException("Unexpected area or distance.");
Console.WriteLine("PASS: validity, containment, area 12, intersection 4, union 20, distance 5.");
