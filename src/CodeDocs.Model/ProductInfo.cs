using System.Reflection;

namespace CodeDocs.Model;

public static class ProductInfo
{
    public static string Version { get; } = typeof(ProductInfo).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
}
