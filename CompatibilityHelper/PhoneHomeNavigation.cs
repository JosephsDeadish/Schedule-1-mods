using System.Reflection;

namespace CompatibilityHelper;

internal sealed class PhoneHomeNavigation
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    private readonly Type selectableType;
    private readonly Type buttonType;
    private readonly Type scrollRectType;
    private readonly Dictionary<(Type, string), MemberInfo?> members = new();
    private readonly Dictionary<(Type, Type), (MethodInfo? Method, object[]? Arguments)> components = new();
    private readonly Dictionary<Type, MethodInfo?> children = new();
    private readonly Dictionary<Type, MethodInfo?> interactable = new();
    private readonly Dictionary<Type, (MethodInfo? Add, MethodInfo? Select)> panelMethods = new();
    private readonly Dictionary<(Type, Type), MethodInfo?> parentComponents = new();
    private object? home;
    private object? panel;
    private object? icons;
    private object? assignedScroll;

    internal PhoneHomeNavigation(Type selectableType, Type buttonType, Type scrollRectType)
    {
        this.selectableType = selectableType;
        this.buttonType = buttonType;
        this.scrollRectType = scrollRectType;
    }

    internal void SetHome(object instance, bool active)
    {
        if (!active)
        {
            if (Same(home, instance))
                Clear();
            return;
        }

        Clear();
        home = instance;
        panel = Read(instance, "uiPanel");
        icons = Read(instance, "appIconContainer");
        AttachScrollRect();
        RegisterIcons();
    }

    internal void Clear()
    {
        if (assignedScroll != null && Same(Read(panel, "scrollRect"), assignedScroll))
            Write(panel, "scrollRect", null);
        home = panel = icons = assignedScroll = null;
    }

    private void AttachScrollRect()
    {
        if (icons == null || panel == null || Read(panel, "scrollRect") != null)
            return;
        var key = (icons.GetType(), scrollRectType);
        if (!parentComponents.TryGetValue(key, out MethodInfo? method))
        {
            MethodInfo? generic = key.Item1.GetMethods(Members).FirstOrDefault(m =>
                m.Name == "GetComponentInParent" && m.IsGenericMethodDefinition
                && m.GetGenericArguments().Length == 1 && m.GetParameters().Length == 0);
            parentComponents[key] = method = generic?.MakeGenericMethod(scrollRectType);
        }
        object? scroll = method?.Invoke(icons, null);
        if (scroll != null && Write(panel, "scrollRect", scroll))
            assignedScroll = scroll;
    }

    internal bool TryNavigate(object candidatePanel, object direction, out bool moved)
    {
        moved = false;
        if (panel == null || icons == null || !Same(panel, candidatePanel))
            return false;
        float x = Number(direction, "x"), y = Number(direction, "y");
        if (!float.IsFinite(x) || !float.IsFinite(y) || (x == 0 && y == 0))
            return false;

        RegisterIcons();
        object? current = Read(panel, "CurrentSelectedSelectable");
        if (current == null)
            return false;
        int count = Read(icons, "childCount") is int n ? n : 0;
        object? currentPosition = null;
        for (int i = 0; i < count; i++)
        {
            object? child = GetChild(icons, i);
            if (Same(current, Component(child, selectableType)) && Eligible(child, current, true))
            {
                currentPosition = Read(child, "localPosition");
                break;
            }
        }
        if (currentPosition == null)
            return false;

        bool horizontal = Math.Abs(x) > Math.Abs(y);
        float sign = horizontal ? Math.Sign(x) : Math.Sign(y);
        float cx = Number(currentPosition, "x"), cy = Number(currentPosition, "y");
        object? best = null;
        float bestForward = float.PositiveInfinity;
        float bestLateral = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            object? child = GetChild(icons, i);
            object? selectable = Component(child, selectableType);
            if (!Eligible(child, selectable, true) || Same(current, selectable))
                continue;
            object? pos = Read(child, "localPosition");
            if (pos == null)
                continue;
            float dx = Number(pos, "x") - cx, dy = Number(pos, "y") - cy;
            float forward = (horizontal ? dx : dy) * sign;
            float lateral = horizontal ? dy : dx;
            if (!float.IsFinite(forward) || !float.IsFinite(lateral) || forward <= 0.001f
                || Math.Abs(lateral) > forward * 0.5f)
                continue;
            float offset = Math.Abs(lateral);
            if (forward < bestForward || (forward == bestForward && offset < bestLateral))
            {
                bestForward = forward;
                bestLateral = offset;
                best = selectable;
            }
        }

        if (best == null)
            return true;
        MethodInfo? select = PanelMethods(panel).Select;
        if (select == null)
            return false;
        select.Invoke(panel, new[] { best, (object)true });
        moved = true;
        return true;
    }

    private void RegisterIcons()
    {
        if (icons == null || panel == null)
            return;
        MethodInfo? add = PanelMethods(panel).Add;
        if (add == null)
            return;
        int count = Read(icons, "childCount") is int n ? n : 0;
        for (int i = 0; i < count; i++)
        {
            object? child = GetChild(icons, i);
            object? selectable = Component(child, selectableType);
            if (!Eligible(child, selectable, false) || Read(selectable, "ParentPanel") != null)
                continue;
            add.Invoke(panel, new[] { selectable });
        }
    }

    private bool Eligible(object? child, object? selectable, bool requireRegistered)
    {
        if (child == null || selectable == null
            || Read(selectable, "isActiveAndEnabled") is not true
            || Read(Read(child, "gameObject"), "activeInHierarchy") is not true)
            return false;
        object? parent = Read(selectable, "ParentPanel");
        if (parent != null && !Same(parent, panel))
            return false;
        if (requireRegistered && (parent == null || Read(selectable, "CanBeSelected") is not true))
            return false;
        object? button = Component(child, buttonType);
        if (button == null)
            return false;
        Type type = button.GetType();
        if (!interactable.TryGetValue(type, out MethodInfo? method))
            interactable[type] = method = type.GetMethod("IsInteractable", Members, null, Type.EmptyTypes, null);
        return method?.Invoke(button, null) is true;
    }

    private (MethodInfo? Add, MethodInfo? Select) PanelMethods(object target)
    {
        Type type = target.GetType();
        if (!panelMethods.TryGetValue(type, out var result))
            panelMethods[type] = result = (
                type.GetMethod("AddSelectable", Members, null, new[] { selectableType }, null),
                type.GetMethod("SelectSelectable", Members, null, new[] { selectableType, typeof(bool) }, null));
        return result;
    }

    private object? GetChild(object parent, int index)
    {
        Type type = parent.GetType();
        if (!children.TryGetValue(type, out MethodInfo? method))
            children[type] = method = type.GetMethod("GetChild", Members, null, new[] { typeof(int) }, null);
        return method?.Invoke(parent, new object[] { index });
    }

    private object? Component(object? target, Type component)
    {
        if (target == null)
            return null;
        var key = (target.GetType(), component);
        if (!components.TryGetValue(key, out var accessor))
        {
            MethodInfo? method = key.Item1.GetMethod("GetComponent", Members, null, new[] { typeof(Type) }, null);
            object[]? arguments = method == null ? null : new object[] { component };
            if (method == null)
            {
                MethodInfo? generic = key.Item1.GetMethods(Members).FirstOrDefault(m =>
                    m.Name == "GetComponent" && m.IsGenericMethodDefinition
                    && m.GetGenericArguments().Length == 1 && m.GetParameters().Length == 0);
                method = generic?.MakeGenericMethod(component);
            }
            components[key] = accessor = (method, arguments);
        }
        return accessor.Method?.Invoke(target, accessor.Arguments);
    }

    private object? Read(object? target, string name)
    {
        if (target == null)
            return null;
        var key = (target.GetType(), name);
        if (!members.TryGetValue(key, out MemberInfo? member))
        {
            Type? type = key.Item1;
            while (type != null && member == null)
            {
                member = (MemberInfo?)type.GetProperty(name, Members | BindingFlags.DeclaredOnly)
                    ?? type.GetField(name, Members | BindingFlags.DeclaredOnly);
                type = type.BaseType;
            }

            members[key] = member;
        }
        return member switch
        {
            PropertyInfo property => property.GetValue(target),
            FieldInfo field => field.GetValue(target),
            _ => null
        };
    }

    private bool Write(object? target, string name, object? value)
    {
        if (target == null)
            return false;
        Read(target, name);
        MemberInfo? member = members[(target.GetType(), name)];
        if (member is PropertyInfo { CanWrite: true } property)
            property.SetValue(target, value);
        else if (member is FieldInfo field)
            field.SetValue(target, value);
        else
            return false;
        return true;
    }

    private float Number(object? value, string name) => Read(value, name) is float n ? n : 0;

    private static bool Same(object? left, object? right)
        => left != null && right != null && left.Equals(right);
}
