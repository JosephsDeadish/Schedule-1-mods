using System.Reflection;

namespace CompatibilityHelper;

internal sealed class NestedScrollToSelection
{
    private const BindingFlags InstanceMembers = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    private readonly Type scrollRectType;
    private readonly Type vector3Type;
    private readonly Type rectTransformType;
    private readonly Dictionary<(Type, string), MemberInfo?> members = new();
    private readonly Dictionary<Type, MethodInfo?> worldCorners = new();
    private readonly Dictionary<Type, MethodInfo?> inverseTransformPoint = new();
    private readonly Dictionary<(Type, Type), (MethodInfo? Method, object?[]? Arguments)> components = new();
    private readonly Dictionary<(Type, string), PropertyInfo?> properties = new();
    private readonly Dictionary<(Type, string), MemberInfo?> numericMembers = new();
    private object? lastSelection;
    private bool processingSelection;

    internal NestedScrollToSelection(Type scrollRectType, Type vector3Type, Type rectTransformType)
    {
        this.scrollRectType = scrollRectType;
        this.vector3Type = vector3Type;
        this.rectTransformType = rectTransformType;
    }

    internal void OnSelected(object selectable)
    {
        if (processingSelection || Same(lastSelection, selectable))
            return;
        lastSelection = selectable;
        processingSelection = true;
        try
        {
            object? transform = Read(selectable, "transform");
            object? rectTransform = Component(transform, rectTransformType);
            if (transform == null || rectTransform == null)
                return;
            while (transform != null)
            {
                object? scroll = Component(transform, scrollRectType);
                if (scroll != null && Read(scroll, "isActiveAndEnabled") is true
                    && Read(Read(scroll, "gameObject"), "activeInHierarchy") is true)
                    TryScroll(scroll, rectTransform);
                transform = Read(transform, "parent");
            }
        }
        finally
        {
            processingSelection = false;
        }
    }

    private void TryScroll(object scroll, object selectedRect)
    {
        object? viewport = Read(scroll, "viewport");
        object? content = Read(scroll, "content");
        if (viewport == null || content == null)
            return;
        Array selectedCorners = GetWorldCorners(selectedRect);
        Array contentCorners = GetWorldCorners(content);
        object[] localSelection = InverseCorners(viewport, selectedCorners);
        object[] localContent = InverseCorners(viewport, contentCorners);
        Bounds4 selectedBounds = Measure(localSelection);
        Bounds4 contentBounds = Measure(localContent);

        object? viewportRect = Read(viewport, "rect");
        if (viewportRect == null)
            return;
        float viewMinX = Number(viewportRect, "xMin"), viewMaxX = Number(viewportRect, "xMax");
        float viewMinY = Number(viewportRect, "yMin"), viewMaxY = Number(viewportRect, "yMax");
        float deltaX = VisibilityDelta(selectedBounds.MinX, selectedBounds.MaxX, viewMinX, viewMaxX);
        float deltaY = VisibilityDelta(selectedBounds.MinY, selectedBounds.MaxY, viewMinY, viewMaxY);
        bool horizontal = Read(scroll, "horizontal") is true;
        bool vertical = Read(scroll, "vertical") is true;
        float rangeX = contentBounds.MaxX - contentBounds.MinX - (viewMaxX - viewMinX);
        float rangeY = contentBounds.MaxY - contentBounds.MinY - (viewMaxY - viewMinY);
        PropertyInfo? horizontalPosition = GetProperty(scroll.GetType(), "horizontalNormalizedPosition");
        PropertyInfo? verticalPosition = GetProperty(scroll.GetType(), "verticalNormalizedPosition");
        if (horizontal && rangeX > 0.01f && Math.Abs(deltaX) > 0.01f
            && horizontalPosition?.CanRead == true && horizontalPosition.CanWrite
            && horizontalPosition.GetValue(scroll) is float x)
            horizontalPosition.SetValue(scroll, Math.Clamp(x - deltaX / rangeX, 0, 1));
        if (vertical && rangeY > 0.01f && Math.Abs(deltaY) > 0.01f
            && verticalPosition?.CanRead == true && verticalPosition.CanWrite
            && verticalPosition.GetValue(scroll) is float y)
            verticalPosition.SetValue(scroll, Math.Clamp(y - deltaY / rangeY, 0, 1));
    }

