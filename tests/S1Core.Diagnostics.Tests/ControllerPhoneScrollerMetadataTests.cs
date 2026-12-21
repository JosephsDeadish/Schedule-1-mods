using System.Collections;
using System.Reflection;
using CompatibilityHelper;
using UnityEngine.InputSystem;

internal static class ControllerPhoneScrollerMetadataTests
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
            RunSelectedHierarchyChecks();
            RunHorizontalSelectedScrollChecks();
            RunNestedScrollBoundaryChecks();
            RunDisabledScrollRectChecks();
            RunPhoneSelectionOutsideScrollRectChecks();
            RunDpadFallbackChecks();
            RunDpadRepeatChecks();
            RunStaggeredDpadConflictChecks();
            RunHeldDpadSearchBackoffChecks();
            RunStickChecks();
            RunSeparatedStickChecks();
            RunAccessorChecks();
            RunEmptySearchBackoffChecks();
            RunSearchDiagnosticsChecks();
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
        Console.WriteLine("Controller phone UI metadata checks passed.");
    }

    private static void RunHorizontalSelectedScrollChecks()
    {
        var pad = new Gamepad();
        Gamepad.current = pad;
        UnityEngine.Object.Objects = Array.Empty<object>();
        UnityEngine.Object.SearchCount = 0;
        var horizontal = new UnityEngine.UI.ScrollRect { vertical = false, horizontal = true };
        horizontal.gameObject.transform.name = "PhoneAppsCanvas";
        horizontal.gameObject.transform.Component = horizontal;
        UnityEngine.EventSystems.EventSystem.current = new()
        {
            currentSelectedGameObject = horizontal.gameObject
        };
        var scroller = new ControllerPhoneScroller(message => throw new InvalidOperationException(message));

        pad.rightStick.value = new FakeVector { x = 1 };
        scroller.Tick(true, 0.1f);
        Check(horizontal.HorizontalWrites == 1
              && Math.Abs(horizontal.horizontalNormalizedPosition - 0.65f) < 0.0001f
              && horizontal.Writes == 0 && UnityEngine.Object.SearchCount == 0,
            "Right-stick horizontal input should scroll only the selected horizontal phone panel without scene scanning.");

        horizontal.vertical = true;
        pad.rightStick.value = new FakeVector { x = 0.8f, y = 0.5f };
        scroller.Tick(true, 0.1f);
        Check(horizontal.HorizontalWrites == 2 && horizontal.Writes == 0,
            "The stronger right-stick axis should control a two-axis selected panel.");

        pad.rightStick.value = new FakeVector { x = 0.2f, y = 0.8f };
        scroller.Tick(true, 0.1f);
        Check(horizontal.Writes == 1 && horizontal.HorizontalWrites == 2,
            "Vertical scrolling should remain available on a two-axis selected panel.");

        UnityEngine.EventSystems.EventSystem.current = null;
        UnityEngine.Object.SearchCount = 0;
        pad.rightStick.value = new FakeVector { x = 1 };
        scroller.Tick(true, 0.1f);
        Check(UnityEngine.Object.SearchCount == 0,
            "Horizontal stick input without a selected phone panel must not trigger scene-wide fallback searches.");
    }

    private static void RunNestedScrollBoundaryChecks()
    {
        var pad = new Gamepad();
        Gamepad.current = pad;
        UnityEngine.Object.Objects = Array.Empty<object>();
        UnityEngine.Object.SearchCount = 0;
        var outer = new UnityEngine.UI.ScrollRect();
        outer.gameObject.transform.name = "PhoneOuterScroll";
        outer.gameObject.transform.Component = outer;
        var inner = new UnityEngine.UI.ScrollRect();
        inner.gameObject.transform.name = "NestedList";
        inner.gameObject.transform.parent = outer.gameObject.transform;
        inner.gameObject.transform.Component = inner;
        var selected = new UnityEngine.GameObject();
        selected.transform.name = "SelectedApp";
        selected.transform.parent = inner.gameObject.transform;
        UnityEngine.EventSystems.EventSystem.current = new()
        {
            currentSelectedGameObject = selected
        };
        var scroller = new ControllerPhoneScroller(message => throw new InvalidOperationException(message));

        pad.leftStick.value = new FakeVector { y = -1 };
        scroller.Tick(true, 0.1f);
        Check(inner.Writes == 1 && outer.Writes == 0,
            "Nested phone scrolling should use the innermost ScrollRect while it can still scroll.");

        inner.verticalNormalizedPosition = 0;
        int innerVerticalWrites = inner.Writes;
        pad.leftStick.value = new FakeVector { y = -1 };
        scroller.Tick(true, 0.1f);
        Check(inner.Writes == innerVerticalWrites && outer.Writes == 1,
            "Nested phone scrolling should bubble to the nearest scrollable ancestor at the inner boundary.");

        inner.horizontalNormalizedPosition = 1;
        int innerHorizontalWrites = inner.HorizontalWrites;
        pad.leftStick.value = new FakeVector();
        pad.rightStick.value = new FakeVector { x = 1 };
        scroller.Tick(true, 0.1f);
        Check(inner.HorizontalWrites == innerHorizontalWrites && outer.HorizontalWrites == 1,
            "Horizontal nested scrolling should bubble at the inner panel's boundary.");
    }

    private static void RunEmptySearchBackoffChecks()
    {
        var pad = new Gamepad();
        pad.leftStick.value = new FakeVector { y = 1 };
        Gamepad.current = pad;
        UnityEngine.EventSystems.EventSystem.current = null;
        UnityEngine.Object.Objects = Array.Empty<object>();
        UnityEngine.Object.SearchCount = 0;
        UnityEngine.Object.ThrowOnSearch = false;
        var scroller = new ControllerPhoneScroller(message => throw new InvalidOperationException(message));

        for (int i = 0; i < 51; i++)
            scroller.Tick(true, 0.1f);
        Check(UnityEngine.Object.SearchCount <= 4 && UnityEngine.Object.SearchCount >= 3,
            "Held input without a phone list must back off scene-wide searches.");

        int searches = UnityEngine.Object.SearchCount;
        var selected = new UnityEngine.UI.ScrollRect();
        selected.gameObject.transform.Component = selected;
        UnityEngine.EventSystems.EventSystem.current = new()
        {
            currentSelectedGameObject = selected.gameObject
        };
        scroller.Tick(true, 0.1f);
        Check(selected.Writes == 1 && UnityEngine.Object.SearchCount == searches,
            "A selected phone list must bypass fallback backoff immediately.");
        UnityEngine.EventSystems.EventSystem.current = null;
        scroller.Tick(true, 0.1f);
        Check(UnityEngine.Object.SearchCount == searches + 1,
            "Losing selection after a selected phone list must refresh the fallback immediately.");
        searches = UnityEngine.Object.SearchCount;
        var rect = new UnityEngine.UI.ScrollRect();
        UnityEngine.Object.Objects = new object[] { rect };
        pad.leftStick.value = new FakeVector();
        scroller.Tick(true, 0.1f);
        pad.leftStick.value = new FakeVector { y = 1 };
        scroller.Tick(true, 0.1f);
        Check(UnityEngine.Object.SearchCount == searches + 1 && rect.Writes == 1,
            "Fresh controller input must immediately discover and scroll a newly opened phone list.");

        ControllerPhoneSearchDiagnostics diagnostics = scroller.GetSearchDiagnostics(reset: true);
        Check(diagnostics.SearchCount >= 3 && diagnostics.FailedSearchCount == 0
            && diagnostics.TotalMilliseconds >= 0 && diagnostics.MaxMilliseconds >= 0,
            "Fallback search diagnostics must count and time actual UI discovery.");
        Check(scroller.GetSearchDiagnostics(reset: false).SearchCount == 0,
            "Reporting fallback search diagnostics must reset their counters.");
    }

    private static void RunSearchDiagnosticsChecks()
    {
        Gamepad.current = new Gamepad();
        Gamepad.current.dpad.up.wasPressedThisFrame = true;
        UnityEngine.EventSystems.EventSystem.current = null;
        UnityEngine.Object.Objects = Array.Empty<object>();
        UnityEngine.Object.SearchCount = 0;
        UnityEngine.Object.ThrowOnSearch = true;
        string? warning = null;
        var scroller = new ControllerPhoneScroller(message => warning = message);
        scroller.Tick(true, 0.1f);
        ControllerPhoneSearchDiagnostics diagnostics = scroller.GetSearchDiagnostics(reset: false);
        Check(diagnostics.SearchCount == 1 && diagnostics.FailedSearchCount == 1
            && warning?.Contains("Controller phone scrolling") == true,
            "Failed fallback searches must be measured and retain the existing warning.");
    }

    private static void RunSelectedHierarchyChecks()
    {
        var pad = new Gamepad();
        pad.dpad.up.wasPressedThisFrame = true;
        Gamepad.current = pad;
        UnityEngine.Object.Objects = Array.Empty<object>();
        UnityEngine.Object.SearchCount = 0;
        UnityEngine.Object.ThrowOnSearch = false;
        var first = new UnityEngine.UI.ScrollRect();
        var second = new UnityEngine.UI.ScrollRect();
        first.gameObject.transform.Component = first;
        second.gameObject.transform.Component = second;
        var child = new UnityEngine.GameObject();
        child.transform.name = "Button";
        child.transform.parent = first.gameObject.transform;
        UnityEngine.EventSystems.EventSystem.current = new()
        {
            currentSelectedGameObject = child
        };
        var scroller = new ControllerPhoneScroller(message => throw new InvalidOperationException(message));

        scroller.Tick(true, 0.1f);
        Check(first.Writes == 0 && UnityEngine.Object.SearchCount == 0,
            "D-pad navigation for a selected phone control must not be counteracted by synthetic scrolling.");
        pad.dpad.up.wasPressedThisFrame = false;
        pad.leftStick.value = new FakeVector { y = 1 };
        scroller.Tick(true, 0.1f);
        Check(first.Writes == 1 && UnityEngine.Object.SearchCount == 0,
            "Analog scrolling must still use the selected phone ancestor without a search.");
        int propertyCount = Cache(scroller, "properties").Count;
        int componentCount = Cache(scroller, "getComponentMethods").Count;
        scroller.Tick(true, 0.1f);
        Check(first.Writes == 2 && Cache(scroller, "properties").Count == propertyCount
            && Cache(scroller, "getComponentMethods").Count == componentCount,
            "Warm UI reflection metadata must be reused.");

        pad.dpad.down.wasPressedThisFrame = true;
        scroller.Tick(true, 0.1f);
        Check(first.Writes == 3 && Math.Abs(first.verticalNormalizedPosition - 0.95f) < 0.0001f,
            "D-pad navigation must not override analog scrolling on a selected phone list.");
        pad.dpad.down.wasPressedThisFrame = false;

        child.transform.parent = second.gameObject.transform;
        UnityEngine.EventSystems.EventSystem.current = new()
        {
            currentSelectedGameObject = child
        };
        pad.leftStick.value = new FakeVector();
        pad.dpad.down.wasPressedThisFrame = true;
        scroller.Tick(true, 0.1f);
        Check(second.Writes == 0 && first.Writes == 3,
            "D-pad input must respect the live selected phone hierarchy without shifting its list.");

        second.gameObject.activeInHierarchy = false;
        pad.dpad.down.wasPressedThisFrame = false;
        pad.leftStick.value = new FakeVector { y = 1 };
        scroller.Tick(true, 0.1f);
        Check(second.Writes == 0, "An inactive selected list must not scroll.");
        second.gameObject.activeInHierarchy = true;
        second.vertical = false;
        scroller.Tick(true, 0.1f);
        Check(second.Writes == 0, "A non-vertical selected list must not scroll.");
        second.vertical = true;
        second.gameObject.transform.name = "Inventory";
        scroller.Tick(true, 0.1f);
        Check(second.Writes == 0, "A list outside the phone hierarchy must not scroll.");
        second.gameObject.transform.name = "AppsCanvas";
        scroller.Tick(true, 0.1f);
        Check(second.Writes == 1 && Math.Abs(second.verticalNormalizedPosition - 0.65f) < 0.0001f,
            "Changed hierarchy names and analog input must be read live.");

        var deeplyNested = new UnityEngine.UI.ScrollRect();
        deeplyNested.gameObject.transform.name = "Content";
        deeplyNested.gameObject.transform.Component = deeplyNested;
        var hierarchyRoot = deeplyNested.gameObject.transform;
        for (int i = 0; i < 40; i++)
        {
            var ancestor = new UnityEngine.Transform { name = $"Container{i}" };
            hierarchyRoot.parent = ancestor;
            hierarchyRoot = ancestor;
        }
        hierarchyRoot.name = "PhoneContent";
        var deepSelection = new UnityEngine.GameObject();
        deepSelection.transform.parent = deeplyNested.gameObject.transform;
        UnityEngine.EventSystems.EventSystem.current = new()
        {
            currentSelectedGameObject = deepSelection
        };
        var isPhoneTransform = typeof(ControllerPhoneScroller).GetMethod("IsPhoneTransform",
            BindingFlags.NonPublic | BindingFlags.Instance)!;
        Check((bool)isPhoneTransform.Invoke(scroller, new object[] { deeplyNested.gameObject.transform })!,
            "Phone ancestry checks must inspect more than 32 transform parents.");
        scroller.Tick(true, 0.1f);
        Check(deeplyNested.Writes == 1,
            "A selected phone list must be found when its phone ancestor is more than 32 levels away.");
    }

    private static void RunDpadFallbackChecks()
    {
        var pad = new Gamepad();
        pad.dpad.down.wasPressedThisFrame = true;
        Gamepad.current = pad;
        UnityEngine.EventSystems.EventSystem.current = null;
        var rect = new UnityEngine.UI.ScrollRect();
        UnityEngine.Object.Objects = new object[] { rect };
        var scroller = new ControllerPhoneScroller(message => throw new InvalidOperationException(message));

        scroller.Tick(true, 0.1f);
        Check(rect.Writes == 1 && Math.Abs(rect.verticalNormalizedPosition - 0.38f) < 0.0001f,
            "D-pad input must still scroll a phone list when no phone control is selected.");
    }

    private static void RunDisabledScrollRectChecks()
    {
        var pad = new Gamepad();
        pad.rightStick.value = new FakeVector { y = 1 };
        Gamepad.current = pad;
        UnityEngine.Object.ThrowOnSearch = false;
        UnityEngine.Object.SearchCount = 0;
        var outer = new UnityEngine.UI.ScrollRect();
        var inner = new UnityEngine.UI.ScrollRect { enabled = false };
        outer.gameObject.transform.Component = outer;
        inner.gameObject.transform.Component = inner;
        inner.gameObject.transform.parent = outer.gameObject.transform;
        var selected = new UnityEngine.GameObject();
        selected.transform.parent = inner.gameObject.transform;
        UnityEngine.EventSystems.EventSystem.current = new() { currentSelectedGameObject = selected };
        UnityEngine.Object.Objects = new object[] { outer, inner };
        var scroller = new ControllerPhoneScroller(message => throw new InvalidOperationException(message));

        scroller.Tick(true, 0.1f, leftStickScrolling: false);
        Check(inner.Writes == 0 && outer.Writes == 1 && UnityEngine.Object.SearchCount == 0,
            "A disabled selected nested ScrollRect must be skipped in favor of its enabled ancestor.");
        inner.enabled = true;
        scroller.Tick(true, 0.1f, leftStickScrolling: false);
        Check(inner.Writes == 1 && outer.Writes == 1,
            "Re-enabling the nested ScrollRect must restore nearest-ancestor scrolling.");

        UnityEngine.EventSystems.EventSystem.current = null;
        inner.enabled = false;
        scroller.Tick(true, 0.1f, leftStickScrolling: false);
        Check(outer.Writes == 2 && inner.Writes == 1 && UnityEngine.Object.SearchCount == 1,
            "A disabled fallback ScrollRect must not make an otherwise unique active list ambiguous.");
        inner.enabled = true;
        scroller.Tick(true, 0.1f, leftStickScrolling: false);
        Check(outer.Writes == 2 && inner.Writes == 1 && UnityEngine.Object.SearchCount == 1,
            "A cached fallback must immediately become ambiguous when another list is enabled.");
        outer.enabled = false;
        scroller.Tick(true, 0.1f, leftStickScrolling: false);
        Check(outer.Writes == 2 && inner.Writes == 2 && UnityEngine.Object.SearchCount == 1,
            "A cached fallback must honor live component enable changes without rescanning.");
    }

    private static void RunDpadRepeatChecks()
    {
        var pad = new Gamepad();
        Gamepad.current = pad;
        var rect = new UnityEngine.UI.ScrollRect();
        UnityEngine.Object.Objects = new object[] { rect };
        UnityEngine.EventSystems.EventSystem.current = null;
        UnityEngine.Object.SearchCount = 0;
        var scroller = new ControllerPhoneScroller(message => throw new InvalidOperationException(message));

        pad.dpad.up.wasPressedThisFrame = true;
        pad.dpad.up.isPressed = true;
        pad.dpad.down.wasPressedThisFrame = true;
        pad.dpad.down.isPressed = true;
        scroller.Tick(true, 0.1f, dpadRepeatDelayMilliseconds: 200, dpadRepeatIntervalMilliseconds: 100);
        Check(rect.Writes == 0 && UnityEngine.Object.SearchCount == 0,
            "Conflicting D-pad directions must not scroll or trigger fallback object discovery.");
        pad.dpad.up.wasPressedThisFrame = false;
        pad.dpad.up.isPressed = false;
        pad.dpad.down.wasPressedThisFrame = false;
        pad.dpad.down.isPressed = false;
        scroller.Tick(true, 0.1f, dpadRepeatDelayMilliseconds: 200, dpadRepeatIntervalMilliseconds: 100);

        pad.dpad.down.wasPressedThisFrame = true;
        pad.dpad.down.isPressed = true;
        scroller.Tick(true, 0.1f, dpadRepeatDelayMilliseconds: 200, dpadRepeatIntervalMilliseconds: 100);
        Check(rect.Writes == 1, "A D-pad press must scroll immediately.");

        pad.dpad.down.wasPressedThisFrame = false;
        scroller.Tick(true, 0.1f, dpadRepeatDelayMilliseconds: 200, dpadRepeatIntervalMilliseconds: 100);
        Check(rect.Writes == 1, "The configured D-pad repeat delay must suppress early repeats.");
        scroller.Tick(true, 0.1f, dpadRepeatDelayMilliseconds: 200, dpadRepeatIntervalMilliseconds: 100);
        Check(rect.Writes == 2, "A held D-pad direction must repeat after the configured delay.");
        scroller.Tick(true, 0.05f, dpadRepeatDelayMilliseconds: 200, dpadRepeatIntervalMilliseconds: 100);
        scroller.Tick(true, 0.05f, dpadRepeatDelayMilliseconds: 200, dpadRepeatIntervalMilliseconds: 100);
        Check(rect.Writes == 3, "A held D-pad direction must repeat at the configured interval.");

        pad.dpad.down.isPressed = false;
        scroller.Tick(true, 0.1f, dpadRepeatDelayMilliseconds: 200, dpadRepeatIntervalMilliseconds: 100);
        Check(rect.Writes == 3, "Releasing D-pad input must stop repeat scrolling.");
        pad.dpad.down.wasPressedThisFrame = true;
        pad.dpad.down.isPressed = true;
        scroller.Tick(true, 0.1f, dpadRepeatDelayMilliseconds: 200, dpadRepeatIntervalMilliseconds: 100);
        Check(rect.Writes == 4, "A new D-pad press after release must scroll immediately.");
    }

    private static void RunPhoneSelectionOutsideScrollRectChecks()
    {
        var pad = new Gamepad();
        pad.dpad.down.wasPressedThisFrame = true;
        Gamepad.current = pad;

        var phoneRoot = new UnityEngine.Transform { name = "PhoneCanvas" };
        var list = new UnityEngine.UI.ScrollRect();
        list.gameObject.transform.Component = list;
        list.gameObject.transform.parent = phoneRoot;

        var selectedApp = new UnityEngine.GameObject();
        selectedApp.transform.name = "AppIcon";
        selectedApp.transform.parent = phoneRoot;
        UnityEngine.EventSystems.EventSystem.current = new()
        {
            currentSelectedGameObject = selectedApp
        };
        UnityEngine.Object.Objects = new object[] { list };
        UnityEngine.Object.SearchCount = 0;
        var scroller = new ControllerPhoneScroller(message => throw new InvalidOperationException(message));

        scroller.Tick(true, 0.1f);
        Check(list.Writes == 0 && UnityEngine.Object.SearchCount == 0,
            "D-pad navigation on a selected phone application outside the ScrollRect subtree must not trigger fallback scrolling or a scene search.");
        pad.dpad.down.wasPressedThisFrame = false;
        pad.dpad.up.wasPressedThisFrame = true;
        pad.rightStick.value = new FakeVector { y = -1 };
        scroller.Tick(true, 0.1f);
        Check(list.Writes == 1 && UnityEngine.Object.SearchCount == 1
            && Math.Abs(list.verticalNormalizedPosition - 0.35f) < 0.0001f,
            "A selected phone control must leave D-pad navigation to the game while analog input scrolls the fallback list.");
    }

    private static void RunStaggeredDpadConflictChecks()
    {
        var pad = new Gamepad();
        Gamepad.current = pad;
        UnityEngine.EventSystems.EventSystem.current = null;
        var rect = new UnityEngine.UI.ScrollRect();
        UnityEngine.Object.Objects = new object[] { rect };
        UnityEngine.Object.ThrowOnSearch = false;
        var scroller = new ControllerPhoneScroller(message => throw new InvalidOperationException(message));

        pad.dpad.up.isPressed = true;
        pad.dpad.up.wasPressedThisFrame = true;
        scroller.Tick(true, 0.1f);
        pad.dpad.up.wasPressedThisFrame = false;
        pad.dpad.down.isPressed = true;
        pad.dpad.down.wasPressedThisFrame = true;
        scroller.Tick(true, 0.1f);
        Check(rect.Writes == 1 && Math.Abs(rect.verticalNormalizedPosition - 0.62f) < 0.0001f,
            "A second, opposing held D-pad direction must not scroll even when repeat pulses are staggered.");
        pad.dpad.down.wasPressedThisFrame = false;
        pad.rightStick.value = new FakeVector { y = -1 };
        scroller.Tick(true, 0.1f);
        Check(rect.Writes == 2 && Math.Abs(rect.verticalNormalizedPosition - 0.47f) < 0.0001f,
            "Opposing held D-pad directions must not override right-stick scrolling.");
    }

    private static void RunHeldDpadSearchBackoffChecks()
    {
        var pad = new Gamepad();
        Gamepad.current = pad;
        UnityEngine.EventSystems.EventSystem.current = null;
        UnityEngine.Object.Objects = Array.Empty<object>();
        UnityEngine.Object.SearchCount = 0;
        UnityEngine.Object.ThrowOnSearch = false;
        var scroller = new ControllerPhoneScroller(message => throw new InvalidOperationException(message));
        pad.dpad.down.isPressed = true;
        pad.dpad.down.wasPressedThisFrame = true;
        scroller.Tick(true, 0.1f);
        pad.dpad.down.wasPressedThisFrame = false;
        for (int i = 0; i < 50; i++)
            scroller.Tick(true, 0.1f);
        Check(UnityEngine.Object.SearchCount >= 3 && UnityEngine.Object.SearchCount <= 4,
            "Holding D-pad input without a phone list must preserve empty-search backoff between repeat pulses.");
        int searches = UnityEngine.Object.SearchCount;
        pad.dpad.down.isPressed = false;
        scroller.Tick(true, 0.1f);
        pad.dpad.down.isPressed = true;
        pad.dpad.down.wasPressedThisFrame = true;
        scroller.Tick(true, 0.1f);
        Check(UnityEngine.Object.SearchCount == searches + 1,
            "Releasing and pressing D-pad input after an empty search must immediately retry discovery.");
    }

    private static void RunStickChecks()
    {
        var pad = new Gamepad();
        pad.leftStick.value = new FakeVector { y = 0.3f };
        pad.rightStick.value = new FakeVector { y = -0.8f };
        Gamepad.current = pad;
        var rect = new UnityEngine.UI.ScrollRect();
        rect.gameObject.transform.Component = rect;
        var child = new UnityEngine.GameObject();
        child.transform.parent = rect.gameObject.transform;
        UnityEngine.EventSystems.EventSystem.current = new()
        {
            currentSelectedGameObject = child
        };
        var scroller = new ControllerPhoneScroller(message => throw new InvalidOperationException(message));

        scroller.Tick(true, 0.1f);
        Check(rect.Writes == 1 && Math.Abs(rect.verticalNormalizedPosition - 0.38f) < 0.0001f,
            "The more strongly deflected right stick must scroll the selected phone list.");

        pad.rightStick.value = new FakeVector();
        scroller.Tick(true, 0.1f);
        Check(rect.Writes == 2 && Math.Abs(rect.verticalNormalizedPosition - 0.425f) < 0.0001f,
            "The left stick must continue to scroll when it is the active stick.");
    }

    private static void RunSeparatedStickChecks()
    {
        var pad = new Gamepad();
        Gamepad.current = pad;
        var rect = new UnityEngine.UI.ScrollRect();
        rect.gameObject.transform.Component = rect;
        UnityEngine.EventSystems.EventSystem.current = new()
        {
            currentSelectedGameObject = rect.gameObject
        };
        UnityEngine.Object.SearchCount = 0;
        var scroller = new ControllerPhoneScroller(message => throw new InvalidOperationException(message));

        pad.leftStick.value = new FakeVector { y = 1 };
        scroller.Tick(true, 0.1f, leftStickScrolling: false);
        Check(rect.Writes == 0 && UnityEngine.Object.SearchCount == 0,
            "Left-stick navigation must not scroll or search for a phone list when compatibility scrolling is disabled.");
        pad.rightStick.value = new FakeVector { y = -0.5f };
        scroller.Tick(true, 0.1f, leftStickScrolling: false);
        Check(rect.Writes == 1 && Math.Abs(rect.verticalNormalizedPosition - 0.425f) < 0.0001f,
            "Right-stick scrolling must work even when the left stick is deflected more strongly.");
        pad.rightStick.value = new FakeVector();
        scroller.Tick(true, 0.1f, leftStickScrolling: true);
        Check(rect.Writes == 2 && Math.Abs(rect.verticalNormalizedPosition - 0.575f) < 0.0001f,
            "The compatibility setting must restore left-stick phone scrolling.");
        scroller.Tick(true, 0.1f, leftStickScrolling: false);
        Check(rect.Writes == 2, "Disabling compatibility scrolling must stop left-stick scrolling immediately.");
    }

    private static void RunAccessorChecks()
    {
        var scroller = new ControllerPhoneScroller(message => throw new InvalidOperationException(message));
        MethodInfo getComponent = typeof(ControllerPhoneScroller).GetMethod("GetComponent",
            BindingFlags.NonPublic | BindingFlags.Instance)!;
        object first = new();
        object second = new();
        var typed = new TypedTransform { Component = first };
        var generic = new GenericTransform { Component = first };
        object? Invoke(object transform) => getComponent.Invoke(scroller,
            new object?[] { transform, typeof(UnityEngine.UI.ScrollRect) });

        Check(ReferenceEquals(Invoke(typed), first) && typed.GenericCalls == 0,
            "The typed GetComponent overload must take precedence.");
        IDictionary componentCache = Cache(scroller, "getComponentMethods");
        object cachedAccessor = componentCache[(typeof(TypedTransform), typeof(UnityEngine.UI.ScrollRect))]!;
        object? arguments = cachedAccessor.GetType().GetField("Item2")!.GetValue(cachedAccessor);
        typed.Component = second;
        Check(ReferenceEquals(Invoke(typed), second), "Typed component results must not be cached.");
        cachedAccessor = componentCache[(typeof(TypedTransform), typeof(UnityEngine.UI.ScrollRect))]!;
        Check(ReferenceEquals(arguments, cachedAccessor.GetType().GetField("Item2")!.GetValue(cachedAccessor)),
            "Repeated component lookups must reuse reflection arguments.");
        Check(ReferenceEquals(Invoke(generic), first), "Generic-only GetComponent must work.");
        generic.Component = second;
        Check(ReferenceEquals(Invoke(generic), second), "Generic component results must not be cached.");
        Check(Invoke(new MissingTransform()) == null && Invoke(new MissingTransform()) == null,
            "Missing GetComponent methods must be harmless.");
        Check(Cache(scroller, "getComponentMethods").Count == 3,
            "Typed, generic and missing methods must be cached separately by runtime type.");
        object? otherGeneric = getComponent.Invoke(scroller, new object?[] { generic, typeof(string) });
        Check(ReferenceEquals(otherGeneric, second) && generic.LastType == typeof(string),
            "Generic accessors must be cached separately for each requested component type.");

        MethodInfo readProperty = typeof(ControllerPhoneScroller).GetMethod("ReadProperty",
            BindingFlags.NonPublic | BindingFlags.Instance)!;
        var missing = new MissingTransform();
        readProperty.Invoke(scroller, new object?[] { missing, "missing", false });
        int count = Cache(scroller, "properties").Count;
        readProperty.Invoke(scroller, new object?[] { missing, "missing", false });
        Check(Cache(scroller, "properties").Count == count, "Missing properties must be cached.");
    }

    private static IDictionary Cache(ControllerPhoneScroller scroller, string name)
        => (IDictionary)typeof(ControllerPhoneScroller).GetField(name,
            BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(scroller)!;

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private sealed class TypedTransform
    {
        public object? Component { get; set; }
        public int GenericCalls { get; private set; }
        public object? GetComponent(Type type) => Component;
        public object? GetComponent<T>()
        {
            GenericCalls++;
            return Component;
        }
    }

    private sealed class GenericTransform
    {
        public object? Component { get; set; }
        public Type? LastType { get; private set; }
        public object? GetComponent<T>()
        {
            LastType = typeof(T);
            return Component;
        }
    }

    private sealed class MissingTransform { }
}
