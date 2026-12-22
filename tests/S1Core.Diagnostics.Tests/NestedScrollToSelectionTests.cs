using CompatibilityHelper;

internal static class NestedScrollToSelectionTests
{
    internal static void Run()
    {
        var viewport = new Rect(new Vector3(-50, -50), new Vector3(50, 50));
        var content = new Rect(new Vector3(-50, -150), new Vector3(50, 150));
        var inner = new ScrollRect(viewport, content);
        var outer = new ScrollRect(viewport, content);
        var innerHost = new Transform { Scroll = inner };
        var outerHost = new Transform { Scroll = outer };
        innerHost.parent = outerHost;
        var selectedRect = new Rect(new Vector3(-10, -85), new Vector3(10, -65));
        var selectedTransform = new Transform { Rect = selectedRect, parent = innerHost };
        var selectable = new Selectable { transform = selectedTransform };
        var scroller = new NestedScrollToSelection(typeof(ScrollRect), typeof(Vector3), typeof(Rect));

        scroller.OnSelected(selectable);
        Check(inner.VerticalWrites == 1 && outer.VerticalWrites == 1
            && inner.verticalNormalizedPosition < 0.5f && outer.verticalNormalizedPosition < 0.5f,
            "The selected control must be scrolled into view through every ancestor ScrollRect.");
        scroller.OnSelected(selectable);
        Check(inner.VerticalWrites == 1 && outer.VerticalWrites == 1,
            "Repeated selection notifications for the same control must not cause scroll jitter.");

        var reentrantInner = new ScrollRect(viewport, content);
        var reentrantOuter = new ScrollRect(viewport, content);
        var reentrantInnerHost = new Transform { Scroll = reentrantInner };
        var reentrantOuterHost = new Transform { Scroll = reentrantOuter };
        reentrantInnerHost.parent = reentrantOuterHost;
        var reentrantSelected = new Selectable
        {
            transform = new Transform { Rect = selectedRect, parent = reentrantInnerHost }
        };
        var callbackSelected = new Selectable
        {
            transform = new Transform { Rect = selectedRect, parent = reentrantInnerHost }
        };
        var reentrantScroller = new NestedScrollToSelection(typeof(ScrollRect), typeof(Vector3), typeof(Rect));
        reentrantInner.OnVerticalWrite = () =>
        {
            reentrantInner.OnVerticalWrite = null;
            reentrantScroller.OnSelected(callbackSelected);
        };
        reentrantScroller.OnSelected(reentrantSelected);
        Check(reentrantInner.VerticalWrites == 1 && reentrantOuter.VerticalWrites == 1,
            "Selection callbacks raised while scrolling must not recursively scroll nested panels.");

        selectedRect.SetCorners(new Vector3(70, 0), new Vector3(90, 20));
        selectedTransform.parent = new Transform { Scroll = new ScrollRect(
            new Rect(new Vector3(-50, -50), new Vector3(50, 50)),
            new Rect(new Vector3(-150, -50), new Vector3(150, 50))) };
        selectedTransform.parent.Scroll.horizontal = true;
        scroller.OnSelected(new Selectable { transform = selectedTransform });
        var horizontal = selectedTransform.parent.Scroll!;
        Check(horizontal.HorizontalWrites == 1 && horizontal.horizontalNormalizedPosition > 0.5f,
            "Horizontal visibility must be calculated in viewport coordinates and respect scroll bounds.");
        Console.WriteLine("Nested scroll-to-selection checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private sealed class Selectable { public Transform transform = null!; }
    private sealed class Transform
    {
        public Transform? parent;
        public Rect? Rect;
        public ScrollRect? Scroll;
        public object? GetComponent(Type type)
            => type == typeof(Rect) ? Rect : type == typeof(ScrollRect) ? Scroll : null;
    }
    private sealed class ScrollRect
    {
        public readonly GameObject gameObject = new();
        public bool isActiveAndEnabled = true;
        public bool vertical { get; set; } = true;
        public bool horizontal { get; set; }
        public Rect viewport;
        public Rect content;
        private float verticalPosition = 0.5f;
        private float horizontalPosition = 0.5f;
        public int VerticalWrites;
        public int HorizontalWrites;
        public Action? OnVerticalWrite;
        public float verticalNormalizedPosition
        {
            get => verticalPosition;
            set { verticalPosition = value; VerticalWrites++; OnVerticalWrite?.Invoke(); }
        }
        public float horizontalNormalizedPosition
        {
            get => horizontalPosition;
            set { horizontalPosition = value; HorizontalWrites++; }
        }
        public ScrollRect(Rect viewport, Rect content) { this.viewport = viewport; this.content = content; }
    }
    private sealed class GameObject { public bool activeInHierarchy = true; }
    private sealed class Rect
    {
        private Vector3 lowerLeft = new(0, 0), upperRight = new(0, 0);
        public Rect rect => this;
        public float xMin => lowerLeft.x;
        public float xMax => upperRight.x;
        public float yMin => lowerLeft.y;
        public float yMax => upperRight.y;
        public Vector3[] corners = new Vector3[4];
        public Rect(Vector3 lowerLeft, Vector3 upperRight) => SetCorners(lowerLeft, upperRight);
        public void SetCorners(Vector3 low, Vector3 high)
        {
            lowerLeft = low;
            upperRight = high;
            corners = new[]
            {
                new Vector3(low.x, low.y), new Vector3(low.x, high.y),
                new Vector3(high.x, high.y), new Vector3(high.x, low.y)
            };
        }
        public void GetWorldCorners(Vector3[] target) => Array.Copy(corners, target, 4);
        public Vector3 InverseTransformPoint(Vector3 point) => point;
    }
    private sealed class Vector3
    {
        public float x, y;
        public Vector3(float x, float y) { this.x = x; this.y = y; }
    }
}
