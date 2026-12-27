using System.Reflection;

namespace CodeDocs.Model;

/// <summary>Build metadata shared by the CLI and renderers.</summary>
public static class ProductInfo
{
    /// <summary>Assembly informational version without the build metadata suffix.</summary>
    public static string Version { get; } = typeof(ProductInfo).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
}
