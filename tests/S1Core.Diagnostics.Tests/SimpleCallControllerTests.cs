using CompatibilityHelper;

internal static class SimpleCallControllerTests
{
    internal static void Run()
    {
        Check(SimpleCallControllerPolicy.ShouldCall(true, true, true, false),
            "An enabled gamepad press should call only while SimpleCall's button is active.");
        Check(!SimpleCallControllerPolicy.ShouldCall(false, true, true, false),
            "The SimpleCall controller adapter must remain inactive by default.");
        Check(!SimpleCallControllerPolicy.ShouldCall(true, false, true, false),
            "A held button without a press edge must not repeat a call.");
        Check(!SimpleCallControllerPolicy.ShouldCall(true, true, false, false),
            "The call action must not run outside SimpleCall's active phone button.");
        Check(!SimpleCallControllerPolicy.ShouldCall(true, true, true, true),
            "Typing must suppress the SimpleCall controller action.");
        Console.WriteLine("SimpleCall controller checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
