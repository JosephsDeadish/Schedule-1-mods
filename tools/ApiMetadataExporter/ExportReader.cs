using System.IO.Compression;
using System.Reflection;
using System.Text.Json;

namespace S1Core.ApiMetadataExporter;

public static class ExportReader
{
    public static ExportDocument Read(string path)
    {
        using Stream stream = path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            ? OpenJsonEntry(path)
            : File.OpenRead(path);
        return JsonSerializer.Deserialize<ExportDocument>(stream, MetadataJson.Options)
            ?? throw new InvalidDataException("Metadata export JSON was empty.");
    }

    public static IReadOnlyList<ReflectionTarget> ReadDefaultTargets()
    {
        using Stream stream = GetDefaultTargetsStream()
            ?? throw new InvalidDataException("Built-in reflection target manifest was not embedded.");
        return JsonSerializer.Deserialize<ReflectionTarget[]>(stream, MetadataJson.Options)
            ?? throw new InvalidDataException("Reflection target manifest was empty.");
    }

    internal static Stream? GetDefaultTargetsStream()
    {
        Assembly assembly = typeof(ExportReader).Assembly;
        string? resource = assembly.GetManifestResourceNames()
            .FirstOrDefault(name => name.EndsWith(".ReflectionTargets.json", StringComparison.Ordinal));
        return resource == null ? null : assembly.GetManifestResourceStream(resource);
    }

    private static Stream OpenJsonEntry(string path)
    {
        using ZipArchive archive = ZipFile.OpenRead(path);
        ZipArchiveEntry entry = archive.GetEntry("api-metadata.json")
            ?? throw new InvalidDataException("Archive does not contain api-metadata.json.");
        using Stream input = entry.Open();
        var buffer = new MemoryStream();
        input.CopyTo(buffer);
        buffer.Position = 0;
        return buffer;
    }

}

public sealed record ReflectionTarget(
    string Id,
    IReadOnlyList<string> TypeNames,
    string Method,
    string ReturnType,
    IReadOnlyList<IReadOnlyList<string>> ParameterTypeNames,
    bool RequiresVirtual = false);
