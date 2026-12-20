namespace UnityEngine.InputSystem;

public enum DisplayStringOptions
{
    None
}

public sealed class InputAction
{
}

public sealed class Gamepad
{
    public static Gamepad? current { get; set; }
}

public static class InputActionRebindingExtensions
{
    public static string GetBindingDisplayString(
        InputAction action,
        DisplayStringOptions options,
        string group)
        => $"binding:{group}";
}
