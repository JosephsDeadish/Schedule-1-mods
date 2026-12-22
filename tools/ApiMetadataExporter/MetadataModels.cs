namespace S1Core.ApiMetadataExporter;

public sealed record ExportDocument(
    int SchemaVersion,
    string InspectionMode,
    string? GameVersion,
    string? MelonLoaderVersion,
    IReadOnlyList<AssemblyRecord> Assemblies,
    IReadOnlyList<ReferenceRecord> RelevantReferences,
    IReadOnlyList<string> Warnings);

public sealed record AssemblyRecord(
    string Source,
    string FileName,
    string Sha256,
    string Name,
    Version Version,
    string? Culture,
    string? PublicKeyToken,
    string? ModuleVersionId,
    IReadOnlyList<string> Dependencies,
    IReadOnlyList<TypeRecord> Types);

public sealed record TypeRecord(
    string FullName,
    string Namespace,
    string Kind,
    string? BaseType,
    IReadOnlyList<string> Interfaces,
    IReadOnlyList<string> Attributes,
    string Visibility,
    IReadOnlyList<MethodRecord> Methods,
    IReadOnlyList<FieldRecord> Fields,
    IReadOnlyList<PropertyRecord> Properties,
    IReadOnlyList<EventRecord> Events);

public sealed record MethodRecord(
    string Name,
    string ReturnType,
    IReadOnlyList<string> ParameterTypes,
    IReadOnlyList<string> Attributes,
    bool IsPublic,
    bool IsStatic,
    bool IsVirtual,
    string Accessibility);
public sealed record FieldRecord(string Name, string Type, IReadOnlyList<string> Attributes, bool IsPublic, string Accessibility);
public sealed record PropertyRecord(string Name, string Type, IReadOnlyList<string> Attributes);
public sealed record EventRecord(string Name, string Type, IReadOnlyList<string> Attributes);
public sealed record ReferenceRecord(string Assembly, string DeclaringType, string Member, string Signature);

public sealed record ExportOptions(
    IReadOnlyDictionary<string, string> InputDirectories,
    string OutputDirectory,
    string? GameDirectory);
