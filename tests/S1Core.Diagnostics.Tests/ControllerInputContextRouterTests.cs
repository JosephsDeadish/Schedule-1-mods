using CompatibilityHelper;

internal static class ControllerInputContextRouterTests
{
    internal static void Run()
    {
        var router = new ControllerInputContextRouter();
        Check(router.ActiveContext == "gameplay", "Input routing should begin in gameplay context.");
        IDisposable phone = router.Push("phone");
        Check(router.ActiveContext == "phone", "Phone scope should override gameplay context.");
        IDisposable modal = router.Push("modal");
        Check(router.ActiveContext == "modal", "Nested modal scope should take priority.");
        phone.Dispose();
        Check(router.ActiveContext == "modal", "Disposing a non-top context must not corrupt active modal state.");
        modal.Dispose();
        Check(router.ActiveContext == "gameplay", "Closing nested UI should restore gameplay context.");
        using (router.Push("phone"))
        {
            router.SetBaseContext("vehicle");
            Check(router.ActiveContext == "phone", "Active UI scope must remain above changing base contexts.");
        }
        Check(router.ActiveContext == "vehicle", "Closing phone scope should restore current scene context.");
        IDisposable phoneWithActiveUi = router.Push("phone");
        IDisposable uiWithinPhone = router.Push("ui");
        phoneWithActiveUi.Dispose();
        Check(router.ActiveContext == "ui",
            "An active non-phone UI must retain input suppression when the phone closes.");
        uiWithinPhone.Dispose();
        Check(router.ActiveContext == "vehicle",
            "Closing the remaining UI scope must restore the current gameplay context.");
        router.Reset();
        Check(router.ActiveContext == "gameplay", "Reset after scene/device changes must restore gameplay context.");

        Check(!NativeInputRoutingPolicy.SuppressesGameplayInput("gameplay"),
            "Gameplay context must preserve native input.");
        Check(!NativeInputRoutingPolicy.SuppressesGameplayInput("vehicle"),
            "Vehicle and unknown base contexts must preserve native input.");
        Check(!NativeInputRoutingPolicy.SuppressesGameplayInput("stale-weird-context"),
            "Unknown or stale contexts must preserve native input.");
        Check(NativeInputRoutingPolicy.SuppressesGameplayInput("phone"),
            "Only positively owned phone context may suppress gameplay actions.");
        Check(NativeInputRoutingPolicy.SuppressesGameplayInput("ui"),
            "Only positively owned UI context may suppress gameplay actions.");
        foreach (string context in new[] { " PHONE ", "\tUi\n", "MODAL", " Menu ", " InVeNtOrY " })
            Check(NativeInputRoutingPolicy.SuppressesGameplayInput(context),
                "Owned contexts must remain case-insensitive and ignore surrounding whitespace.");
        Check(!NativeInputRoutingPolicy.SuppressesGameplayInput(null)
            && !NativeInputRoutingPolicy.SuppressesGameplayInput(" \t")
            && !NativeInputRoutingPolicy.SuppressesGameplayInput("phone-extra"),
            "Empty and unrecognized contexts must remain native pass-through.");
        Check(NativeInputRoutingPolicy.IsVerifiedAxisClearTransition("gameplay", "phone")
            && NativeInputRoutingPolicy.IsVerifiedAxisClearTransition("phone", "gameplay"),
            "Axes may clear only on verified ownership transitions.");
        Check(!NativeInputRoutingPolicy.IsVerifiedAxisClearTransition("phone", "modal"),
            "Switching between owned interface contexts must not repeatedly clear axes.");
        Check(!NativeInputRoutingPolicy.IsVerifiedAxisClearTransition("unknown", "gameplay"),
            "Unknown and gameplay contexts must remain native pass-through.");
        Console.WriteLine("Controller input context routing checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
