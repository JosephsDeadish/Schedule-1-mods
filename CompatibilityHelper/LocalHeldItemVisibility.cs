using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;

namespace CompatibilityHelper;

internal static class LocalHeldItemVisibilityPolicy
{
    internal static bool ShouldBeActive(bool featureEnabled, bool bodyViewApplied)
        => featureEnabled && bodyViewApplied;
}

internal sealed class ConditionalRendererVisibility
{
    private readonly List<OwnedRendererState> renderers = new();
    private object? owner;

    internal bool IsOwned => owner != null;

    internal void Apply(
        object newOwner,
        IEnumerable<(Func<bool> IsEnabled, Action<bool> SetEnabled)> targets)
    {
        Restore();
        owner = newOwner;
        try
        {
            foreach (var target in targets)
            {
                if (!target.IsEnabled())
                    continue;
                renderers.Add(new OwnedRendererState(target.IsEnabled, target.SetEnabled, target.IsEnabled()));
                target.SetEnabled(false);
            }
        }
        catch
        {
            Restore();
            throw;
        }
    }

    internal void Restore()
    {
        foreach (var renderer in renderers)
        {
            try
            {
                bool current = renderer.IsEnabled();
                if (current == false && renderer.ValueBeforeOwnership)
                    renderer.SetEnabled(true);
            }
            catch
            {
                // A renderer may have been destroyed or replaced during an equipment or scene transition.
            }
        }
        renderers.Clear();
        owner = null;
    }

    private readonly record struct OwnedRendererState(
        Func<bool> IsEnabled,
        Action<bool> SetEnabled,
        bool ValueBeforeOwnership);
}

internal sealed class LocalHeldItemVisibility
{
    private const BindingFlags InstanceMembers =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly string[] PlayerTypeNames =
        { "Il2CppScheduleOne.PlayerScripts.Player", "ScheduleOne.PlayerScripts.Player" };
    private static readonly string[] RendererTypeNames =
        { "Il2CppUnityEngine.Renderer", "UnityEngine.Renderer" };
    private static readonly ConcurrentDictionary<Type, PropertyInfo> EnabledProperties = new();
    private static readonly ConcurrentDictionary<(Type Equippable, Type Renderer), MethodInfo>
        RendererComponentMethods = new();

    private readonly ConditionalRendererVisibility visibility = new();
    private readonly Action<string> warningLogger;
    private int? currentEquippableId;
    private bool warned;
    private bool failed;
    private string currentReflectionOperation = "Lifecycle check";

    internal LocalHeldItemVisibility(Action<string> warningLogger) => this.warningLogger = warningLogger;

    internal void Tick(bool enabled, bool bodyViewApplied)
    {
        if (!LocalHeldItemVisibilityPolicy.ShouldBeActive(enabled, bodyViewApplied) || failed)
        {
            Restore();
            return;
        }

        try
        {
            currentReflectionOperation = "Static property PlayerScripts.Player.Local";
            object? equippable = GetCurrentEquippable();
            currentReflectionOperation = "Object lifetime Equippable.InstanceID";
            int? equippableId = equippable == null ? null : OnFootBodyViewRuntime.GetInstanceId(equippable);
            if (equippableId == currentEquippableId)
                return;

            Restore();
            currentEquippableId = equippableId;
            if (equippable == null)
                return;

            currentReflectionOperation = "Type lookup UnityEngine.Renderer";
            Type rendererType = OnFootBodyViewRuntime.FindGameType(RendererTypeNames);
            currentReflectionOperation = "Method GetComponentsInChildren(Transform/Renderer)";
            object? components = FindRenderers(equippable, rendererType);
            var targets = new List<(Func<bool> IsEnabled, Action<bool> SetEnabled)>();
            foreach (object renderer in Enumerate(components))
            {
                currentReflectionOperation = $"Property {renderer.GetType().FullName}.enabled Get/Set";
                PropertyInfo enabledProperty = EnabledProperties.GetOrAdd(
                    renderer.GetType(), ResolveEnabledProperty);
                targets.Add((() =>
                {
                    currentReflectionOperation = $"Property {renderer.GetType().FullName}.enabled Get";
                    return enabledProperty.GetValue(renderer) is true;
                }, value =>
                {
                    currentReflectionOperation = $"Property {renderer.GetType().FullName}.enabled Set({value})";
                    enabledProperty.SetValue(renderer, value);
                }));
            }
            visibility.Apply(equippable, targets);
        }
        catch (Exception ex)
        {
            failed = true;
            Restore();
            if (warned)
                return;
            warned = true;
            Exception cause = ex is TargetInvocationException && ex.InnerException != null
                ? ex.GetBaseException() : ex;
            warningLogger($"Duplicate local held-item visibility adjustment stopped at {currentReflectionOperation} ({ex.GetType().Name} -> {cause.GetType().Name}: {cause.Message}); attempted owned renderer rollback; body-view state is unchanged.");
        }
    }

    internal void Restore()
    {
        visibility.Restore();
        currentEquippableId = null;
    }

    private static object? GetCurrentEquippable()
    {
        Type playerType = OnFootBodyViewRuntime.FindGameType(PlayerTypeNames);
        object? player = OnFootBodyViewRuntime.ReadMember(playerType, null, "Local", isStatic: true);
        if (player == null)
            return null;
        object? avatar = OnFootBodyViewRuntime.ReadMember(player.GetType(), player, "Avatar", isStatic: false);
        return avatar == null ? null
            : OnFootBodyViewRuntime.ReadMember(avatar.GetType(), avatar, "CurrentEquippable", isStatic: false);
    }

    private static object? FindRenderers(object equippable, Type rendererType)
    {
        MethodInfo method = RendererComponentMethods.GetOrAdd(
            (equippable.GetType(), rendererType),
            key => ResolveRendererComponentMethod(key.Equippable, key.Renderer));
        object[] arguments = method.GetParameters().Length == 2
            ? new object[] { rendererType, true }
            : new object[] { true };
        return method.Invoke(equippable, arguments);
    }

    private static MethodInfo ResolveRendererComponentMethod(Type equippableType, Type rendererType)
    {
        MethodInfo? typed = equippableType.GetMethod("GetComponentsInChildren",
            InstanceMembers, null, new[] { typeof(Type), typeof(bool) }, null);
        if (typed != null)
            return typed;

        MethodInfo? generic = equippableType.GetMethods(InstanceMembers)
            .FirstOrDefault(method => method.Name == "GetComponentsInChildren"
                && method.IsGenericMethodDefinition
                && method.GetParameters() is { Length: 1 } parameters
                && parameters[0].ParameterType == typeof(bool));
        return generic?.MakeGenericMethod(rendererType)
            ?? throw new MissingMethodException(equippableType.FullName, "GetComponentsInChildren(Renderer)");
    }

    private static PropertyInfo ResolveEnabledProperty(Type type)
    {
        PropertyInfo property = type.GetProperty("enabled", InstanceMembers)
            ?? throw new MissingMemberException(type.FullName, "enabled");
        if (property.PropertyType != typeof(bool)
            || property.GetMethod == null
            || property.SetMethod == null)
            throw new MissingMemberException(type.FullName, "writable Boolean enabled");
        return property;
    }

    private static IEnumerable<object> Enumerate(object? items)
    {
        if (items is not IEnumerable enumerable)
            throw new InvalidCastException("Equippable renderers could not be enumerated.");
        foreach (object? item in enumerable)
            if (item != null)
                yield return item;
    }
}
