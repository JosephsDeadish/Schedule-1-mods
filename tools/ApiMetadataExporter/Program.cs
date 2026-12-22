namespace S1Core.ApiMetadataExporter;

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            Dictionary<string, string> parsed = ParseArguments(args);
            if (parsed.ContainsKey("help"))
            {
                PrintUsage();
                return 0;
            }
            if (parsed.TryGetValue("validate", out string? metadataPath))
            {
                IReadOnlyList<string> errors = MetadataValidator.ValidateFile(metadataPath);
                foreach (string error in errors)
                    Console.Error.WriteLine(error);
                if (errors.Count != 0)
                    return 1;
                Console.WriteLine("Metadata export structure and assembly hashes are valid.");
                return 0;
            }
            if (parsed.TryGetValue("validate-targets", out string? targetsPath))
            {
                ExportDocument exportedMetadata = ExportReader.Read(targetsPath);
                IReadOnlyList<string> validationErrors = MetadataValidator.ValidateReflectionTargets(
                    exportedMetadata, ExportReader.ReadDefaultTargets());
                foreach (string error in validationErrors)
                    Console.Error.WriteLine(error);
                if (validationErrors.Count != 0)
                    return 1;
                Console.WriteLine($"All {ExportReader.ReadDefaultTargets().Count} recorded S1CORE reflection targets match the exported metadata.");
                Console.WriteLine($"Observed game version: {exportedMetadata.GameVersion ?? "(not detected)"}; MelonLoader: {exportedMetadata.MelonLoaderVersion ?? "(not detected)"}.");
                return 0;
            }

            bool interactive = parsed.ContainsKey("interactive")
                || (args.Length == 0 && !Console.IsInputRedirected);
            string? gameDirectory = parsed.GetValueOrDefault("game-dir") ?? LocateGameDirectory();
            if (interactive && string.IsNullOrWhiteSpace(gameDirectory))
                gameDirectory = PromptDirectory("Schedule I installation directory", null);

            var directories = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["GameAssemblies"] = ResolveDirectory(parsed, "assemblies",
                    Under(gameDirectory, "MelonLoader", "Il2CppAssemblies"), interactive),
                ["MelonLoader"] = ResolveDirectory(parsed, "net6",
                    Under(gameDirectory, "MelonLoader", "net6"), interactive),
                ["Mods"] = ResolveDirectory(parsed, "mods", Under(gameDirectory, "Mods"), interactive),
                ["Plugins"] = ResolveDirectory(parsed, "plugins", Under(gameDirectory, "Plugins"), interactive),
                ["UserLibs"] = ResolveDirectory(parsed, "userlibs", Under(gameDirectory, "UserLibs"), interactive)
            };
            foreach (string key in directories.Where(pair => string.IsNullOrWhiteSpace(pair.Value))
                .Select(pair => pair.Key).ToArray())
                directories.Remove(key);

            string output = parsed.GetValueOrDefault("output")
                ?? Path.Combine(Environment.CurrentDirectory, "ApiMetadataExport");
            var options = new ExportOptions(directories, output, gameDirectory);
            ExportDocument document = new MetadataScanner().Scan(options);
            string archive = ExportWriter.Write(document, output);
            Console.WriteLine($"Inspected {document.Assemblies.Count} managed assemblies.");
            Console.WriteLine($"Created metadata archive: {Path.GetFullPath(archive)}");
            Console.WriteLine("Only metadata and file hashes were exported; source DLLs and absolute input paths were excluded.");
            foreach (string warning in document.Warnings)
                Console.Error.WriteLine($"Warning: {warning}");
            return 0;
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine(ex.Message);
            PrintUsage();
            return 2;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Export failed ({ex.GetType().Name}): {ex.Message}");
            return 1;
        }
    }

    private static string ResolveDirectory(
        IReadOnlyDictionary<string, string> arguments,
        string optionName,
        string? automatic,
        bool interactive)
    {
        if (arguments.TryGetValue(optionName, out string? supplied))
            return Path.GetFullPath(supplied);
        if (interactive)
            return PromptDirectory($"Optional {optionName} directory (press Enter to use the detected path or skip)", automatic);
        if (!string.IsNullOrWhiteSpace(automatic) && Directory.Exists(automatic))
            return Path.GetFullPath(automatic);
        return string.Empty;
    }

    private static string? LocateGameDirectory()
    {
        string? environment = Environment.GetEnvironmentVariable("SCHEDULE1_GAME_DIR");
        if (LooksLikeGameDirectory(environment))
            return Path.GetFullPath(environment!);
        string current = Environment.CurrentDirectory;
        for (DirectoryInfo? directory = new(current); directory != null; directory = directory.Parent)
            if (LooksLikeGameDirectory(directory.FullName))
                return directory.FullName;

        string? steam = Environment.GetEnvironmentVariable("ProgramFiles(x86)");
        if (steam != null)
        {
            string candidate = Path.Combine(steam, "Steam", "steamapps", "common", "Schedule I");
            if (LooksLikeGameDirectory(candidate))
                return candidate;
        }
        return null;
    }

    private static bool LooksLikeGameDirectory(string? directory)
        => !string.IsNullOrWhiteSpace(directory)
            && (Directory.Exists(Path.Combine(directory, "MelonLoader"))
                || Directory.Exists(Path.Combine(directory, "MelonLoader", "Il2CppAssemblies")));

    private static string? Under(string? root, params string[] children)
        => string.IsNullOrWhiteSpace(root) ? null : Path.Combine([root, .. children]);

    private static string PromptDirectory(string label, string? defaultValue)
    {
        Console.Write($"{label}{(defaultValue == null ? "" : $" [{defaultValue}]")}: ");
        string? value = Console.ReadLine();
        return string.IsNullOrWhiteSpace(value) ? defaultValue ?? string.Empty : Path.GetFullPath(value.Trim('"'));
    }

    private static Dictionary<string, string> ParseArguments(string[] args)
    {
        var parsed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (arg is "--help" or "-h")
            {
                parsed["help"] = string.Empty;
                continue;
            }
            if (arg == "--interactive")
            {
                parsed[arg[2..]] = string.Empty;
                continue;
            }
            if (!arg.StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"Unexpected argument: {arg}");
            if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"Expected a value after {arg}.");
            string name = arg[2..];
            if (name is not ("game-dir" or "assemblies" or "net6" or "mods" or "plugins" or "userlibs" or "output" or "validate" or "validate-targets"))
                throw new ArgumentException($"Unknown option: {arg}");
            parsed[name] = args[++i];
        }
        return parsed;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("""
            S1CORE API Metadata Exporter (Windows x64, .NET 8)
            Inspects managed DLL metadata without loading or executing target assemblies.

            Usage:
              S1CORE.ApiMetadataExporter.exe [--interactive] [options]

            Options:
              --game-dir PATH   Schedule I installation directory (also checks SCHEDULE1_GAME_DIR)
              --assemblies PATH MelonLoader/Il2CppAssemblies
              --net6 PATH       MelonLoader/net6
              --mods PATH       Mods
              --plugins PATH    Plugins
              --userlibs PATH   UserLibs
              --output PATH     Output directory (default: ./ApiMetadataExport)
              --validate PATH   Validate api-metadata.json or ApiMetadataExport.zip
              --validate-targets PATH Check known S1CORE Harmony target signatures against the export
              --interactive     Prompt for missing directories

            The output directory contains api-metadata.json, topic reports, and
            ApiMetadataExport.zip. DLLs, assets, method bodies, save data and
            absolute input paths are never copied to the output.
            """);
    }
}
