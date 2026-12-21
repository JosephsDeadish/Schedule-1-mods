using System.Reflection;
using CompatibilityHelper;

internal static class ControllerInputPatternScannerTests
{
    internal static void Run()
    {
        var method = typeof(KeyboardOnlyModFixture).GetMethod(
            nameof(KeyboardOnlyModFixture.Update), BindingFlags.Public | BindingFlags.Static)!;
        string[] patterns = ControllerInputPatternScanner.ScanMethod(typeof(KeyboardOnlyModFixture), method).ToArray();
        Check(patterns.Contains("Legacy Unity keyboard/mouse input"),
            "The scanner must identify legacy Input.GetKeyDown calls.");
        Check(patterns.Contains("Keyboard key binding"),
            "The scanner must identify KeyCode method parameters.");
        Check(ControllerInputPatternScanner.ClassifyMember(typeof(UnityEngine.Input).GetProperty(
                nameof(UnityEngine.Input.mouseScrollDelta))!.GetMethod!) == "Legacy Unity keyboard/mouse input",
            "The scanner must recognize legacy scroll input accessors.");
        MethodInfo mouseScrollAccessor = typeof(UnityEngine.Input).GetProperty(
            nameof(UnityEngine.Input.mouseScrollDelta))!.GetMethod!;
        Check(ControllerInputPatternScanner.ClassifyMember(mouseScrollAccessor) == "Legacy Unity keyboard/mouse input",
            "The scanner must recognize the legacy mouse-wheel accessor.");
        Check(ControllerInputPatternScanner.ClassifyMember(typeof(UnityEngine.InputSystem.Keyboard)
                .GetProperty(nameof(UnityEngine.InputSystem.Keyboard.current))!.GetMethod!)
                == "Unity Input System device access"
            && ControllerInputPatternScanner.ClassifyMember(typeof(UnityEngine.InputSystem.Mouse)
                .GetProperty(nameof(UnityEngine.InputSystem.Mouse.current))!.GetMethod!)
                == "Unity Input System device access",
            "The scanner must recognize Keyboard.current and Mouse.current.");
        Check(ControllerInputPatternScanner.ClassifyTypeReference(typeof(UnityEngine.InputSystem.InputAction))
            == "Unity Input System action",
            "The scanner must recognize existing Input System actions.");
        Check(ControllerInputPatternScanner.ClassifyTypeReference(typeof(UnityEngine.InputSystem.InputActionMap))
            == "Unity Input System action",
            "The scanner must recognize InputActionMap metadata.");
        Check(ControllerInputPatternScanner.ClassifyTypeReference(typeof(UnityEngine.EventSystems.EventTrigger))
                == "uGUI EventTrigger"
            && ControllerInputPatternScanner.ClassifyTypeReference(typeof(UnityEngine.UI.Button))
                == "uGUI Button event"
            && ControllerInputPatternScanner.ClassifyMember(typeof(UnityEngine.UI.Selectable)
                .GetProperty(nameof(UnityEngine.UI.Selectable.navigation))!.GetMethod!)
                == "uGUI selectable navigation",
            "The scanner must recognize EventTrigger, Button.onClick and Selectable.navigation.");
        var uiHandlerPatterns = new Dictionary<Type, string>
        {
            [typeof(UnityEngine.EventSystems.IBeginDragHandler)] = "uGUI begin-drag handler",
            [typeof(UnityEngine.EventSystems.IDragHandler)] = "uGUI drag handler",
            [typeof(UnityEngine.EventSystems.IEndDragHandler)] = "uGUI end-drag handler",
            [typeof(UnityEngine.EventSystems.IDropHandler)] = "uGUI drop handler",
            [typeof(UnityEngine.EventSystems.ISelectHandler)] = "uGUI select handler",
            [typeof(UnityEngine.EventSystems.IDeselectHandler)] = "uGUI deselect handler",
            [typeof(UnityEngine.EventSystems.IMoveHandler)] = "uGUI move/navigation handler",
            [typeof(UnityEngine.EventSystems.ISubmitHandler)] = "uGUI submit handler",
            [typeof(UnityEngine.EventSystems.ICancelHandler)] = "uGUI cancel handler"
        };
        foreach (var (type, pattern) in uiHandlerPatterns)
            Check(ControllerInputPatternScanner.ClassifyTypeReference(type) == pattern,
                $"The scanner must recognize {type.Name}.");

        object?[] inventory = ControllerInputPatternScanner.Scan(new[]
        {
            ((Assembly: typeof(KeyboardOnlyModFixture).Assembly, Owner: "Fixture Mod"))
        }).ToArray();
        Check(inventory.OfType<ControllerInputFinding>().Any(finding =>
                finding.Owner == "Fixture Mod"
                && finding.TypeName == typeof(KeyboardOnlyModFixture).FullName
                && finding.MethodName == nameof(KeyboardOnlyModFixture.Update)
                && finding.Pattern == "Legacy Unity keyboard/mouse input")
            && inventory.OfType<ControllerInputFinding>().Any(finding =>
                finding.TypeName == typeof(KeyboardOnlyModFixture).FullName
                && finding.Pattern == "uGUI pointer-click handler")
            && inventory.OfType<ControllerInputFinding>().Any(finding =>
                finding.TypeName == typeof(KeyboardOnlyModFixture).FullName
                && finding.Pattern == "uGUI move/navigation handler")
            && inventory.Last() is ControllerPatternScanComplete,
            "The inventory must attribute input and UI findings to their owning registered mod and complete.");
        Console.WriteLine("Controller input pattern scanner checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}

internal sealed class KeyboardOnlyModFixture :
    UnityEngine.EventSystems.IPointerClickHandler,
    UnityEngine.EventSystems.IMoveHandler
{
    public static bool Update(UnityEngine.KeyCode key)
        => UnityEngine.Input.GetKey(key)
            || UnityEngine.Input.GetKeyDown(key)
            || UnityEngine.Input.GetKeyUp(key)
            || UnityEngine.Input.GetAxis("Horizontal") != 0
            || UnityEngine.Input.GetButton("Fire")
            || UnityEngine.Input.GetMouseButton(0)
            || UnityEngine.Input.mouseScrollDelta != 0;
}
