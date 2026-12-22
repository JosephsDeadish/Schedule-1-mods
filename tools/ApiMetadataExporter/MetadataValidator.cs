using System.IO.Compression;
using System.Text.Json;

namespace S1Core.ApiMetadataExporter;

public static class MetadataValidator
{
    public static IReadOnlyList<string> ValidateReflectionTargets(
        ExportDocument document,
        IEnumerable<ReflectionTarget> targets)
    {
        var typeIndex = document.Assemblies.SelectMany(assembly => assembly.Types)
            .GroupBy(type => type.FullName, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var errors = new List<string>();
        foreach (ReflectionTarget target in targets)
        {
            bool typeFound = false;
            bool methodFound = false;
            foreach (string typeName in target.TypeNames)
                if (typeIndex.TryGetValue(typeName, out TypeRecord? found))
                {
                    typeFound = true;
                    if (HasMethod(typeIndex, found, target, new HashSet<string>(StringComparer.Ordinal)))
                    {
                        methodFound = true;
                        break;
                    }
                }
            if (!typeFound)
            {
                errors.Add($"{target.Id}: none of the expected types were found in this metadata export.");
                continue;
            }
            if (!methodFound)
                errors.Add($"{target.Id}: exact signature {target.ReturnType} {target.Method} with the declared parameter types was not found.");
        }
        return errors;
    }

    public static IReadOnlyList<string> ValidateFile(string path)
    {
        try
        {
            var errors = new List<string>();
            if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                errors.AddRange(ValidateArchiveEntries(path));
            using Stream stream = path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                ? OpenJsonEntry(path)
                : File.OpenRead(path);
            using JsonDocument json = JsonDocument.Parse(stream);
            JsonElement root = json.RootElement;
            if (!root.TryGetProperty("schemaVersion", out JsonElement schema)
                || schema.GetInt32() != 1)
                errors.Add("Unsupported or missing schemaVersion.");
            if (!root.TryGetProperty("assemblies", out JsonElement assemblies)
                || assemblies.ValueKind != JsonValueKind.Array)
            {
                errors.Add("Missing assemblies array.");
                return errors;
            }
            foreach (JsonElement assembly in assemblies.EnumerateArray())
            {
                string source = assembly.GetProperty("source").GetString() ?? string.Empty;
                string fileName = assembly.GetProperty("fileName").GetString() ?? string.Empty;
                string hash = assembly.GetProperty("sha256").GetString() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(source) || Path.IsPathRooted(fileName)
                    || fileName.Contains('/') || fileName.Contains('\\')
                    || fileName != Path.GetFileName(fileName)
                    || source.Contains('/') || source.Contains('\\') || Path.IsPathRooted(source))
                    errors.Add($"Invalid or path-bearing assembly entry: {fileName}.");
                if (hash.Length != 64 || !hash.All(Uri.IsHexDigit))
                    errors.Add($"Invalid SHA-256 for {fileName}.");
            }
            return errors;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or JsonException or InvalidDataException or KeyNotFoundException or InvalidOperationException
            or FormatException or OverflowException)
        {
            return [$"Could not validate metadata export ({ex.GetType().Name})."];
        }
    }

    public static IReadOnlyList<string> Validate(ExportDocument document)
    {
        var errors = new List<string>();
        if (document.SchemaVersion != 1)
            errors.Add("Unsupported schema version.");
        var paths = new HashSet<(string Source, string FileName)>();
        foreach (AssemblyRecord assembly in document.Assemblies)
        {
            if (string.IsNullOrWhiteSpace(assembly.Source) || string.IsNullOrWhiteSpace(assembly.FileName)
                || Path.IsPathRooted(assembly.Source) || assembly.Source.Contains('/') || assembly.Source.Contains('\\')
                || Path.IsPathRooted(assembly.FileName) || assembly.FileName.Contains('/') || assembly.FileName.Contains('\\')
                || assembly.FileName != Path.GetFileName(assembly.FileName))
                errors.Add("Assembly source must be a category and file name must not contain a path.");
            if (assembly.Sha256.Length != 64 || !assembly.Sha256.All(Uri.IsHexDigit))
                errors.Add($"Invalid SHA-256 for {assembly.FileName}.");
            if (!paths.Add((assembly.Source, assembly.FileName)))
                errors.Add($"Duplicate assembly entry: {assembly.Source}/{assembly.FileName}.");
            foreach (TypeRecord type in assembly.Types)
            {
                if (string.IsNullOrWhiteSpace(type.FullName))
                    errors.Add($"An unnamed type was found in {assembly.FileName}.");
                if (type.Methods.Any(method => string.IsNullOrWhiteSpace(method.Name)
                    || string.IsNullOrWhiteSpace(method.ReturnType)
                    || method.ParameterTypes.Any(string.IsNullOrWhiteSpace)))
                    errors.Add($"An invalid method signature was found in {assembly.FileName}.");
            }
        }
        if (document.RelevantReferences.Any(reference => string.IsNullOrWhiteSpace(reference.Assembly)
            || string.IsNullOrWhiteSpace(reference.DeclaringType) || string.IsNullOrWhiteSpace(reference.Member)))
            errors.Add("A relevant metadata reference is incomplete.");
        return errors;
    }

    public static void ThrowIfInvalid(ExportDocument document)
    {
        IReadOnlyList<string> errors = Validate(document);
        if (errors.Count > 0)
            throw new InvalidDataException("Metadata export validation failed: " + string.Join(" ", errors));
    }

    private static Stream OpenJsonEntry(string path)
    {
        using ZipArchive archive = ZipFile.OpenRead(path);
        ZipArchiveEntry entry = archive.GetEntry("api-metadata.json")
            ?? throw new InvalidDataException("Archive does not contain api-metadata.json.");
        using Stream entryStream = entry.Open();
        var buffer = new MemoryStream();
        entryStream.CopyTo(buffer);
        buffer.Position = 0;
        return buffer;
    }

    private static IReadOnlyList<string> ValidateArchiveEntries(string path)
    {
        using ZipArchive archive = ZipFile.OpenRead(path);
        var errors = new List<string>();
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            string name = entry.FullName;
            if (name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                errors.Add($"Archive contains a DLL: {Path.GetFileName(name)}.");
            if (name.StartsWith('/') || name.Contains('\\')
                || name.Split('/').Any(part => part is "." or ".."))
                errors.Add("Archive contains an unsafe entry path.");
        }
        return errors;
    }

    private static bool HasMethod(
        IReadOnlyDictionary<string, TypeRecord> typeIndex,
        TypeRecord type,
        ReflectionTarget target,
        HashSet<string> visited)
    {
        if (!visited.Add(type.FullName))
            return false;
        if (type.Methods.Any(method => method.Name == target.Method
            && method.ReturnType == target.ReturnType
            && (!target.RequiresVirtual || method.IsVirtual)
            && method.ParameterTypes.Count == target.ParameterTypeNames.Count
            && method.ParameterTypes.Select((actual, index) =>
                target.ParameterTypeNames[index].Contains(actual, StringComparer.Ordinal)).All(matches => matches)))
            return true;
        return type.BaseType != null && typeIndex.TryGetValue(type.BaseType, out TypeRecord? baseType)
            && HasMethod(typeIndex, baseType, target, visited);
    }
}
