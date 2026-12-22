using System.Collections;
using System.Reflection;

namespace CompatibilityHelper;

internal sealed class ConditionalRendererVisibility
{
    private readonly List<(Func<bool> IsEnabled, Action<bool> SetEnabled)> renderers = new();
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
                renderers.Add(target);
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
                if (!renderer.IsEnabled())
                    renderer.SetEnabled(true);
            }
            catch
            {
                // A renderer may have been destroyed during an equipment or scene transition.
            }
        }
        renderers.Clear();
        owner = null;
    }
}

internal sealed class LocalHeldItemVisibility
{
    private const BindingFlags InstanceMembers =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly string[] PlayerTypeNames =
        { "Il2CppScheduleOne.PlayerScripts.Player", "ScheduleOne.PlayerScripts.Player" };
    private static readonly string[] RendererTypeNames =
        { "Il2CppUnityEngine.Renderer", "UnityEngine.Renderer" };

    private readonly ConditionalRendererVisibility visibility = new();
    private readonly Action<string> warningLogger;
    private int? currentEquippableId;
    private bool warned;
    private bool failed;

    internal LocalHeldItemVisibility(Action<string> warningLogger) => this.warningLogger = warningLogger;

    internal void Tick(bool enabled)
    {
        if (!enabled || failed)
        {
            Restore();
            return;
        }

        try
        {
            object? equippable = GetCurrentEquippable();
            int? equippableId = equippable == null ? null : OnFootBodyViewRuntime.GetInstanceId(equippable);
            if (equippableId == currentEquippableId)
                return;

            Restore();
            currentEquippableId = equippableId;
            if (equippable == null)
                return;

            Type rendererType = OnFootBodyViewRuntime.FindGameType(RendererTypeNames);
            object? components = FindRenderers(equippable, rendererType);
            var targets = new List<(Func<bool> IsEnabled, Action<bool> SetEnabled)>();
            foreach (object renderer in Enumerate(components))
            {
                PropertyInfo enabledProperty = renderer.GetType().GetProperty("enabled", InstanceMembers)
                    ?? throw new MissingMemberException(renderer.GetType().FullName, "enabled");
                if (enabledProperty.PropertyType != typeof(bool)
                    || enabledProperty.GetMethod == null
                    || enabledProperty.SetMethod == null)
                    throw new MissingMemberException(renderer.GetType().FullName, "writable Boolean enabled");
                targets.Add((
                    () => enabledProperty.GetValue(renderer) is true,
                    value => enabledProperty.SetValue(renderer, value)));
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
            warningLogger($"Duplicate local held-item visibility adjustment stopped ({cause.GetType().Name}: {cause.Message}); attempted renderer rollback; body-view state is unchanged.");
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
        MethodInfo? typed = equippable.GetType().GetMethod("GetComponentsInChildren",
            InstanceMembers, null, new[] { typeof(Type), typeof(bool) }, null);
        if (typed != null)
            return typed.Invoke(equippable, new object[] { rendererType, true });

        MethodInfo? generic = equippable.GetType().GetMethods(InstanceMembers)
            .FirstOrDefault(method => method.Name == "GetComponentsInChildren"
                && method.IsGenericMethodDefinition
                && method.GetParameters() is { Length: 1 } parameters
                && parameters[0].ParameterType == typeof(bool));
        if (generic == null)
            throw new MissingMethodException(equippable.GetType().FullName, "GetComponentsInChildren(Renderer)");
        return generic.MakeGenericMethod(rendererType).Invoke(equippable, new object[] { true });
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
