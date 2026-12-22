using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace CompatibilityHelper;

internal static class FirstPersonRendererDiagnostics
{
    private const BindingFlags InstanceMembers =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const int MaximumRendererReports = 256;
    private static readonly string[] ViewmodelTypeNames =
        { "Il2CppScheduleOne.PlayerScripts.ViewmodelAvatar", "ScheduleOne.PlayerScripts.ViewmodelAvatar" };
    private static readonly string[] PlayerTypeNames =
        { "Il2CppScheduleOne.PlayerScripts.Player", "ScheduleOne.PlayerScripts.Player" };
    private static readonly string[] RendererTypeNames =
        { "Il2CppUnityEngine.Renderer", "UnityEngine.Renderer" };
    private static readonly string[] MeshFilterTypeNames =
        { "Il2CppUnityEngine.MeshFilter", "UnityEngine.MeshFilter" };
    private static readonly string[] CameraTypeNames =
        { "Il2CppUnityEngine.Camera", "UnityEngine.Camera" };
    private static readonly string[] TransformTypeNames =
        { "Il2CppUnityEngine.Transform", "UnityEngine.Transform" };

    internal static string FormatRenderer(
        string sources,
        string objectName,
        string rendererType,
        string enabled,
        string active,
        string layer,
        string mesh,
        string bones,
        string bounds)
        => $"sources={sources}; object={objectName}; renderer={rendererType}; enabled={enabled}; active={active}; layer={layer}; mesh={mesh}; bones={bones}; bounds={bounds}";

    internal static string FormatCamera(
        string objectName,
        string enabled,
        string active,
        string layer,
        string cullingMask,
        string depth,
        string cameraType)
        => $"camera={objectName}; enabled={enabled}; active={active}; layer={layer}; cullingMask={cullingMask}; depth={depth}; type={cameraType}";

    internal static string FormatHierarchyObject(string source, string path, string active, string layer)
        => $"hierarchy source={source}; path={path}; active={active}; layer={layer}";

    internal static void Report(Action<string> log)
    {
        log("First-person handoff inventory started; this diagnostic does not change renderer, collider, or camera state.");
        ReportCameras(log);
        var roots = new List<(string Source, object Root)>();

        Type? viewmodelType = FindOptionalType(ViewmodelTypeNames);
        object? viewmodel = viewmodelType == null
            ? null
            : ReadOptional(viewmodelType, null, "Instance", isStatic: true);
        AddRoot(roots, "viewmodel", viewmodel);
        AddRoot(roots, "viewmodel avatar", ReadOptional(viewmodel?.GetType(), viewmodel, "Avatar"));
        AddRoot(roots, "viewmodel parent avatar", ReadOptional(viewmodel?.GetType(), viewmodel, "ParentAvatar"));
        AddRoot(roots, "viewmodel right-hand container", ReadOptional(viewmodel?.GetType(), viewmodel, "RightHandContainer"));

        Type? playerType = FindOptionalType(PlayerTypeNames);
        object? player = playerType == null ? null : ReadOptional(playerType, null, "Local", isStatic: true);
        object? avatar = ReadOptional(player?.GetType(), player, "Avatar");
        AddRoot(roots, "local third-person avatar", avatar);
        AddRoot(roots, "local held item", ReadOptional(avatar?.GetType(), avatar, "CurrentEquippable"));

        if (roots.Count == 0)
        {
            log("No local player or first-person viewmodel roots were available. Check that the game world is loaded.");
            return;
        }

        ReportHierarchy(roots, log);

        Type? rendererType = FindOptionalType(RendererTypeNames);
        if (rendererType == null)
        {
            log("Unity Renderer type was unavailable; no renderer inventory was collected.");
            return;
        }

        var renderers = new Dictionary<int, RendererRecord>();
        foreach (var root in roots)
        {
            try
            {
                foreach (object renderer in Enumerate(FindRenderers(root.Root, rendererType)))
                {
                    int id;
                    try { id = OnFootBodyViewRuntime.GetInstanceId(renderer); }
                    catch { id = RuntimeHelpers.GetHashCode(renderer); }

                    if (!renderers.TryGetValue(id, out RendererRecord? record))
                    {
                        record = new RendererRecord(renderer);
                        renderers.Add(id, record);
                    }
                    record.Sources.Add(root.Source);
                }
            }
            catch (Exception ex)
            {
                log($"Could not inspect {root.Source} ({ex.GetType().Name}: {ex.Message}).");
            }
        }

        int reported = 0;
        foreach (RendererRecord record in renderers.Values)
        {
            if (reported++ >= MaximumRendererReports)
                break;
            log(Describe(record));
        }
        ReportPossibleDuplicateRenderers(renderers.Values, log);
        log($"First-person renderer inventory finished: {Math.Min(renderers.Count, MaximumRendererReports)} unique renderers reported from {roots.Count} roots."
            + (renderers.Count > MaximumRendererReports ? $" Output capped at {MaximumRendererReports} renderers." : ""));
    }

