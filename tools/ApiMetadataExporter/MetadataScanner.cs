using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Collections.Immutable;

namespace S1Core.ApiMetadataExporter;

public sealed class MetadataScanner
{
    private static readonly string[] RelevantPrefixes =
    [
        "UnityEngine.Input", "UnityEngine.InputSystem", "UnityEngine.EventSystems",
        "UnityEngine.UI", "HarmonyLib", "MelonLoader", "Il2CppScheduleOne.",
        "ScheduleOne.", "Il2CppInterop"
    ];

    public ExportDocument Scan(ExportOptions options)
    {
        var warnings = new List<string>();
        var assemblies = new List<AssemblyRecord>();
        var references = new HashSet<ReferenceRecord>();
        foreach ((string category, string directory) in options.InputDirectories.OrderBy(pair => pair.Key))
        {
            if (!Directory.Exists(directory))
            {
                warnings.Add($"Input directory '{category}' was not found.");
                continue;
            }

            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(directory, "*.dll", SearchOption.AllDirectories)
                    .OrderBy(path => path, StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                warnings.Add($"Could not enumerate '{category}' ({ex.GetType().Name}).");
                continue;
            }

            foreach (string file in files)
            {
                try
                {
                    AssemblyRecord assembly = ScanFile(file, category, references);
                    assemblies.Add(assembly);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                    or BadImageFormatException or InvalidOperationException or ArgumentException)
                {
                    warnings.Add($"Skipped {Path.GetFileName(file)} in '{category}' ({ex.GetType().Name}).");
                }
            }
        }

        string? gameVersion = ReadGameVersion(options.GameDirectory);
        string? melonVersion = assemblies.FirstOrDefault(assembly =>
            assembly.Name.Equals("MelonLoader", StringComparison.OrdinalIgnoreCase))?.Version.ToString();
        return new ExportDocument(
            1,
            "Static PE/CLI metadata only; target assemblies are not loaded or executed.",
            gameVersion,
            melonVersion,
            assemblies.OrderBy(assembly => assembly.Source, StringComparer.Ordinal)
                .ThenBy(assembly => assembly.FileName, StringComparer.OrdinalIgnoreCase).ToArray(),
            references.OrderBy(reference => reference.Assembly, StringComparer.Ordinal)
                .ThenBy(reference => reference.DeclaringType, StringComparer.Ordinal)
                .ThenBy(reference => reference.Member, StringComparer.Ordinal).ToArray(),
            warnings);
    }

