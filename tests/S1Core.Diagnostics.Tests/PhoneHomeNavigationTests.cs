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
        var d = icons.Add(30, 0);
        var e = icons.Add(2, -10);
        var f = icons.Add(12, -10);
        var home = new Home { uiPanel = panel, appIconContainer = icons };
        var navigation = new PhoneHomeNavigation(typeof(Selectable), typeof(Button), typeof(ScrollRect));
        navigation.SetHome(home, true);
        Check(a.TypedCalls > 0 && a.GenericCalls == 0,
            "Icon discovery must prefer the non-generic GetComponent(Type) overload when present.");
        var genericOnly = new GenericOnly();
        var component = typeof(PhoneHomeNavigation).GetMethod("Component", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Check(ReferenceEquals(component.Invoke(navigation, new object[] { genericOnly, typeof(Selectable) }), genericOnly.Value),
            "Icon discovery must also support generic-only component accessors.");
        Check(ReferenceEquals(panel.scrollRect, icons.scroll),
            "The native panel must use its enclosing scroll rect for scroll-to-selection.");
        Check(panel.Adds == 5 && disabled.Selectable.ParentPanel == null,
            "Active interactable icons, including offscreen icons, must join the native panel.");

        panel.CurrentSelectedSelectable = a.Selectable;
        Move(1, 0, b, "Navigation must select the adjacent icon.");
        Move(1, 0, d, "Navigation must skip disabled icons.");
        panel.CurrentSelectedSelectable = a.Selectable;
        Move(0, -1, e, "Navigation must use the actual layout for an irregular second row.");
        Move(1, 0, f, "Navigation must reach the end of an incomplete row.");
        Check(navigation.TryNavigate(panel, new Point(1, 0), out bool moved) && !moved
            && ReferenceEquals(panel.CurrentSelectedSelectable, f.Selectable),
            "An incomplete row must not wrap or send duplicate native movement.");

        var added = icons.Add(23, -10);
        Move(1, 0, added, "A dynamically registered offscreen icon must be found on the next navigation.");
        icons.items.Remove(added);
        panel.CurrentSelectedSelectable = e.Selectable;
        icons.items.Reverse();
        Move(1, 0, f, "Reordering and removing icons must use the current layout.");
        Check(panel.LastScroll, "Native selection must request scroll-to-selection.");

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

        Console.WriteLine("Phone home navigation checks passed.");

        void Move(float x, float y, Icon expected, string message)
        {
            Check(navigation.TryNavigate(panel, new Point(x, y), out bool moved) && moved
                && ReferenceEquals(panel.CurrentSelectedSelectable, expected.Selectable), message);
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
        public Panel? ParentPanel { get; set; }
        public bool CanBeSelected = true;
        public bool isActiveAndEnabled = true;
    }
    private sealed class Panel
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
    private sealed record Point(float x, float y);
}
