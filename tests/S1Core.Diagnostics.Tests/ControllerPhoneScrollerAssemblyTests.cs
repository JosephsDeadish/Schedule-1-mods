using System.Reflection;
using System.Reflection.Emit;
using CompatibilityHelper;
using UnityEngine.InputSystem;

internal static class ControllerPhoneScrollerAssemblyTests
{
    internal static void Run()
    {
        var oldPad = Gamepad.current;
        var oldEventSystem = UnityEngine.EventSystems.EventSystem.current;
        var oldObjects = UnityEngine.Object.Objects;
        int oldSearchCount = UnityEngine.Object.SearchCount;
        bool oldThrowOnSearch = UnityEngine.Object.ThrowOnSearch;
        bool? oldIncludeInactive = UnityEngine.Object.IncludeInactive;
        try
        {
            CheckLateResolution();
        }
        finally
        {
            Gamepad.current = oldPad;
            UnityEngine.EventSystems.EventSystem.current = oldEventSystem;
            UnityEngine.Object.Objects = oldObjects;
            UnityEngine.Object.SearchCount = oldSearchCount;
            UnityEngine.Object.ThrowOnSearch = oldThrowOnSearch;
            UnityEngine.Object.IncludeInactive = oldIncludeInactive;
        }
        Console.WriteLine("Controller phone assembly resolution checks passed.");
    }

    private static void CheckLateResolution()
    {
        bool inputAvailable = false, uiAvailable = false, objectAvailable = false;
        var calls = new Dictionary<string, int>();
        Type? Resolve(string name, string assembly)
        {
            calls[name] = calls.GetValueOrDefault(name) + 1;
            return name switch
            {
                "UnityEngine.InputSystem.Gamepad" when inputAvailable => typeof(Gamepad),
                "UnityEngine.UI.ScrollRect" when uiAvailable => typeof(UnityEngine.UI.ScrollRect),
                "UnityEngine.EventSystems.EventSystem" when uiAvailable => typeof(UnityEngine.EventSystems.EventSystem),
                "UnityEngine.Object" when objectAvailable => typeof(UnityEngine.Object),
                _ => null
            };
        }

        var pad = new Gamepad();
        Gamepad.current = pad;
        UnityEngine.EventSystems.EventSystem.current = null;
        UnityEngine.Object.SearchCount = 0;
        UnityEngine.Object.ThrowOnSearch = false;
        var rect = new UnityEngine.UI.ScrollRect();
        UnityEngine.Object.Objects = new object[] { rect };
        var scroller = new ControllerPhoneScroller(
            message => throw new InvalidOperationException(message), typeResolver: Resolve);

        scroller.Tick(true, 0.1f);
        scroller.Tick(true, 0.1f);
        int inputSearches = calls["UnityEngine.InputSystem.Gamepad"];
        inputAvailable = true;
        scroller.Tick(true, 0.1f);
        Check(calls["UnityEngine.InputSystem.Gamepad"] == inputSearches,
            "Missing gamepad metadata must be cached until an assembly loads.");
        LoadAssembly();
        scroller.Tick(true, 0.1f);
        Check(calls["UnityEngine.InputSystem.Gamepad"] > inputSearches && calls.Count == 1
            && UnityEngine.Object.SearchCount == 0,
            "The gamepad must resolve after a load without looking for UI while idle.");

        pad.dpad.up.wasPressedThisFrame = true;
        scroller.Tick(true, 0.1f);
        Check(calls.ContainsKey("UnityEngine.EventSystems.EventSystem")
            && calls.ContainsKey("UnityEngine.UI.ScrollRect")
            && !calls.ContainsKey("UnityEngine.Object"),
            "Missing UI metadata must not cause an object search.");
        uiAvailable = true;
        LoadAssembly();
        for (int i = 0; i < 7 && !calls.ContainsKey("UnityEngine.Object"); i++)
            scroller.Tick(true, 0.1f);
        Check(calls.ContainsKey("UnityEngine.Object") && UnityEngine.Object.SearchCount == 0,
            "UI metadata must resolve after a load and tolerate a missing object search.");

        objectAvailable = true;
        for (int i = 0; i < 7; i++)
            scroller.Tick(true, 0.1f);
        int objectSearches = calls["UnityEngine.Object"];
        Check(UnityEngine.Object.SearchCount == 0 && rect.Writes == 0,
            "A missing object search method must remain cached without an assembly load.");
        LoadAssembly();
        for (int i = 0; i < 7 && rect.Writes == 0; i++)
            scroller.Tick(true, 0.1f);
        Check(calls["UnityEngine.Object"] > objectSearches && UnityEngine.Object.SearchCount == 1
            && rect.Writes == 1,
            "A late object search method must discover and scroll the phone list.");

        int resolvedInputSearches = calls["UnityEngine.InputSystem.Gamepad"];
        int resolvedUiSearches = calls["UnityEngine.EventSystems.EventSystem"];
        LoadAssembly();
        var selected = new UnityEngine.UI.ScrollRect();
        selected.gameObject.transform.Component = selected;
        UnityEngine.EventSystems.EventSystem.current = new()
        {
            currentSelectedGameObject = selected.gameObject
        };
        Gamepad.current = new Gamepad();
        scroller.Tick(true, 0.1f);
        Check(selected.Writes == 0 && UnityEngine.Object.SearchCount == 1,
            "Replacing the gamepad with an idle one must not scan or scroll.");
        Gamepad.current.dpad.down.wasPressedThisFrame = true;
        scroller.Tick(true, 0.1f);
        Check(selected.Writes == 0,
            "D-pad input on a selected phone control must be left to the game's UI navigation.");
        Gamepad.current.dpad.down.wasPressedThisFrame = false;
        Gamepad.current.leftStick.value = new FakeVector { y = -1 };
        scroller.Tick(true, 0.1f);
        Check(selected.Writes == 1 && UnityEngine.Object.SearchCount == 1
            && calls["UnityEngine.InputSystem.Gamepad"] == resolvedInputSearches
            && calls["UnityEngine.EventSystems.EventSystem"] == resolvedUiSearches,
            "The live gamepad and event system must scroll the selected list without a scene search.");
    }

    private static void LoadAssembly()
        => AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("LatePhoneAssembly" + Guid.NewGuid()),
            AssemblyBuilderAccess.Run);

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
