using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace S1Core.ApiMetadataExporter;

public static class ExportWriter
{
    private static readonly (string FileName, string Title, string[] Terms)[] Reports =
    [
        ("game-dependencies.txt", "Game and dependency inventory", ["game", "schedule", "UnityEngine", "MelonLoader", "Il2Cpp"]),
        ("phone-ui.txt", "Phone and UI APIs", ["Phone", "UI", "Selectable", "ScrollRect", "Button", "Dropdown", "EventSystem"]),
        ("controller-input.txt", "Controller and native input APIs", ["Gamepad", "InputSystem", "InputAction", "Input.Get", "KeyCode", "InputManager"]),
        ("player-camera.txt", "Player movement and camera APIs", ["Player", "Movement", "Camera", "Sprint", "Jump", "Look"]),
        ("combat-hit-detection.txt", "Combat and hit detection APIs", ["Combat", "Weapon", "Impact", "Damage", "Hit", "Attack", "Melee"]),
        ("avatar-equipment.txt", "Avatar and equipment APIs", ["Avatar", "Equippable", "Equipment", "Renderer", "Character"]),
        ("vehicle.txt", "Vehicle APIs", ["Vehicle", "Drive", "Steer", "Horn", "Indicator"]),
        ("npc-navigation.txt", "NPC and navigation APIs", ["NPC", "NavMesh", "Path", "Employee", "Customer"]),
        ("scene-lifecycle.txt", "Scene lifecycle APIs", ["Scene", "Awake", "Start", "OnEnable", "OnDisable", "OnDestroy"]),
        ("installed-mod-apis.txt", "Installed mod APIs", []),
        ("mod-input-handlers.txt", "Mod-specific input handlers", ["Input", "Key", "Button", "Gamepad", "Controller", "Action", "Hotkey"]),
        ("harmony-patches.txt", "Harmony patch inventory", ["HarmonyPatch", "HarmonyPrefix", "HarmonyPostfix", "HarmonyTranspiler", "HarmonyFinalizer"])
    ];

    public static string Write(ExportDocument document, string outputDirectory)
    {
        MetadataValidator.ThrowIfInvalid(document);
        Directory.CreateDirectory(outputDirectory);
        string jsonPath = Path.Combine(outputDirectory, "api-metadata.json");
        File.WriteAllText(jsonPath, JsonSerializer.Serialize(document, MetadataJson.Options), new UTF8Encoding(false));
        foreach (var report in Reports)
            File.WriteAllText(Path.Combine(outputDirectory, report.FileName),
                BuildReport(document, report.Title, report.Terms), new UTF8Encoding(false));

        string readme = """
            S1CORE API metadata export

            Contents describe static PE/CLI metadata only. The exporter does not load or execute inspected assemblies.
            No DLLs, assets, method bodies, save files, or absolute source paths are included.
            Assembly SHA-256 values identify the inspected files; signatures do not prove runtime behavior.
            See api-metadata.json for the complete structured inventory and the topic reports for compact review.
            reflection-targets.json records exact S1CORE hook signatures for --validate-targets checks.
            """;
        File.WriteAllText(Path.Combine(outputDirectory, "README.txt"), readme, new UTF8Encoding(false));
        using (Stream? manifest = ExportReader.GetDefaultTargetsStream())
        {
            if (manifest == null)
                throw new InvalidDataException("Built-in reflection target manifest was not embedded.");
            using var targetOutput = File.Create(Path.Combine(outputDirectory, "reflection-targets.json"));
            manifest.CopyTo(targetOutput);
        }

        string archivePath = Path.Combine(outputDirectory, "ApiMetadataExport.zip");
        if (File.Exists(archivePath))
            File.Delete(archivePath);
        string[] generatedFiles =
        [
            jsonPath,
            .. Reports.Select(report => Path.Combine(outputDirectory, report.FileName)),
            Path.Combine(outputDirectory, "README.txt"),
            Path.Combine(outputDirectory, "reflection-targets.json")
        ];
        using (ZipArchive archive = ZipFile.Open(archivePath, ZipArchiveMode.Create))
        {
            foreach (string file in generatedFiles.OrderBy(Path.GetFileName, StringComparer.Ordinal))
                archive.CreateEntryFromFile(file, Path.GetFileName(file), CompressionLevel.Optimal);
        }
        return archivePath;
    }

