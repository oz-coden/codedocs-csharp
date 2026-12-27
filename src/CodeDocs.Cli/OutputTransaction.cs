using System.Text.Json;
using CodeDocs.Model;
using CodeDocs.Rendering;

namespace CodeDocs.Cli;

/// <summary>Stages a complete snapshot under an exclusive output lock. Use one instance per build and always dispose it.</summary>
/// <remarks>Check the analysis state and incomplete-output policy first. Call Render once, check cancellation, then Commit.</remarks>
public sealed class OutputTransaction : IDisposable
{
    private const int MarkerVersion = 1;
    private const string Marker = ".codedocs-output.json";
    private readonly string destination;
    private readonly string staging;
    private readonly FileStream outputLock;
    private bool disposed;
    private bool committed;
    private bool renderStarted;
    private bool prepared;

    /// <summary>Checks the destination and reserves a sibling staging directory. Existing unmanaged output requires Clean.</summary>
    /// <exception cref="ArgumentExceptionWithUsage">The destination is protected or unmanaged.</exception>
    public OutputTransaction(BuildOptions options)
    {
        destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.Output));
        var input = Path.GetFullPath(options.Input);
        if (destination == Path.GetPathRoot(destination) || IsWithin(input, destination) ||
            destination.Equals(Path.TrimEndingDirectorySeparator(Environment.CurrentDirectory), PathComparison))
            throw new ArgumentExceptionWithUsage("Output must be a dedicated directory, not the input directory or one of its ancestors.");
        ProtectInput(input, destination);
        RejectSymlinks(destination);
        if (File.Exists(destination)) throw new ArgumentExceptionWithUsage("Output path is an existing file.");
        var parent = Path.GetDirectoryName(destination)!;
        Directory.CreateDirectory(parent);
        var lockPath = Path.Combine(parent, "." + Path.GetFileName(destination) + ".codedocs.lock");
        RejectSymlinks(lockPath);
        outputLock = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            if (Directory.Exists(destination))
            {
                ValidateExistingTree(destination);
                if (Directory.EnumerateFiles(destination, "*", SearchOption.AllDirectories).Any(f => Path.GetExtension(f).ToLowerInvariant() is ".cs" or ".csproj" or ".sln" or ".slnx"))
                    throw new ArgumentExceptionWithUsage("Output contains source files or a Git repository; choose a dedicated documentation directory.");
                var marker = Path.Combine(destination, Marker);
                if (File.Exists(marker))
                {
                    using var json = JsonDocument.Parse(File.ReadAllText(marker));
                    var metadata = json.RootElement;
                    if (metadata.ValueKind != JsonValueKind.Object ||
                        !metadata.TryGetProperty("generator", out var generator) ||
                        generator.ValueKind != JsonValueKind.String || generator.GetString() != "CodeDocs.CSharp" ||
                        !metadata.TryGetProperty("markerVersion", out var version) ||
                        version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var value) || value != MarkerVersion)
                        throw new ArgumentExceptionWithUsage("Invalid CodeDocs output marker.");
                }
                else if (Directory.EnumerateFileSystemEntries(destination).Any() && !options.Clean)
                    throw new ArgumentExceptionWithUsage("Existing output is not managed by CodeDocs. Use a new directory, or --clean to replace this directory.");
            }
            staging = Path.Combine(parent, "." + Path.GetFileName(destination) + ".codedocs-stage-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
        }
        catch { outputLock.Dispose(); throw; }
    }
    private static StringComparison PathComparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    private static bool IsWithin(string path, string directory) => path.Equals(directory, PathComparison) || path.StartsWith(Path.TrimEndingDirectorySeparator(directory) + Path.DirectorySeparatorChar, PathComparison);
    // Resolve aliases before comparing. Output paths themselves cannot contain symlinks.
    internal static void ProtectInput(string input, string output)
    {
        var root = Path.GetPathRoot(input)!;
        var current = root;
        foreach (var part in Path.GetRelativePath(root, input).Split(Path.DirectorySeparatorChar))
        {
            current = Path.Combine(current, part);
            FileSystemInfo item = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (item.Exists && item.LinkTarget != null) current = item.ResolveLinkTarget(true)!.FullName;
        }
        var directory = Path.TrimEndingDirectorySeparator(output);
        if (IsWithin(input, directory) || IsWithin(current, directory))
            throw new ArgumentExceptionWithUsage("Configured input lies in the output directory: " + input);
    }
    private static void RejectSymlinks(string path)
    {
        for (var current = path; current is not null; current = Path.GetDirectoryName(current))
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new ArgumentExceptionWithUsage("Output paths must not contain symbolic links or reparse points.");
    }
    private static void ValidateExistingTree(string directory)
    {
        foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
        {
            if (Path.GetFileName(entry).Equals(".git", PathComparison))
                throw new ArgumentExceptionWithUsage("Output contains a Git repository.");
            var attributes = File.GetAttributes(entry);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new ArgumentExceptionWithUsage("Existing output contains symbolic links or reparse points.");
            if ((attributes & FileAttributes.Directory) != 0) ValidateExistingTree(entry);
        }
    }
    /// <summary>Generates and validates the snapshot in staging. This method does not enforce OnIncomplete.</summary>
    /// <exception cref="InvalidOperationException">Rendering was already attempted.</exception>
    /// <exception cref="ObjectDisposedException">The output lock has been released.</exception>
    public void Render(SolutionDocument document, BuildOptions options, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (renderStarted) throw new InvalidOperationException("An output transaction can render only once.");
        renderStarted = true;
        var entries = SiteRenderer.RenderSnapshot(document, options, staging, cancellationToken);
        var files = Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories).ToArray();
        if (files.Length == 0 || files.Any(f => new FileInfo(f).Length == 0)) throw new IOException("Rendered output validation failed.");
        foreach (var entry in entries)
            if (!File.Exists(entry)) throw new IOException("Missing output entry: " + Path.GetFileName(entry));
        OutputValidator.Validate(staging);
        File.WriteAllText(Path.Combine(staging, Marker), JsonSerializer.Serialize(new
        {
            generator = "CodeDocs.CSharp", version = ProductInfo.Version, markerVersion = MarkerVersion
        }) + "\n");
        prepared = true;
    }
    /// <summary>Replaces the entire destination using the validated snapshot. The previous directory is restored on a failed move when possible.</summary>
    /// <exception cref="InvalidOperationException">Render has not succeeded or the snapshot was already committed.</exception>
    /// <exception cref="ObjectDisposedException">The output lock has been released.</exception>
    public void Commit()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (committed) throw new InvalidOperationException("Output has already been committed.");
        if (!prepared) throw new InvalidOperationException("Output must be rendered and validated before commit.");
        var backup = destination + ".codedocs-backup-" + Guid.NewGuid().ToString("N");
        var existed = Directory.Exists(destination);
        if (existed) Directory.Move(destination, backup);
        try { Directory.Move(staging, destination); committed = true; }
        catch
        {
            if (existed) Directory.Move(backup, destination);
            throw;
        }
        if (existed)
        {
            try { Directory.Delete(backup, true); }
            catch (IOException) { /* The committed snapshot is valid; retain the backup if cleanup fails. */ }
            catch (UnauthorizedAccessException) { }
        }
    }
    /// <summary>Deletes any uncommitted staging directory and releases the output lock.</summary>
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try { if (!committed && Directory.Exists(staging)) Directory.Delete(staging, true); }
        finally { outputLock.Dispose(); }
    }
}
