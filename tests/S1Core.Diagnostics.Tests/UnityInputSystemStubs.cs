namespace UnityEngine.InputSystem;

public enum DisplayStringOptions
{
    None
}

public sealed class InputAction
{
}

public sealed class InputActionMap
{
}

public class Gamepad
{
    public static Gamepad? current { get; set; }
    public FakeDpad dpad { get; set; } = new();
    public FakeStick leftStick { get; set; } = new();
    public FakeStick rightStick { get; set; } = new();
}

public sealed class Keyboard
{
    public static Keyboard? current { get; set; }
}

public sealed class Mouse
{
    public static Mouse? current { get; set; }
}

public class FakeDpad
{
    public FakeButton up { get; set; } = new();
    public FakeButton down { get; set; } = new();
    public FakeButton left { get; } = new();
    public FakeButton right { get; } = new();
}

public class FakeButton
{
    public virtual bool wasPressedThisFrame { get; set; }
    public virtual bool isPressed { get; set; }
}

public class FakeStick
{
    public FakeVector value { get; set; }
    public virtual object? ReadValueAsObject() => value;
}

public struct FakeVector
{
    public float x;
    public float y;
}

public sealed class AlternateGamepad : Gamepad
{
}

public sealed class AlternateDpad : FakeDpad
{
}

public sealed class AlternateButton : FakeButton
{
    public bool Pressed { get; set; }
    public bool ThrowOnRead { get; set; }
    public override bool wasPressedThisFrame
    {
        get => ThrowOnRead ? throw new InvalidOperationException("Button read failed.") : Pressed;
        set => Pressed = value;
    }
    public override bool isPressed
    {
        get => ThrowOnRead ? throw new InvalidOperationException("Button read failed.") : Pressed;
        set => Pressed = value;
    }
}

public sealed class AlternateStick : FakeStick
{
    public object? DynamicValue { get; set; }
    public override object? ReadValueAsObject() => DynamicValue;
}

public sealed class PropertyVector
{
    public float y { get; set; }
}

public static class InputActionRebindingExtensions
{
    public static string GetBindingDisplayString(
        InputAction action,
        DisplayStringOptions options,
        string group)
        => $"binding:{group}";
}