    private static AssemblyRecord ScanFile(
        string path,
        string category,
        HashSet<ReferenceRecord> relevantReferences)
    {
        using FileStream stream = File.OpenRead(path);
        string hash = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        stream.Position = 0;
        using var pe = new PEReader(stream, PEStreamOptions.LeaveOpen);
        if (!pe.HasMetadata)
            throw new BadImageFormatException();
        MetadataReader reader = pe.GetMetadataReader();
        if (!reader.IsAssembly)
            throw new BadImageFormatException();

        var provider = new SignatureNames(reader);
        AssemblyDefinition definition = reader.GetAssemblyDefinition();
        AssemblyName identity = new()
        {
            Name = reader.GetString(definition.Name),
            Version = definition.Version,
            CultureName = definition.Culture.IsNil ? null : reader.GetString(definition.Culture)
        };
        byte[] key = definition.PublicKey.IsNil ? [] : reader.GetBlobBytes(definition.PublicKey);
        if (key.Length > 0)
            identity.SetPublicKey(key);

        var dependencies = reader.AssemblyReferences
            .Select(handle => reader.GetAssemblyReference(handle))
            .Select(reference => $"{reader.GetString(reference.Name)}, Version={reference.Version}")
            .OrderBy(value => value, StringComparer.Ordinal).ToArray();
        var types = new List<TypeRecord>();
        foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
        {
            TypeDefinition type = reader.GetTypeDefinition(handle);
            string typeName = provider.GetTypeFromDefinition(reader, handle, 0);
            if (typeName == "<Module>")
                continue;

            var methods = new List<MethodRecord>();
            foreach (MethodDefinitionHandle methodHandle in type.GetMethods())
            {
                MethodDefinition method = reader.GetMethodDefinition(methodHandle);
                MethodSignature<string> signature = method.DecodeSignature(provider, genericContext: null);
                methods.Add(new MethodRecord(
                    reader.GetString(method.Name),
                    signature.ReturnType,
                    signature.ParameterTypes,
                    GetAttributes(reader, method.GetCustomAttributes(), provider),
                    method.Attributes.HasFlag(MethodAttributes.Public),
                    method.Attributes.HasFlag(MethodAttributes.Static)));
            }

            var fields = type.GetFields().Select(fieldHandle =>
            {
                FieldDefinition field = reader.GetFieldDefinition(fieldHandle);
                return new FieldRecord(
                    reader.GetString(field.Name),
                    field.DecodeSignature(provider, genericContext: null),
                    GetAttributes(reader, field.GetCustomAttributes(), provider),
                    field.Attributes.HasFlag(FieldAttributes.Public));
            }).ToArray();

            var properties = type.GetProperties().Select(propertyHandle =>
            {
                PropertyDefinition property = reader.GetPropertyDefinition(propertyHandle);
                return new PropertyRecord(
                    reader.GetString(property.Name),
                    property.DecodeSignature(provider, genericContext: null).ReturnType,
                    GetAttributes(reader, property.GetCustomAttributes(), provider));
            }).ToArray();

            var events = type.GetEvents().Select(eventHandle =>
            {
                EventDefinition @event = reader.GetEventDefinition(eventHandle);
                return new EventRecord(
                    reader.GetString(@event.Name),
                    provider.GetEntityType(@event.Type),
                    GetAttributes(reader, @event.GetCustomAttributes(), provider));
            }).ToArray();

            types.Add(new TypeRecord(
                typeName,
                type.Attributes.HasFlag(TypeAttributes.Interface) ? "interface"
                    : type.Attributes.HasFlag(TypeAttributes.Abstract) ? "abstract class" : "class",
                type.BaseType.IsNil ? null : provider.GetEntityType(type.BaseType),
                type.GetInterfaceImplementations()
                    .Select(implementation => provider.GetEntityType(
                        reader.GetInterfaceImplementation(implementation).Interface))
                    .OrderBy(name => name, StringComparer.Ordinal).ToArray(),
                GetAttributes(reader, type.GetCustomAttributes(), provider),
                methods.OrderBy(method => method.Name, StringComparer.Ordinal).ToArray(),
                fields,
                properties,
                events));
        }

        foreach (MemberReferenceHandle handle in reader.MemberReferences)
        {
            MemberReference member = reader.GetMemberReference(handle);
            string declaringType = provider.GetEntityType(member.Parent);
            if (!IsRelevant(declaringType))
                continue;
            string signature = DecodeMemberSignature(member, provider);
            relevantReferences.Add(new ReferenceRecord(
                reader.GetString(definition.Name), declaringType, reader.GetString(member.Name), signature));
        }

        foreach (TypeDefinitionHandle typeHandle in reader.TypeDefinitions)
        {
            TypeDefinition type = reader.GetTypeDefinition(typeHandle);
            string declaringType = provider.GetTypeFromDefinition(reader, typeHandle, 0);
            if (!IsRelevant(declaringType))
                continue;
            foreach (MethodDefinitionHandle methodHandle in type.GetMethods())
            {
                MethodDefinition method = reader.GetMethodDefinition(methodHandle);
                MethodSignature<string> signature = method.DecodeSignature(provider, genericContext: null);
                relevantReferences.Add(new ReferenceRecord(
                    reader.GetString(definition.Name), declaringType, reader.GetString(method.Name),
                    $"{signature.ReturnType}({string.Join(", ", signature.ParameterTypes)})"));
            }
        }

        foreach (TypeReferenceHandle handle in reader.TypeReferences)
        {
            string referencedType = provider.GetTypeFromReference(reader, handle, 0);
            if (IsRelevant(referencedType))
                relevantReferences.Add(new ReferenceRecord(
                    reader.GetString(definition.Name), referencedType, "(type reference)", string.Empty));
        }

        string? publicKeyToken = identity.GetPublicKeyToken() is { Length: > 0 } token
            ? Convert.ToHexString(token).ToLowerInvariant() : null;
        string? mvid = reader.GetGuid(reader.GetModuleDefinition(). Mvid).ToString("D");
        return new AssemblyRecord(category, Path.GetFileName(path), hash, identity.Name ?? Path.GetFileNameWithoutExtension(path),
            identity.Version ?? new Version(0, 0, 0, 0), identity.CultureName, publicKeyToken, mvid,
            dependencies, types.OrderBy(type => type.FullName, StringComparer.Ordinal).ToArray());
    }

