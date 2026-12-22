using System.Reflection;

namespace CompatibilityHelper;

internal sealed class PhoneHomeNavigation
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    private readonly Type selectableType;
    private readonly Type buttonType;
    private readonly Type scrollRectType;
    private readonly Type? canvasGroupType;
    private readonly Type panelType;
    private readonly Dictionary<(Type, string), MemberInfo?> members = new();
    private readonly Dictionary<(Type, Type), (MethodInfo? Method, object[]? Arguments)> components = new();
    private readonly Dictionary<Type, MethodInfo?> interactable = new();
    private readonly Dictionary<Type, (MethodInfo? Add, MethodInfo? Select)> panelMethods = new();
    private readonly Dictionary<(Type, Type), (MethodInfo? Method, object?[]? Arguments)> parentComponents = new();
    private readonly Dictionary<Type, (MethodInfo? Method, object?[]? Arguments)> childAccessors = new();
    private readonly List<NavigationNode> nodes = new();
    private readonly List<NavigationNode> scannedNodes = new();
    private object? home;
    private object? panel;
    private object? icons;
    private object? assignedScroll;
    private object? rememberedSelection;
    private float rememberedX;
    private float rememberedY;
    private int[] navigationEdges = Array.Empty<int>();

    private readonly record struct NavigationNode(object Selectable, float X, float Y);

    internal PhoneHomeNavigation(Type panelType, Type selectableType, Type buttonType, Type scrollRectType, Type? canvasGroupType = null)
    {
        this.panelType = panelType;
        this.selectableType = selectableType;
        this.buttonType = buttonType;
        this.scrollRectType = scrollRectType;
        this.canvasGroupType = canvasGroupType;
    }

    internal int GraphBuildCount { get; private set; }

    internal void SetHome(object instance, bool active)
    {
        if (!active)
        {
            if (Same(home, instance))
            {
                RememberSelection();
                Clear();
            }
            return;
        }

        Clear();
        home = instance;
        panel = Read(instance, "uiPanel");
        icons = Read(instance, "appIconContainer");
        if (panel == null || !panelType.IsInstanceOfType(panel))
            throw new InvalidOperationException("HomeScreen.uiPanel is not the validated UIContentPanel type.");
        AttachScrollRect();
        RefreshGraphIfChanged();
        int restoreIndex = FindNode(rememberedSelection);
        if (restoreIndex < 0 && rememberedSelection != null && nodes.Count > 0)
        {
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < nodes.Count; i++)
            {
                float dx = nodes[i].X - rememberedX, dy = nodes[i].Y - rememberedY;
                float distance = dx * dx + dy * dy;
                if (distance < nearest)
                {
                    nearest = distance;
                    restoreIndex = i;
                }
            }
        }
        if (restoreIndex >= 0)
            SelectIndex(restoreIndex);
        else if (Read(panel, "CurrentSelectedSelectable") == null && nodes.Count > 0)
            SelectIndex(0);
    }

    private void RememberSelection()
    {
        object? selected = Read(panel, "CurrentSelectedSelectable");
        int index = FindNode(selected);
        if (index < 0)
            return;
        rememberedSelection = nodes[index].Selectable;
        rememberedX = nodes[index].X;
        rememberedY = nodes[index].Y;
    }

    internal void Clear()
    {
        if (assignedScroll != null && Same(Read(panel, "scrollRect"), assignedScroll))
            Write(panel, "scrollRect", null);
        home = panel = icons = assignedScroll = null;
        nodes.Clear();
        scannedNodes.Clear();
        navigationEdges = Array.Empty<int>();
    }

    private void AttachScrollRect()
    {
        if (icons == null || panel == null || Read(panel, "scrollRect") != null)
            return;
        var key = (icons.GetType(), scrollRectType);
        if (!parentComponents.TryGetValue(key, out var accessor))
        {
            MethodInfo? method = key.Item1.GetMethod("GetComponentInParent", Members,
                null, new[] { typeof(Type) }, null);
            object?[]? arguments = method == null ? null : new object?[] { scrollRectType };
            if (method == null)
            {
                MethodInfo? generic = key.Item1.GetMethods(Members).FirstOrDefault(m =>
                    m.Name == "GetComponentInParent" && m.IsGenericMethodDefinition
                    && m.GetGenericArguments().Length == 1 && m.GetParameters().Length == 0);
                method = generic?.MakeGenericMethod(scrollRectType);
            }
            parentComponents[key] = accessor = (method, arguments);
        }
        object? scroll = accessor.Method?.Invoke(icons, accessor.Arguments);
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

        object? current = Read(panel, "CurrentSelectedSelectable");
        int previousIndex = FindNode(current);
        float previousX = previousIndex >= 0 ? nodes[previousIndex].X : 0;
        float previousY = previousIndex >= 0 ? nodes[previousIndex].Y : 0;
        RefreshGraphIfChanged();
        int currentIndex = FindNode(current);
        if (currentIndex < 0 && nodes.Count > 0)
        {
            int replacement = 0;
            if (previousIndex >= 0)
            {
                float nearest = float.PositiveInfinity;
                for (int i = 0; i < nodes.Count; i++)
                {
                    float dx = nodes[i].X - previousX, dy = nodes[i].Y - previousY;
                    float distance = dx * dx + dy * dy;
                    if (distance < nearest)
                    {
                        nearest = distance;
                        replacement = i;
                    }
                }
            }
            if (!SelectIndex(replacement))
                return false;
            moved = true;
            return true;
        }
        if (current == null)
            return false;
        if (currentIndex < 0)
            return false;

        bool horizontal = Math.Abs(x) > Math.Abs(y);
        int directionIndex = horizontal ? (x < 0 ? 0 : 1) : (y > 0 ? 2 : 3);
        int targetIndex = navigationEdges[currentIndex * 4 + directionIndex];
        if (targetIndex < 0 || targetIndex >= nodes.Count)
            return true;
        if (!SelectIndex(targetIndex))
            return false;
        moved = true;
        return true;
    }

    private bool SelectIndex(int index)
    {
        if (panel == null || index < 0 || index >= nodes.Count)
            return false;
        MethodInfo? select = PanelMethods(panel).Select;
        if (select == null)
            return false;
        select.Invoke(panel, new[] { nodes[index].Selectable, (object)true });
        return true;
    }

    private int FindNode(object? selectable)
    {
        if (selectable == null)
            return -1;
        for (int i = 0; i < nodes.Count; i++)
            if (Same(nodes[i].Selectable, selectable))
                return i;
        return -1;
    }

    private void RefreshGraphIfChanged()
    {
        scannedNodes.Clear();
        if (icons == null || panel == null)
            return;
        int count = Read(icons, "childCount") is int n ? n : 0;
        for (int i = 0; i < count; i++)
        {
            object? child = GetChild(icons, i);
            object? selectable = Component(child, selectableType);
            if (!Eligible(child, selectable, false))
                continue;
            if (Read(selectable, "ParentPanel") == null)
                PanelMethods(panel).Add?.Invoke(panel, new[] { selectable });
            if (!Eligible(child, selectable, true))
                continue;
            object? position = Read(child, "localPosition");
            if (position == null)
                continue;
            float x = Number(position, "x"), y = Number(position, "y");
            if (float.IsFinite(x) && float.IsFinite(y))
                scannedNodes.Add(new NavigationNode(selectable!, x, y));
        }

        bool changed = nodes.Count != scannedNodes.Count;
        if (!changed)
            for (int i = 0; i < nodes.Count; i++)
                if (!Same(nodes[i].Selectable, scannedNodes[i].Selectable)
                    || nodes[i].X != scannedNodes[i].X || nodes[i].Y != scannedNodes[i].Y)
                {
                    changed = true;
                    break;
                }
        if (!changed)
            return;

        nodes.Clear();
        nodes.AddRange(scannedNodes);
        GraphBuildCount++;
        navigationEdges = new int[nodes.Count * 4];
        Array.Fill(navigationEdges, -1);
        for (int i = 0; i < nodes.Count; i++)
        {
            for (int j = 0; j < nodes.Count; j++)
            {
                if (i == j)
                    continue;
                float dx = nodes[j].X - nodes[i].X;
                float dy = nodes[j].Y - nodes[i].Y;
                SetNearest(i, j, dx, dy, 0, -1);
                SetNearest(i, j, dx, dy, 1, 1);
                SetNearest(i, j, dx, dy, 2, 1, vertical: true);
                SetNearest(i, j, dx, dy, 3, -1, vertical: true);
            }
        }
        for (int i = 0; i < nodes.Count; i++)
        {
            if (nodes.Count < 2)
                break;
            int next = (i + 1) % nodes.Count;
            int previous = (i + nodes.Count - 1) % nodes.Count;
            if (navigationEdges[i * 4] < 0) navigationEdges[i * 4] = previous;
            if (navigationEdges[i * 4 + 1] < 0) navigationEdges[i * 4 + 1] = next;
            if (navigationEdges[i * 4 + 2] < 0) navigationEdges[i * 4 + 2] = previous;
            if (navigationEdges[i * 4 + 3] < 0) navigationEdges[i * 4 + 3] = next;
        }
    }

    private void SetNearest(int source, int target, float dx, float dy, int direction, int sign, bool vertical = false)
    {
        float forward = (vertical ? dy : dx) * sign;
        float lateral = vertical ? dx : dy;
        if (!float.IsFinite(forward) || !float.IsFinite(lateral) || forward <= 0.001f
            || Math.Abs(lateral) > forward * 0.5f)
            return;
        int index = source * 4 + direction;
        int current = navigationEdges[index];
        if (current < 0)
        {
            navigationEdges[index] = target;
            return;
        }
        float currentForward = vertical
            ? Math.Abs(nodes[current].Y - nodes[source].Y)
            : Math.Abs(nodes[current].X - nodes[source].X);
        float currentLateral = vertical
            ? Math.Abs(nodes[current].X - nodes[source].X)
            : Math.Abs(nodes[current].Y - nodes[source].Y);
        if (forward < currentForward || (forward == currentForward && Math.Abs(lateral) < currentLateral))
            navigationEdges[index] = target;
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
        if (canvasGroupType != null)
        {
            object? transform = Read(child, "transform");
            while (transform != null)
            {
                object? group = Component(transform, canvasGroupType);
                if (group != null && (Number(group, "alpha") <= 0
                    || Read(group, "interactable") is false))
                    return false;
                transform = Read(transform, "parent");
            }
        }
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
        if (!childAccessors.TryGetValue(type, out var accessor))
        {
            MethodInfo? method = type.GetMethod("GetChild", Members, null, new[] { typeof(int) }, null);
            object?[]? arguments = method == null ? null : new object?[] { 0 };
            childAccessors[type] = accessor = (method, arguments);
        }
        if (accessor.Arguments != null)
            accessor.Arguments[0] = index;
        return accessor.Method?.Invoke(parent, accessor.Arguments);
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
