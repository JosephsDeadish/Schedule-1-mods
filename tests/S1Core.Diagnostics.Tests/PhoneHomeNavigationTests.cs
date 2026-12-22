using CompatibilityHelper;
using System.Reflection;

internal static class PhoneHomeNavigationTests
{
    internal static void Run()
    {
        var panel = new Panel();
        var icons = new Container();
        var a = icons.Add(0, 0);
        var b = icons.Add(10, 0);
        var disabled = icons.Add(20, 0);
        disabled.Button.interactable = false;
        var hidden = icons.Add(40, 0);
        hidden.transform.group.alpha = 0;
        var d = icons.Add(30, 0);
        var e = icons.Add(2, -10);
        var f = icons.Add(12, -10);
        var home = new Home { uiPanel = panel, appIconContainer = icons };
        var navigation = new PhoneHomeNavigation(typeof(UIPanel), typeof(Selectable), typeof(Button), typeof(ScrollRect), typeof(CanvasGroup));
        navigation.SetHome(home, true);
        Check(a.TypedCalls > 0 && a.GenericCalls == 0,
            "Icon discovery must prefer the non-generic GetComponent(Type) overload when present.");
        var genericOnly = new GenericOnly();
        var component = typeof(PhoneHomeNavigation).GetMethod("Component", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Check(ReferenceEquals(component.Invoke(navigation, new object[] { genericOnly, typeof(Selectable) }), genericOnly.Value),
            "Icon discovery must also support generic-only component accessors.");
        Check(ReferenceEquals(panel.scrollRect, icons.scroll),
            "The native panel must use its enclosing scroll rect for scroll-to-selection.");
        Check(panel.Adds == 5 && disabled.Selectable.ParentPanel == null && hidden.Selectable.ParentPanel == null,
            "Active interactable icons, including offscreen icons, must join the native panel.");

        panel.CurrentSelectedSelectable = a.Selectable;
        Move(1, 0, b, "Navigation must select the adjacent icon.");
        int graphBuilds = navigation.GraphBuildCount;
        Move(1, 0, d, "Navigation must skip disabled icons.");
        Check(navigation.GraphBuildCount == graphBuilds,
            "Navigation relationships must be cached until icon layout or eligibility changes.");
        panel.CurrentSelectedSelectable = a.Selectable;
        Move(0, -1, e, "Navigation must use the actual layout for an irregular second row.");
        Move(1, 0, f, "Navigation must reach the end of an incomplete row.");
        Move(1, 0, a, "An incomplete row must use deterministic fallback navigation instead of becoming a dead end.");
        panel.CurrentSelectedSelectable = f.Selectable;
        navigation.SetHome(home, false);
        navigation.SetHome(home, true);
        Check(ReferenceEquals(panel.CurrentSelectedSelectable, f.Selectable),
            "Returning from an application must restore the previously selected home app.");
        graphBuilds = navigation.GraphBuildCount;

        var added = icons.Add(23, -10);
        panel.CurrentSelectedSelectable = f.Selectable;
        Move(1, 0, added, "A dynamically registered offscreen icon must be found on the next navigation.");
        Check(navigation.GraphBuildCount == graphBuilds + 1,
            "Adding an icon must rebuild relationships once on the next navigation.");
        icons.items.Remove(added);
        panel.CurrentSelectedSelectable = e.Selectable;
        icons.items.Reverse();
        Move(1, 0, f, "Reordering and removing icons must use the current layout.");
        Check(panel.LastScroll, "Native selection must request scroll-to-selection.");
        panel.CurrentSelectedSelectable = d.Selectable;
        icons.items.Remove(d);
        Check(navigation.TryNavigate(panel, new Point(1, 0), out bool restored)
            && restored && ReferenceEquals(panel.CurrentSelectedSelectable, b.Selectable),
            "Removing the selected app must restore focus to the nearest remaining application.");

        var other = new Panel();
        Check(!navigation.TryNavigate(other, new Point(1, 0), out _),
            "Other app and modal panels must keep native navigation.");
        navigation.SetHome(home, false);
        Check(panel.scrollRect == null, "Closing must restore only the scroll link installed by this repair.");
        Check(!navigation.TryNavigate(panel, new Point(1, 0), out _),
            "Closing the home screen must restore native navigation.");
        var existingScroll = new ScrollRect();
        panel.scrollRect = existingScroll;
        navigation.SetHome(home, true);
        navigation.SetHome(home, false);
        Check(ReferenceEquals(panel.scrollRect, existingScroll),
            "An existing scroll link must be left unchanged.");
        panel.scrollRect = null;
        navigation.SetHome(home, true);
        panel.scrollRect = existingScroll;
        navigation.SetHome(home, false);
        Check(ReferenceEquals(panel.scrollRect, existingScroll),
            "A scroll link changed by another integration must not be overwritten on close.");

        var uneven = new Container();
        var unevenPanel = new Panel();
        var origin = uneven.Add(0, 0);
        var near = uneven.Add(10, 5);
        uneven.Add(12, 0);
        navigation.SetHome(new Home { uiPanel = unevenPanel, appIconContainer = uneven }, true);
        unevenPanel.CurrentSelectedSelectable = origin.Selectable;
        Check(navigation.TryNavigate(unevenPanel, new Point(1, 0), out bool irregularMoved)
            && irregularMoved && ReferenceEquals(unevenPanel.CurrentSelectedSelectable, near.Selectable),
            "A closer icon in the navigation cone must not be skipped for a farther aligned icon.");

        foreach (int appCount in new[] { 25, 50, 100 })
            CheckAllReachable(appCount);
        CheckAllReachable(1);
        CheckAllReachable(12, singleRow: true);
        CheckAllReachable(12, singleColumn: true);

        Console.WriteLine("Phone home navigation checks passed.");

        void Move(float x, float y, Icon expected, string message)
        {
            Check(navigation.TryNavigate(panel, new Point(x, y), out bool moved) && moved
                && ReferenceEquals(panel.CurrentSelectedSelectable, expected.Selectable), message);
        }

        void CheckAllReachable(int count, bool singleRow = false, bool singleColumn = false)
        {
            var largeIcons = new Container();
            var largePanel = new Panel();
            for (int i = 0; i < count; i++)
                largeIcons.Add(singleColumn ? 0 : singleRow ? i * 13 : (i % 7) * 13 + (i % 3),
                    singleColumn ? -i * 13 : singleRow ? 0 : -(i / 7) * 11 - (i % 4));
            navigation.SetHome(new Home { uiPanel = largePanel, appIconContainer = largeIcons }, true);
            for (int source = 0; source < count; source++)
            {
                var visited = new bool[count];
                var queue = new Queue<int>();
                visited[source] = true;
                queue.Enqueue(source);
                while (queue.Count > 0)
                {
                    int currentIndex = queue.Dequeue();
                    largePanel.CurrentSelectedSelectable = largeIcons.items[currentIndex].Selectable;
                    foreach (Point direction in new[] { new Point(1, 0), new Point(-1, 0), new Point(0, 1), new Point(0, -1) })
                    {
                        Check(navigation.TryNavigate(largePanel, direction, out bool changed)
                            && (changed || count == 1),
                            $"A {count}-application layout must always provide a deterministic move unless it has one app.");
                        int next = largeIcons.items.FindIndex(icon =>
                            ReferenceEquals(icon.Selectable, largePanel.CurrentSelectedSelectable));
                        if (next >= 0 && !visited[next])
                        {
                            visited[next] = true;
                            queue.Enqueue(next);
                        }
                    }
                }
                Check(visited.All(value => value),
                    $"Every one of {count} eligible applications must be reachable from application {source}.");
            }
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private sealed class Home
    {
        public Panel? uiPanel;
        public Container? appIconContainer;
    }

    private sealed class Container
    {
        public readonly List<Icon> items = new();
        public readonly ScrollRect scroll = new();
        public int childCount => items.Count;
        public Icon GetChild(int index) => items[index];
        public T? GetComponentInParent<T>() where T : class => scroll as T;
        public Icon Add(float x, float y)
        {
            var icon = new Icon(x, y);
            items.Add(icon);
            return icon;
        }
    }

    private sealed class Icon
    {
        public readonly Selectable Selectable = new();
        public readonly Button Button = new();
        public readonly GameObject gameObject = new();
        public readonly Transform transform = new();
        public int TypedCalls;
        public int GenericCalls;
        public Point localPosition { get; }
        public Icon(float x, float y) => localPosition = new Point(x, y);
        public object? GetComponent(Type type)
        {
            TypedCalls++;
            return type == typeof(Selectable) ? Selectable : type == typeof(Button) ? Button : null;
        }
        public T? GetComponent<T>() where T : class
        {
            GenericCalls++;
            return typeof(T) == typeof(Selectable) ? Selectable as T : Button as T;
        }
    }

    private sealed class Transform
    {
        public readonly CanvasGroup group = new();
        public object? GetComponent(Type type) => type == typeof(CanvasGroup) ? group : null;
        public T? GetComponentInParent<T>() where T : class => group as T;
    }

    private sealed class CanvasGroup
    {
        public float alpha = 1;
        public bool interactable = true;
    }

    private sealed class GenericOnly
    {
        public readonly Selectable Value = new();
        public T? GetComponent<T>() where T : class => Value as T;
    }

    private sealed class GameObject { public bool activeInHierarchy = true; }
    private sealed class ScrollRect { }
    private sealed class Button
    {
        public bool interactable = true;
        public bool IsInteractable() => interactable;
    }
    private sealed class Selectable
    {
        public UIPanel? ParentPanel { get; set; }
        public bool CanBeSelected = true;
        public bool isActiveAndEnabled = true;
    }
    private class UIPanel
    {
        public int Adds;
        public bool LastScroll;
        public ScrollRect? scrollRect;
        public Selectable? CurrentSelectedSelectable { get; set; }
        public bool AddSelectable(Selectable selectable)
        {
            Adds++;
            selectable.ParentPanel = this;
            return true;
        }
        public void SelectSelectable(Selectable selectable, bool scrollToSelectable)
        {
            CurrentSelectedSelectable = selectable;
            LastScroll = scrollToSelectable;
        }
    }
    private sealed class Panel : UIPanel { }
    private sealed record Point(float x, float y);
}
