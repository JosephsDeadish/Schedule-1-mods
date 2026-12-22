using CompatibilityHelper;

internal static class ControllerUiFocusManagerTests
{
    internal static void Run()
    {
        var manager = new ControllerUiFocusManager();
        object home = new(), homeSelection = new(), app = new(), appSelection = new();
        object modal = new(), modalSelection = new(), replaced = new();
        object? selected = homeSelection;
        object? scroll = "home-scroll";
        object activeScope = home;
        var restoredScroll = new List<object>();
        int scrollRequests = 0;
        bool homeSelectionValid = true;
        IDisposable homeToken = manager.Push(home,
            () => selected,
            candidate => (ReferenceEquals(candidate, homeSelection) && homeSelectionValid)
                || ReferenceEquals(candidate, replaced),
            candidate => { selected = candidate; activeScope = home; },
            () => scroll,
            state => { restoredScroll.Add(state); scroll = state; },
            () => homeSelectionValid ? homeSelection : replaced,
            candidate => ReferenceEquals(candidate, home) || ReferenceEquals(candidate, homeSelection)
                || ReferenceEquals(candidate, replaced),
            _ => scrollRequests++);
        Check(ReferenceEquals(manager.ActiveScope, home), "Home scope should become active.");
        using (manager.Push(app,
            () => selected,
            candidate => ReferenceEquals(candidate, appSelection),
            candidate => { selected = candidate; activeScope = app; },
            () => scroll,
            state => { restoredScroll.Add(state); scroll = state; },
            () => appSelection,
            candidate => ReferenceEquals(candidate, app) || ReferenceEquals(candidate, appSelection),
            _ => scrollRequests++))
        {
            Check(ReferenceEquals(selected, appSelection), "Opening an app must select its valid default.");
            Check(!manager.AllowsSelection(homeSelection) && manager.AllowsSelection(appSelection),
                "Focus must not escape the active app scope.");
            scroll = "app-scroll";
            using (manager.Push(modal,
                () => selected,
                candidate => ReferenceEquals(candidate, modalSelection),
                candidate => { selected = candidate; activeScope = modal; },
                () => scroll,
                state => { restoredScroll.Add(state); scroll = state; },
                () => modalSelection,
                candidate => ReferenceEquals(candidate, modal) || ReferenceEquals(candidate, modalSelection),
                _ => scrollRequests++))
            {
                Check(ReferenceEquals(selected, modalSelection) && !manager.AllowsSelection(appSelection),
                    "Nested modal focus must trap selection.");
                scroll = "modal-scroll";
            }
            Check(ReferenceEquals(selected, appSelection) && Equals(scroll, "app-scroll"),
                "Closing a modal must restore app selection and scroll state.");
        }
        Check(ReferenceEquals(selected, homeSelection) && Equals(scroll, "home-scroll"),
            "Closing an app must restore the home selection and scroll state.");
        Check(restoredScroll.Count == 2, "Each focus pop should restore exactly one prior scroll state.");
        Check(scrollRequests >= 4, "Focus entry and restoration should request selected-control visibility.");

        homeSelectionValid = false;
        using (manager.Push(app,
            () => selected,
            candidate => ReferenceEquals(candidate, appSelection),
            candidate => selected = candidate,
            findDefault: () => appSelection))
        {
            homeSelectionValid = false;
        }
        Check(ReferenceEquals(selected, replaced),
            "If a previous control is destroyed or disabled, focus must fall back to a valid default.");
        homeToken.Dispose();
        Check(manager.ActiveScope == null, "Disposing the base focus scope must clear focus ownership.");
        IDisposable staleToken = manager.Push(home,
            () => selected,
            candidate => ReferenceEquals(candidate, homeSelection),
            candidate => selected = candidate);
        manager.Reset();
        staleToken.Dispose();
        Check(manager.ActiveScope == null,
            "Resetting for a scene change must invalidate scopes and stale disposal tokens.");

        object baseScope = new(), baseSelection = new();
        object nativeScope = new(), nativeSelection = new();
        object externalScope = new(), externalSelection = new();
        selected = baseSelection;
        IDisposable baseToken = manager.Push(baseScope, () => selected,
            candidate => ReferenceEquals(candidate, baseSelection),
            candidate => selected = candidate,
            contains: candidate => ReferenceEquals(candidate, baseSelection));
        IDisposable nativeToken = manager.Push(nativeScope, () => selected,
            candidate => ReferenceEquals(candidate, nativeSelection),
            candidate => selected = candidate,
            contains: candidate => ReferenceEquals(candidate, nativeSelection));
        IDisposable externalToken = manager.Push(externalScope, () => selected,
            candidate => ReferenceEquals(candidate, externalSelection),
            candidate => selected = candidate,
            contains: candidate => ReferenceEquals(candidate, externalSelection));
        manager.Abandon(nativeToken);
        Check(ReferenceEquals(manager.ActiveScope, externalScope)
            && manager.AllowsSelection(externalSelection),
            "Abandoning a UI-owned scope must preserve unrelated active focus scopes.");
        externalToken.Dispose();
        Check(ReferenceEquals(manager.ActiveScope, baseScope)
            && ReferenceEquals(selected, baseSelection),
            "Disposing the unrelated scope must still restore the surviving base scope.");
        baseToken.Dispose();

        Console.WriteLine("Controller UI focus manager checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
