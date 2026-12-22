using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using S1Core.ApiMetadataExporter;

const string privateHandler = "PrivateKeyboardHandler";
string fixturePath = Assembly.GetExecutingAssembly().Location;
var document = new MetadataScanner().Scan(new ExportOptions(
    new Dictionary<string, string> { ["Fixture"] = Path.GetDirectoryName(fixturePath)! },
    Path.Combine(Path.GetTempPath(), "s1core-metadata-export-tests"),
    null));
MetadataValidator.ThrowIfInvalid(document);
AssemblyRecord fixture = document.Assemblies.Single(assembly => assembly.Name == "ApiMetadataExporter.Tests");
TypeRecord probe = fixture.Types.Single(type => type.FullName == "ExporterFixture.InputProbe");
Check(probe.Methods.Any(method => method.Name == privateHandler && !method.IsPublic
    && method.ReturnType == "Boolean" && method.ParameterTypes.SequenceEqual(["Int32"])),
    "Private method signatures and access must be captured.");
Check(document.RelevantReferences.Any(reference => reference.DeclaringType == "UnityEngine.Input"
    && reference.Member == "GetKey"),
    "Unity legacy input metadata references must be inventoried.");
TypeRecord patch = fixture.Types.Single(type => type.FullName == "ExporterFixture.PatchProbe");
Check(patch.Attributes.Any(attribute => attribute.StartsWith("HarmonyLib.HarmonyPatchAttribute(", StringComparison.Ordinal)
    && attribute.Contains("ExporterFixture.InputProbe", StringComparison.Ordinal)
    && attribute.Contains("Invoke", StringComparison.Ordinal)),
    "Harmony patch declaration attributes and constructor targets must be captured.");
Check(fixture.Sha256.Length == 64 && fixture.ModuleVersionId != null,
    "Assembly hashes and module IDs must be emitted.");
Check(!JsonSerializer.Serialize(document).Contains(Path.GetDirectoryName(fixturePath)!,
    StringComparison.OrdinalIgnoreCase),
    "Export metadata must not contain absolute source paths.");

string output = Path.Combine(Path.GetTempPath(), $"s1core-metadata-export-tests-{Guid.NewGuid():N}");
try
{
    string archivePath = ExportWriter.Write(document, output);
    Check(MetadataValidator.ValidateFile(archivePath).Count == 0,
        "The generated zip archive must pass standalone validation.");
    using ZipArchive archive = ZipFile.OpenRead(archivePath);
    Check(archive.Entries.Any(entry => entry.Name == "api-metadata.json")
        && archive.Entries.Any(entry => entry.Name == "phone-ui.txt")
        && archive.Entries.All(entry => !entry.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)),
        "The compressed report must contain metadata reports and never contain inspected binaries.");
    using Stream json = archive.GetEntry("api-metadata.json")!.Open();
    using JsonDocument parsed = JsonDocument.Parse(json);
    Check(parsed.RootElement.GetProperty("schemaVersion").GetInt32() == 1,
        "The structured export schema version must be present.");
    Console.WriteLine("API metadata exporter checks passed.");
}
finally
{
    if (Directory.Exists(output))
        Directory.Delete(output, recursive: true);
}

static void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

namespace ExporterFixture
{
    internal static class InputProbe
    {
        private static bool PrivateKeyboardHandler(int key) => UnityEngine.Input.GetKey(key);
        public static bool Invoke(int key) => PrivateKeyboardHandler(key);
    }

    [HarmonyLib.HarmonyPatch(typeof(InputProbe), "Invoke")]
    internal sealed class PatchProbe { }
}

namespace UnityEngine
{
    internal static class Input
    {
        internal static bool GetKey(int key) => key != 0;
    }
}

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class)]
    internal sealed class HarmonyPatchAttribute : Attribute
    {
        public HarmonyPatchAttribute(Type type, string methodName)
        {
            _ = type;
            _ = methodName;
        }
    }
}
