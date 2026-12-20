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
        Check(ControllerInputPatternScanner.ClassifyTypeReference(typeof(UnityEngine.InputSystem.InputAction))
            == "Unity Input System action",
            "The scanner must recognize existing Input System actions.");
        Check(ControllerInputPatternScanner.ClassifyTypeReference(typeof(UnityEngine.InputSystem.InputActionMap))
            == "Unity Input System action",
            "The scanner must recognize InputActionMap metadata.");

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

internal sealed class KeyboardOnlyModFixture : UnityEngine.EventSystems.IPointerClickHandler
{
    public static bool Update(UnityEngine.KeyCode key)
        => UnityEngine.Input.GetKeyDown(key);
}
