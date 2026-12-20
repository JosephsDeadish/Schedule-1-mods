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
    public FakeDpad dpad { get; } = new();
    public FakeStick leftStick { get; } = new();
}

public sealed class FakeDpad
{
    public FakeButton up { get; } = new();
    public FakeButton down { get; } = new();
    public FakeButton left { get; } = new();
    public FakeButton right { get; } = new();
}

public sealed class FakeButton
{
    public bool wasPressedThisFrame { get; set; }
}

public sealed class FakeStick
{
    public FakeVector value { get; set; }
    public object ReadValueAsObject() => value;
}

public struct FakeVector
{
    public float x;
    public float y;
}

public static class InputActionRebindingExtensions
{
    public static string GetBindingDisplayString(
        InputAction action,
        DisplayStringOptions options,
        string group)
        => $"binding:{group}";
}