    private static string DecodeMemberSignature(MemberReference member, SignatureNames provider)
    {
        try
        {
            if (member.GetKind() == MemberReferenceKind.Method)
            {
                MethodSignature<string> method = member.DecodeMethodSignature(provider, genericContext: null);
                return $"{method.ReturnType}({string.Join(", ", method.ParameterTypes)})";
            }
            return member.DecodeFieldSignature(provider, genericContext: null);
        }
        catch (BadImageFormatException)
        {
            return "(signature unavailable)";
        }
    }

    private static IReadOnlyList<string> GetAttributes(
        MetadataReader reader,
        CustomAttributeHandleCollection handles,
        SignatureNames provider)
        => handles.Select(handle =>
            {
                CustomAttribute attribute = reader.GetCustomAttribute(handle);
                string name = provider.GetAttributeTypeName(attribute.Constructor);
                return name.Contains("HarmonyPatch", StringComparison.Ordinal)
                    ? name + FormatHarmonyArguments(reader, attribute, provider)
                    : name;
            })
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal).ToArray();

    private static string FormatHarmonyArguments(
        MetadataReader reader,
        CustomAttribute attribute,
        SignatureNames provider)
    {
        try
        {
            MethodSignature<string> signature = attribute.Constructor.Kind switch
            {
                HandleKind.MethodDefinition => reader.GetMethodDefinition(
                    (MethodDefinitionHandle)attribute.Constructor).DecodeSignature(provider, genericContext: null),
                HandleKind.MemberReference => reader.GetMemberReference(
                    (MemberReferenceHandle)attribute.Constructor).DecodeMethodSignature(provider, genericContext: null),
                _ => default
            };
            if (signature.ParameterTypes.IsDefaultOrEmpty)
                return string.Empty;
            BlobReader blob = reader.GetBlobReader(attribute.Value);
            if (blob.ReadUInt16() != 1)
                return string.Empty;
            var arguments = new List<string>();
            foreach (string type in signature.ParameterTypes)
            {
                if (type is "String" or "System.Type")
                {
                    string? value = blob.ReadSerializedString();
                    arguments.Add(value == null ? "null" : $"\"{value}\"");
                }
                else if (type == "Int32")
                    arguments.Add(blob.ReadInt32().ToString(System.Globalization.CultureInfo.InvariantCulture));
                else if (type == "Boolean")
                    arguments.Add(blob.ReadBoolean().ToString());
                else
                    return string.Empty;
            }
            return arguments.Count == 0 ? string.Empty : $"({string.Join(", ", arguments)})";
        }
        catch (BadImageFormatException)
        {
            return string.Empty;
        }
    }

    private static bool IsRelevant(string name)
        => RelevantPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal));

    private static string? ReadGameVersion(string? gameDirectory)
    {
        if (string.IsNullOrWhiteSpace(gameDirectory) || !Directory.Exists(gameDirectory))
            return null;
        string? executable = Directory.EnumerateFiles(gameDirectory, "*.exe", SearchOption.TopDirectoryOnly)
            .FirstOrDefault(path => Path.GetFileNameWithoutExtension(path)
                .Contains("Schedule", StringComparison.OrdinalIgnoreCase));
        if (executable == null)
            return null;
        try
        {
            return System.Diagnostics.FileVersionInfo.GetVersionInfo(executable).ProductVersion;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private sealed class SignatureNames(MetadataReader reader) : ISignatureTypeProvider<string, object?>
    {
        public string GetArrayType(string elementType, ArrayShape shape)
            => $"{elementType}[{new string(',', Math.Max(0, shape.Rank - 1))}]";
        public string GetByReferenceType(string elementType) => elementType + "&";
        public string GetFunctionPointerType(MethodSignature<string> signature)
            => $"methodptr {signature.ReturnType}({string.Join(", ", signature.ParameterTypes)})";
        public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments)
            => $"{genericType}<{string.Join(", ", typeArguments)}>";
        public string GetGenericMethodParameter(object? genericContext, int index) => "!!" + index;
        public string GetGenericTypeParameter(object? genericContext, int index) => "!" + index;
        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired)
            => $"{unmodifiedType} {(isRequired ? "modreq" : "modopt")}({modifier})";
        public string GetPinnedType(string elementType) => elementType + " pinned";
        public string GetPointerType(string elementType) => elementType + "*";
        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();
        public string GetSZArrayType(string elementType) => elementType + "[]";
        public string GetTypeFromDefinition(MetadataReader metadataReader, TypeDefinitionHandle handle, byte rawTypeKind)
        {
            TypeDefinition type = metadataReader.GetTypeDefinition(handle);
            string name = metadataReader.GetString(type.Name);
            TypeDefinitionHandle parent = type.GetDeclaringType();
            return parent.IsNil
                ? FormatType(metadataReader.GetString(type.Namespace), name)
                : GetTypeFromDefinition(metadataReader, parent, rawTypeKind) + "+" + name;
        }
        public string GetTypeFromReference(MetadataReader metadataReader, TypeReferenceHandle handle, byte rawTypeKind)
        {
            TypeReference reference = metadataReader.GetTypeReference(handle);
            string name = metadataReader.GetString(reference.Name);
            if (reference.ResolutionScope.Kind == HandleKind.TypeReference)
                return GetTypeFromReference(metadataReader, (TypeReferenceHandle)reference.ResolutionScope, rawTypeKind) + "+" + name;
            string ns = reference.Namespace.IsNil ? string.Empty : metadataReader.GetString(reference.Namespace);
            return FormatType(ns, name);
        }
        public string GetTypeFromSpecification(
            MetadataReader metadataReader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind)
            => metadataReader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);
        public string GetEntityType(EntityHandle handle) => handle.Kind switch
        {
            HandleKind.TypeDefinition => GetTypeFromDefinition(reader, (TypeDefinitionHandle)handle, 0),
            HandleKind.TypeReference => GetTypeFromReference(reader, (TypeReferenceHandle)handle, 0),
            HandleKind.TypeSpecification => GetTypeFromSpecification(reader, null, (TypeSpecificationHandle)handle, 0),
            _ => handle.Kind.ToString()
        };
        public string GetAttributeTypeName(EntityHandle constructor)
        {
            EntityHandle type = constructor.Kind switch
            {
                HandleKind.MethodDefinition => reader.GetMethodDefinition((MethodDefinitionHandle)constructor).GetDeclaringType(),
                HandleKind.MemberReference => reader.GetMemberReference((MemberReferenceHandle)constructor).Parent,
                _ => default
            };
            return type.IsNil ? string.Empty : GetEntityType(type);
        }

        private static string FormatType(string ns, string name)
            => string.IsNullOrEmpty(ns) ? name : ns + "." + name;
    }
}
