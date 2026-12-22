using System.Reflection;
using CompatibilityHelper;

internal static class ControllerVirtualCursorTests
{
    internal static void Run()
    {
        var contexts = new ControllerInputContextRouter();
        contexts.SetBaseContext("phone");
        var cursor = new ControllerVirtualCursor(_ => { }, contexts);
        Set(cursor, "requested", true);
        Set(cursor, "previousContext", "phone");
        Set(cursor, "cancelWasPressed", true);

        cursor.Tick(false, 900f, 0.2f, 1f);

        Check(Get<bool>(cursor, "requested") == false,
            "Disabling the virtual cursor must clear its request state.");
        Check(Get<string?>(cursor, "previousContext") == null,
            "Disabling the virtual cursor must forget the prior context.");
        Check(Get<bool>(cursor, "cancelWasPressed") == false,
            "Disabling the virtual cursor must clear the cancel-button edge state.");
    }

    private static void Set(ControllerVirtualCursor cursor, string name, object value)
        => typeof(ControllerVirtualCursor)
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(cursor, value);

    private static T Get<T>(ControllerVirtualCursor cursor, string name)
        => (T)typeof(ControllerVirtualCursor)
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(cursor)!;

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