    private static void ReportCameras(Action<string> log)
    {
        Type? cameraType = FindOptionalType(CameraTypeNames);
        object? cameras = ReadOptional(cameraType, null, "allCameras", isStatic: true);
        if (cameras is not IEnumerable enumerable)
        {
            log("Active camera inventory unavailable (Camera.allCameras was not readable).");
            return;
        }

        int count = 0;
        foreach (object? camera in enumerable)
        {
            if (camera == null)
                continue;
            count++;
            object? gameObject = ReadOptional(camera.GetType(), camera, "gameObject");
            log(FormatCamera(
                ReadText(gameObject, "name"),
                ReadText(camera, "enabled"),
                ReadText(gameObject, "activeInHierarchy"),
                ReadText(gameObject, "layer"),
                ReadText(camera, "cullingMask"),
                ReadText(camera, "depth"),
                ReadText(camera, "cameraType")));
        }
        log($"Active camera inventory: {count} cameras reported.");
    }

    private static void ReportHierarchy(
        IEnumerable<(string Source, object Root)> roots,
        Action<string> log)
    {
        Type? transformType = FindOptionalType(TransformTypeNames);
        if (transformType == null)
        {
            log("Avatar/equipment transform inventory unavailable (Unity Transform type was not found).");
            return;
        }

        int count = 0;
        foreach (var root in roots)
        {
            try
            {
                foreach (object transform in Enumerate(FindComponents(root.Root, transformType)))
                {
                    if (count++ >= MaximumRendererReports)
                    {
                        log($"Avatar/equipment hierarchy output capped at {MaximumRendererReports} transforms.");
                        return;
                    }

                    object? gameObject = ReadOptional(transform.GetType(), transform, "gameObject");
                    log(FormatHierarchyObject(
                        root.Source,
                        ReadHierarchyPath(transform),
                        ReadText(gameObject, "activeInHierarchy"),
                        ReadText(gameObject, "layer")));
                }
            }
            catch (Exception ex)
            {
                log($"Could not inspect {root.Source} hierarchy ({ex.GetType().Name}: {ex.Message}).");
            }
        }
        log($"Avatar/equipment hierarchy inventory: {count} transforms reported from {roots.Count()} roots.");
    }

    private static string ReadHierarchyPath(object transform)
    {
        var names = new List<string>();
        var seen = new HashSet<int>();
        object? current = transform;
        while (current != null && names.Count < 32)
        {
            int id;
            try { id = OnFootBodyViewRuntime.GetInstanceId(current); }
            catch { id = RuntimeHelpers.GetHashCode(current); }
            if (!seen.Add(id))
            {
                names.Add("<cycle>");
                break;
            }
            names.Add(ReadText(current, "name"));
            current = ReadOptional(current.GetType(), current, "parent");
        }
        if (current != null && names.Count == 32)
            names.Add("...");
        names.Reverse();
        return string.Join("/", names);
    }

    private static void ReportPossibleDuplicateRenderers(
        IEnumerable<RendererRecord> records,
        Action<string> log)
    {
        var candidates = records
            .Select(record => (Record: record, Signature: RendererSignature(record)))
            .Where(item => item.Signature != null)
            .GroupBy(item => item.Signature, StringComparer.Ordinal)
            .Where(group => group.Select(item => item.Record).Distinct().Count() > 1
                && group.SelectMany(item => item.Record.Sources).Any(source => source.StartsWith("viewmodel", StringComparison.Ordinal))
                && group.SelectMany(item => item.Record.Sources).Any(source => source.StartsWith("local", StringComparison.Ordinal)))
            .ToArray();

        foreach (var group in candidates)
        {
            string objects = string.Join(",", group.Select(item =>
                ReadText(ReadOptional(item.Record.Renderer.GetType(), item.Record.Renderer, "gameObject"), "name")));
            log($"Possible duplicate viewmodel/local-avatar renderer candidate (heuristic only; no objects changed): mesh/bones signature={group.Key}; objects={objects}.");
        }
    }

