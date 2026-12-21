using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace CompatibilityHelper;

internal static class FirstPersonRendererDiagnostics
{
    private const BindingFlags InstanceMembers =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags StaticMembers =
        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy;
    private const int MaximumRendererReports = 256;
    private static readonly string[] ViewmodelTypeNames =
        { "Il2CppScheduleOne.PlayerScripts.ViewmodelAvatar", "ScheduleOne.PlayerScripts.ViewmodelAvatar" };
    private static readonly string[] PlayerTypeNames =
        { "Il2CppScheduleOne.PlayerScripts.Player", "ScheduleOne.PlayerScripts.Player" };
    private static readonly string[] RendererTypeNames =
        { "Il2CppUnityEngine.Renderer", "UnityEngine.Renderer" };
    private static readonly string[] MeshFilterTypeNames =
        { "Il2CppUnityEngine.MeshFilter", "UnityEngine.MeshFilter" };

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

    internal static void Report(Action<string> log)
    {
        log("First-person renderer inventory started; this diagnostic does not change renderer, collider, or camera state.");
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
        log($"First-person renderer inventory finished: {Math.Min(renderers.Count, MaximumRendererReports)} unique renderers reported from {roots.Count} roots."
            + (renderers.Count > MaximumRendererReports ? $" Output capped at {MaximumRendererReports} renderers." : ""));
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
    {
        MethodInfo? typed = root.GetType().GetMethod(
            "GetComponentsInChildren", InstanceMembers, null, new[] { typeof(Type), typeof(bool) }, null);
        if (typed != null)
            return typed.Invoke(root, new object[] { rendererType, true });

        MethodInfo? generic = root.GetType().GetMethods(InstanceMembers)
            .FirstOrDefault(method => method.Name == "GetComponentsInChildren"
                && method.IsGenericMethodDefinition
                && method.GetParameters() is { Length: 1 } parameters
                && parameters[0].ParameterType == typeof(bool));
        if (generic == null)
            throw new MissingMethodException(root.GetType().FullName, "GetComponentsInChildren(Renderer)");
        return generic.MakeGenericMethod(rendererType).Invoke(root, new object[] { true });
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
