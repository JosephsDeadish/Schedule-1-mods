using CompatibilityHelper;

internal static class PhoneUiOpenStateTests
{
    internal static void Run()
    {
        var state = new PhoneUiOpenState();
        Check(!state.IsPhoneOpen, "Gameplay controller actions must be allowed when the phone is closed.");
        state.SetHomeOpen(true);
        Check(state.IsPhoneOpen, "Opening the home screen must activate the phone input context.");
        state.SetAppsOpen(true);
        state.SetHomeOpen(false);
        Check(state.IsPhoneOpen, "Opening an app must keep phone input context active as the home canvas closes.");
        state.SetAppsOpen(false);
        Check(!state.IsPhoneOpen, "Closing the app and returning to gameplay must restore gameplay context.");
        state.SetHomeOpen(false);
        Check(!state.IsPhoneOpen, "Repeated close events must not leave the phone context active.");
        Console.WriteLine("Phone UI input context checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