    private static string BuildReport(ExportDocument document, string title, IReadOnlyList<string> terms)
    {
        var output = new StringBuilder();
        output.AppendLine(title);
        output.AppendLine(new string('=', title.Length));
        output.AppendLine($"Inspection mode: {document.InspectionMode}");
        output.AppendLine($"Observed game version: {document.GameVersion ?? "(not detected)"}");
        output.AppendLine($"MelonLoader assembly version: {document.MelonLoaderVersion ?? "(not detected)"}");
        output.AppendLine();

        IEnumerable<AssemblyRecord> assemblies = document.Assemblies;
        if (title == "Installed mod APIs")
            assemblies = assemblies.Where(assembly => assembly.Source is "Mods" or "Plugins" or "UserLibs");
        foreach (AssemblyRecord assembly in assemblies)
        {
            IEnumerable<TypeRecord> types = assembly.Types;
            if (terms.Count > 0)
                types = types.Where(type => ContainsAny(BuildSearchText(type), terms));
            TypeRecord[] matches = types.ToArray();
            if (matches.Length == 0 && title != "Game and dependency inventory")
                continue;
            output.AppendLine($"[{assembly.Source}] {assembly.Name} {assembly.Version} — {assembly.FileName}");
            output.AppendLine($"  SHA-256: {assembly.Sha256}");
            if (title == "Game and dependency inventory")
                output.AppendLine($"  Dependencies: {string.Join("; ", assembly.Dependencies)}");
            foreach (TypeRecord type in matches)
            {
                output.AppendLine($"  {type.Visibility} {type.Kind} {type.FullName}{(type.BaseType == null ? "" : $" : {type.BaseType}")}");
                foreach (MethodRecord method in type.Methods.Where(method =>
                    title != "Mod-specific input handlers" || ContainsAny(MethodText(method), terms)))
                {
                    string flags = (method.IsStatic ? " static" : string.Empty)
                        + (method.IsVirtual ? " virtual" : string.Empty);
                    output.AppendLine($"    {method.Accessibility}{flags} {method.ReturnType} {method.Name}({string.Join(", ", method.ParameterTypes)})");
                    if (method.Attributes.Count > 0)
                        output.AppendLine($"      Attributes: {string.Join(", ", method.Attributes)}");
                }
            }
            output.AppendLine();
        }

        if (title == "Controller and native input APIs" || title == "Harmony patch inventory")
        {
            string[] matchingReferences = document.RelevantReferences
                .Where(reference => title == "Controller and native input APIs"
                    ? ContainsAny($"{reference.DeclaringType}.{reference.Member} {reference.Signature}", terms)
                    : reference.DeclaringType.Contains("Harmony", StringComparison.OrdinalIgnoreCase))
                .Select(reference => $"[{reference.Assembly}] {reference.DeclaringType}.{reference.Member} {reference.Signature}")
                .Distinct(StringComparer.Ordinal).OrderBy(value => value, StringComparer.Ordinal).ToArray();
            output.AppendLine(title == "Controller and native input APIs"
                ? "Relevant referenced members (metadata references; call sites are not inferred):"
                : "Harmony-related referenced members:");
            foreach (string reference in matchingReferences)
                output.AppendLine($"  {reference}");
        }

        if (document.Warnings.Count > 0)
        {
            output.AppendLine();
            output.AppendLine("Warnings:");
            foreach (string warning in document.Warnings)
                output.AppendLine($"  {warning}");
        }
        return output.ToString();
    }

    private static bool ContainsAny(string text, IReadOnlyList<string> terms)
        => terms.Any(term => text.Contains(term, StringComparison.OrdinalIgnoreCase));

    private static string BuildSearchText(TypeRecord type)
        => $"{type.FullName} {type.BaseType} {string.Join(' ', type.Attributes)} "
            + string.Join(' ', type.Methods.Select(MethodText))
            + string.Join(' ', type.Fields.Select(field => $"{field.Name} {field.Type}"))
            + string.Join(' ', type.Properties.Select(property => $"{property.Name} {property.Type}"))
            + string.Join(' ', type.Events.Select(@event => $"{@event.Name} {@event.Type}"));

    private static string MethodText(MethodRecord method)
        => $"{method.Name} {method.ReturnType} {string.Join(' ', method.ParameterTypes)} {string.Join(' ', method.Attributes)}";
}
