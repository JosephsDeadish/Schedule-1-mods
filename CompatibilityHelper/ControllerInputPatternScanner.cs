using System.Reflection;
using System.Reflection.Emit;

namespace CompatibilityHelper;

internal readonly record struct ControllerInputFinding(
    string Owner,
    string TypeName,
    string MethodName,
    string Pattern);

internal sealed class ControllerPatternScanComplete { }

internal static class ControllerInputPatternScanner
{
    private static readonly IReadOnlyDictionary<short, OpCode> OpCodesByValue =
        typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.FieldType == typeof(OpCode))
            .Select(field => (OpCode)field.GetValue(null)!)
            .ToDictionary(opCode => opCode.Value);

    internal static IEnumerable<object?> Scan(IEnumerable<(Assembly Assembly, string Owner)> sources)
    {
        var seen = new HashSet<(Assembly Assembly, string Owner)>();
        foreach (var source in sources)
        {
            if (!seen.Add(source))
                continue;

            Type[] types;
            bool typesAvailable = true;
            try
            {
                types = source.Assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                types = ex.Types.Where(type => type != null).Cast<Type>().ToArray();
            }
            catch
            {
                types = Array.Empty<Type>();
                typesAvailable = false;
            }
            if (!typesAvailable)
            {
                yield return null;
                continue;
            }

            foreach (Type type in types)
            {
                FieldInfo[] fields;
                try
                {
                    fields = type.GetFields(BindingFlags.Instance | BindingFlags.Static
                        | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                }
                catch { fields = Array.Empty<FieldInfo>(); }
                foreach (FieldInfo field in fields)
                {
                    string? pattern = ClassifyTypeReference(field.FieldType);
                    if (pattern != null)
                        yield return new ControllerInputFinding(source.Owner, type.FullName ?? type.Name,
                            $"field {field.Name}", pattern);
                }

                PropertyInfo[] properties;
                try
                {
                    properties = type.GetProperties(BindingFlags.Instance | BindingFlags.Static
                        | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                }
                catch { properties = Array.Empty<PropertyInfo>(); }
                foreach (PropertyInfo property in properties)
                {
                    string? pattern = ClassifyTypeReference(property.PropertyType);
                    if (pattern != null)
                        yield return new ControllerInputFinding(source.Owner, type.FullName ?? type.Name,
                            $"property {property.Name}", pattern);
                }

                Type[] interfaces;
                try { interfaces = type.GetInterfaces(); }
                catch { interfaces = Array.Empty<Type>(); }
                foreach (Type implementedInterface in interfaces)
                {
                    string? pattern = ClassifyUiInterface(implementedInterface.FullName);
                    if (pattern != null)
                        yield return new ControllerInputFinding(source.Owner, type.FullName ?? type.Name,
                            $"interface {implementedInterface.Name}", pattern);
                }

                MethodBase[] methods;
                bool methodsAvailable = true;
                try
                {
                    methods = type.GetMethods(BindingFlags.Instance | BindingFlags.Static
                        | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                        .Cast<MethodBase>()
                        .Concat(type.GetConstructors(BindingFlags.Instance | BindingFlags.Static
                            | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        .ToArray();
                }
                catch
                {
                    methods = Array.Empty<MethodBase>();
                    methodsAvailable = false;
                }

                if (!methodsAvailable)
                    yield return null;

                foreach (MethodBase method in methods)
                {
                    string[] patterns;
                    try { patterns = ScanMethod(type, method).ToArray(); }
                    catch { patterns = Array.Empty<string>(); }
                    foreach (string pattern in patterns)
                        yield return new ControllerInputFinding(source.Owner, type.FullName ?? type.Name,
                            method.Name, pattern);
                    yield return null;
                }
            }
        }

        yield return new ControllerPatternScanComplete();
    }

    internal static IEnumerable<string> ScanMethod(Type declaringType, MethodBase method)
    {
        var patterns = new HashSet<string>(StringComparer.Ordinal);

        try
        {
            string? returnPattern = method is MethodInfo methodInfo
                ? ClassifyTypeReference(methodInfo.ReturnType)
                : null;
            if (returnPattern != null)
                patterns.Add(returnPattern);
            foreach (ParameterInfo parameter in method.GetParameters())
            {
                string? parameterPattern = ClassifyTypeReference(parameter.ParameterType);
                if (parameterPattern != null)
                    patterns.Add(parameterPattern);
            }
        }
        catch { }

        MethodBody? body;
        try { body = method.GetMethodBody(); }
        catch { body = null; }
        byte[]? il;
        try { il = body?.GetILAsByteArray(); }
        catch { il = null; }
        if (il == null)
            return patterns;

        int position = 0;
        while (position < il.Length)
        {
            OpCode opCode;
            byte first = il[position++];
            short value = first == 0xfe
                ? (short)(0xfe00 | il[position++])
                : first;
            if (!OpCodesByValue.TryGetValue(value, out opCode))
                break;

            int operandStart = position;
            int operandSize = GetOperandSize(opCode.OperandType, il, position);
            if (operandSize < 0 || position + operandSize > il.Length)
                break;

            if (opCode.OperandType == OperandType.InlineField
                || opCode.OperandType == OperandType.InlineMethod
                || opCode.OperandType == OperandType.InlineTok
                || opCode.OperandType == OperandType.InlineType)
            {
                int token = ReadInt32(il, operandStart);
                try
                {
                    MemberInfo? member = method.Module.ResolveMember(token,
                        declaringType.IsGenericType ? declaringType.GetGenericArguments() : null,
                        method.IsGenericMethod ? method.GetGenericArguments() : null);
                    if (member != null)
                    {
                        string? pattern = ClassifyMember(member);
                        if (pattern != null)
                            patterns.Add(pattern);
                    }
                }
                catch
                {
                    // A partially loadable mod must not abort the inventory.
                }
            }

            position += operandSize;
        }

        return patterns.OrderBy(pattern => pattern, StringComparer.Ordinal);
    }

    internal static string? ClassifyMember(MemberInfo member)
    {
        string typeName = member.DeclaringType?.FullName ?? "";
        string name = member.Name;
        if (typeName == "UnityEngine.Input"
            && (name.StartsWith("GetKey", StringComparison.Ordinal)
                || name.StartsWith("GetAxis", StringComparison.Ordinal)
                || name.StartsWith("GetButton", StringComparison.Ordinal)
                || name.StartsWith("GetMouseButton", StringComparison.Ordinal)
                || name == "get_mouseScrollDelta" || name == "mouseScrollDelta"))
            return "Legacy Unity keyboard/mouse input";

        if (typeName.StartsWith("UnityEngine.InputSystem.", StringComparison.Ordinal))
        {
            if (typeName.EndsWith(".Keyboard", StringComparison.Ordinal)
                || typeName.EndsWith(".Mouse", StringComparison.Ordinal)
                || typeName.EndsWith(".Gamepad", StringComparison.Ordinal))
                return "Unity Input System device access";
            if (typeName.EndsWith(".InputAction", StringComparison.Ordinal)
                || typeName.EndsWith(".InputActionMap", StringComparison.Ordinal)
                || typeName.EndsWith(".InputActionReference", StringComparison.Ordinal))
                return "Unity Input System action";
        }

        if (typeName == "UnityEngine.UI.Button" || typeName.StartsWith("UnityEngine.UI.Button+", StringComparison.Ordinal))
            return "uGUI Button event";
        if (typeName == "UnityEngine.EventSystems.EventTrigger"
            || typeName == "UnityEngine.EventSystems.EventTrigger.Entry")
            return "uGUI EventTrigger";
        if (typeName == "UnityEngine.UI.Selectable" && name.Contains("navigation", StringComparison.OrdinalIgnoreCase))
            return "uGUI selectable navigation";
        return ClassifyTypeReference(member as Type);
    }

    internal static string? ClassifyTypeReference(Type? type)
    {
        if (type == null)
            return null;
        if (type.IsByRef || type.IsArray || type.IsPointer)
            return ClassifyTypeReference(type.GetElementType());

        string name = type.FullName ?? type.Name;
        if (type.IsGenericType
            && type.GetGenericTypeDefinition().FullName?.StartsWith(
                "MelonLoader.MelonPreferences_Entry`1", StringComparison.Ordinal) == true
            && type.GetGenericArguments().Any(argument => argument.FullName == "UnityEngine.KeyCode"))
            return "Keyboard key binding preference";
        if (name == "UnityEngine.KeyCode")
            return "Keyboard key binding";
        if (name == "UnityEngine.InputSystem.InputAction"
            || name == "UnityEngine.InputSystem.InputActionMap"
            || name == "UnityEngine.InputSystem.InputActionReference")
            return "Unity Input System action";
        if (name == "UnityEngine.UI.Button" || name.StartsWith("UnityEngine.UI.Button+", StringComparison.Ordinal))
            return "uGUI Button event";
        if (name.StartsWith("UnityEngine.EventSystems.EventTrigger", StringComparison.Ordinal))
            return "uGUI EventTrigger";
        if (name == "UnityEngine.EventSystems.IPointerClickHandler")
            return "uGUI pointer-click handler";
        if (name == "UnityEngine.EventSystems.IDragHandler")
            return "uGUI drag handler";
        if (name == "UnityEngine.EventSystems.IScrollHandler")
            return "uGUI scroll handler";
        if (name == "UnityEngine.EventSystems.IBeginDragHandler")
            return "uGUI begin-drag handler";
        if (name == "UnityEngine.EventSystems.IEndDragHandler")
            return "uGUI end-drag handler";
        if (name == "UnityEngine.EventSystems.IDropHandler")
            return "uGUI drop handler";
        if (name == "UnityEngine.EventSystems.ISelectHandler")
            return "uGUI select handler";
        if (name == "UnityEngine.EventSystems.IDeselectHandler")
            return "uGUI deselect handler";
        if (name == "UnityEngine.EventSystems.IMoveHandler")
            return "uGUI move/navigation handler";
        if (name == "UnityEngine.EventSystems.ISubmitHandler")
            return "uGUI submit handler";
        if (name == "UnityEngine.EventSystems.ICancelHandler")
            return "uGUI cancel handler";
        if (name == "UnityEngine.UI.Selectable")
            return "uGUI selectable/navigation";
        if (name == "UnityEngine.InputSystem.Keyboard"
            || name == "UnityEngine.InputSystem.Mouse"
            || name == "UnityEngine.InputSystem.Gamepad")
            return "Unity Input System device access";
        if (type.IsGenericType)
            return type.GetGenericArguments()
                .Select(ClassifyTypeReference)
                .FirstOrDefault(pattern => pattern != null);
        return null;
    }

    private static string? ClassifyUiInterface(string? name)
        => name switch
        {
            "UnityEngine.EventSystems.IPointerClickHandler" => "uGUI pointer-click handler",
            "UnityEngine.EventSystems.IDragHandler" => "uGUI drag handler",
            "UnityEngine.EventSystems.IScrollHandler" => "uGUI scroll handler",
            "UnityEngine.EventSystems.IBeginDragHandler" => "uGUI begin-drag handler",
            "UnityEngine.EventSystems.IEndDragHandler" => "uGUI end-drag handler",
            "UnityEngine.EventSystems.IDropHandler" => "uGUI drop handler",
            "UnityEngine.EventSystems.ISelectHandler" => "uGUI select handler",
            "UnityEngine.EventSystems.IDeselectHandler" => "uGUI deselect handler",
            "UnityEngine.EventSystems.IMoveHandler" => "uGUI move/navigation handler",
            "UnityEngine.EventSystems.ISubmitHandler" => "uGUI submit handler",
            "UnityEngine.EventSystems.ICancelHandler" => "uGUI cancel handler",
            _ => null
        };

    private static int GetOperandSize(OperandType operandType, byte[] il, int position)
        => operandType switch
        {
            OperandType.InlineNone => 0,
            OperandType.ShortInlineBrTarget or OperandType.ShortInlineI
                or OperandType.ShortInlineVar => 1,
            OperandType.InlineVar => 2,
            OperandType.InlineI or OperandType.InlineBrTarget
                or OperandType.InlineField or OperandType.InlineMethod
                or OperandType.InlineSig or OperandType.InlineString
                or OperandType.InlineTok or OperandType.InlineType
                or OperandType.ShortInlineR => 4,
            OperandType.InlineI8 or OperandType.InlineR => 8,
            OperandType.InlineSwitch => GetSwitchOperandSize(il, position),
            _ => -1
        };

    private static int GetSwitchOperandSize(byte[] il, int position)
    {
        if (position + 4 > il.Length)
            return -1;
        int cases = ReadInt32(il, position);
        if (cases < 0 || cases > (il.Length - position - 4) / 4)
            return -1;
        return 4 + cases * 4;
    }

    private static int ReadInt32(byte[] bytes, int position)
        => bytes[position]
            | bytes[position + 1] << 8
            | bytes[position + 2] << 16
            | bytes[position + 3] << 24;
}