    private Bounds4 Measure(object[] corners)
    {
        float minX = float.PositiveInfinity, minY = float.PositiveInfinity;
        float maxX = float.NegativeInfinity, maxY = float.NegativeInfinity;
        for (int i = 0; i < corners.Length; i++)
        {
            float x = Number(corners[i], "x"), y = Number(corners[i], "y");
            minX = Math.Min(minX, x);
            maxX = Math.Max(maxX, x);
            minY = Math.Min(minY, y);
            maxY = Math.Max(maxY, y);
        }
        return new Bounds4(minX, maxX, minY, maxY);
    }

    private readonly record struct Bounds4(float MinX, float MaxX, float MinY, float MaxY);

    private static float VisibilityDelta(float min, float max, float viewMin, float viewMax)
    {
        if (min < viewMin)
            return viewMin - min;
        if (max > viewMax)
            return viewMax - max;
        return 0;
    }

    private Array GetWorldCorners(object rect)
    {
        Type vectorArrayType = vector3Type.MakeArrayType();
        Array corners = Array.CreateInstance(vector3Type, 4);
        Type type = rect.GetType();
        if (!worldCorners.TryGetValue(type, out MethodInfo? method))
            worldCorners[type] = method = type.GetMethod("GetWorldCorners", InstanceMembers,
                null, new[] { vectorArrayType }, null);
        method?.Invoke(rect, new object[] { corners });
        return corners;
    }

    private object[] InverseCorners(object viewport, Array corners)
    {
        object[] result = new object[corners.Length];
        Type type = viewport.GetType();
        if (!inverseTransformPoint.TryGetValue(type, out MethodInfo? method))
            inverseTransformPoint[type] = method = type.GetMethod("InverseTransformPoint", InstanceMembers,
                null, new[] { vector3Type }, null);
        for (int i = 0; i < corners.Length; i++)
            result[i] = method?.Invoke(viewport, new[] { corners.GetValue(i)! })!;
        return result;
    }

    private object? Component(object? target, Type? componentType)
    {
        if (target == null || componentType == null)
            return null;
        var key = (target.GetType(), componentType);
        if (!components.TryGetValue(key, out var accessor))
        {
            MethodInfo? method = key.Item1.GetMethod("GetComponent", InstanceMembers,
                null, new[] { typeof(Type) }, null);
            object?[]? arguments = method == null ? null : new object?[] { componentType };
            if (method == null)
            {
                MethodInfo? generic = key.Item1.GetMethods(InstanceMembers).FirstOrDefault(candidate =>
                    candidate.Name == "GetComponent" && candidate.IsGenericMethodDefinition
                    && candidate.GetParameters().Length == 0);
                method = generic?.MakeGenericMethod(componentType);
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
                member = (MemberInfo?)type.GetProperty(name, InstanceMembers | BindingFlags.DeclaredOnly)
                    ?? type.GetField(name, InstanceMembers | BindingFlags.DeclaredOnly);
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

    private PropertyInfo? GetProperty(Type type, string name)
    {
        var key = (type, name);
        if (!properties.TryGetValue(key, out PropertyInfo? property))
        {
            Type? current = type;
            while (current != null && property == null)
            {
                property = current.GetProperty(name, InstanceMembers | BindingFlags.DeclaredOnly);
                current = current.BaseType;
            }
            properties[key] = property;
        }
        return property;
    }

    private float Number(object? value, string name)
    {
        if (value == null)
            return 0;
        var key = (value.GetType(), name);
        if (!numericMembers.TryGetValue(key, out MemberInfo? member))
        {
            Type? type = key.Item1;
            while (type != null && member == null)
            {
                member = (MemberInfo?)type.GetProperty(name, InstanceMembers | BindingFlags.DeclaredOnly)
                    ?? type.GetField(name, InstanceMembers | BindingFlags.DeclaredOnly);
                type = type.BaseType;
            }
            numericMembers[key] = member;
        }
        object? result = member switch
        {
            PropertyInfo property => property.GetValue(value),
            FieldInfo field => field.GetValue(value),
            _ => null
        };
        return result is float number ? number : 0;
    }

    private static bool Same(object? first, object? second)
        => first != null && second != null && first.Equals(second);

}