    private static string? RendererSignature(RendererRecord record)
    {
        object? renderer = record.Renderer;
        object? mesh = ReadOptional(renderer.GetType(), renderer, "sharedMesh");
        object? gameObject = ReadOptional(renderer.GetType(), renderer, "gameObject");
        if (mesh == null && gameObject != null)
        {
            Type? meshFilterType = FindOptionalType(MeshFilterTypeNames);
            object? meshFilter = meshFilterType == null ? null : GetComponent(gameObject, meshFilterType);
            mesh = ReadOptional(meshFilter?.GetType(), meshFilter, "sharedMesh");
        }
        string meshName = ReadText(mesh, "name");
        string bones = ReadNames(ReadOptional(renderer.GetType(), renderer, "bones"), 8);
        return meshName == "unavailable" ? null : $"{meshName}|{bones}";
    }

    private static string Describe(RendererRecord record)
    {
        object renderer = record.Renderer;
        object? gameObject = ReadOptional(renderer.GetType(), renderer, "gameObject");
        object? mesh = ReadOptional(renderer.GetType(), renderer, "sharedMesh");
        if (mesh == null && gameObject != null)
        {
            Type? meshFilterType = FindOptionalType(MeshFilterTypeNames);
            object? meshFilter = meshFilterType == null ? null : GetComponent(gameObject, meshFilterType);
            mesh = ReadOptional(meshFilter?.GetType(), meshFilter, "sharedMesh");
        }

        string bones = ReadNames(ReadOptional(renderer.GetType(), renderer, "bones"), 8);
        return FormatRenderer(
            string.Join(",", record.Sources),
            ReadText(gameObject, "name"),
            renderer.GetType().Name,
            ReadText(renderer, "enabled"),
            ReadText(gameObject, "activeInHierarchy"),
            ReadText(gameObject, "layer"),
            ReadText(mesh, "name"),
            bones,
            ReadText(renderer, "bounds"));
    }

    private static object? GetComponent(object gameObject, Type componentType)
    {
        MethodInfo? method = gameObject.GetType().GetMethod(
            "GetComponent", InstanceMembers, null, new[] { typeof(Type) }, null);
        return method?.Invoke(gameObject, new object[] { componentType });
    }

    private static object? FindRenderers(object root, Type rendererType)
        => FindComponents(root, rendererType);

    private static object? FindComponents(object root, Type componentType)
    {
        MethodInfo? typed = root.GetType().GetMethod(
            "GetComponentsInChildren", InstanceMembers, null, new[] { typeof(Type), typeof(bool) }, null);
        if (typed != null)
            return typed.Invoke(root, new object[] { componentType, true });

        MethodInfo? generic = root.GetType().GetMethods(InstanceMembers)
            .FirstOrDefault(method => method.Name == "GetComponentsInChildren"
                && method.IsGenericMethodDefinition
                && method.GetParameters() is { Length: 1 } parameters
                && parameters[0].ParameterType == typeof(bool));
        if (generic == null)
            throw new MissingMethodException(root.GetType().FullName, "GetComponentsInChildren(Component)");
        return generic.MakeGenericMethod(componentType).Invoke(root, new object[] { true });
    }

    private static IEnumerable<object> Enumerate(object? items)
    {
        if (items is not IEnumerable enumerable)
            throw new InvalidCastException("Renderer components could not be enumerated.");
        foreach (object? item in enumerable)
            if (item != null)
                yield return item;
    }

    private static string ReadNames(object? items, int maximum)
    {
        if (items is not IEnumerable enumerable)
            return "unavailable";
        var names = new List<string>();
        foreach (object? item in enumerable)
        {
            if (item == null)
                continue;
            names.Add(ReadText(item, "name"));
            if (names.Count == maximum)
                break;
        }
        return names.Count == 0 ? "none" : string.Join(",", names);
    }

    private static void AddRoot(List<(string Source, object Root)> roots, string source, object? root)
    {
        if (root != null)
            roots.Add((source, root));
    }

    private static object? ReadOptional(Type? type, object? instance, string name, bool isStatic = false)
    {
        if (type == null)
            return null;
        try { return OnFootBodyViewRuntime.ReadMember(type, instance, name, isStatic); }
        catch { return null; }
    }

    private static string ReadText(object? instance, string member)
        => instance == null ? "unavailable"
            : ReadOptional(instance.GetType(), instance, member)?.ToString() ?? "unavailable";

    private static Type? FindOptionalType(IEnumerable<string> names)
    {
        foreach (string name in names)
        {
            Type? type = Type.GetType(name, throwOnError: false);
            if (type != null)
                return type;
        }
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            foreach (string name in names)
            {
                Type? type = assembly.GetType(name, throwOnError: false);
                if (type != null)
                    return type;
            }
        return null;
    }

    private sealed class RendererRecord
    {
        internal RendererRecord(object renderer) => Renderer = renderer;
        internal object Renderer { get; }
        internal HashSet<string> Sources { get; } = new(StringComparer.Ordinal);
    }
}
