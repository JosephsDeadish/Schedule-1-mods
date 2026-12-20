namespace UnityEngine
{
    public static class Object
    {
        public static object[] Objects { get; set; } = Array.Empty<object>();
        public static int SearchCount { get; set; }

        public static object[] FindObjectsOfType(Type type, bool includeInactive)
        {
            SearchCount++;
            return Objects;
        }
    }

    public sealed class GameObject
    {
        public bool activeInHierarchy { get; set; } = true;
        public Transform transform { get; } = new();
    }

    public sealed class Transform
    {
        public string name { get; set; } = "Phone";
        public Transform? parent { get; set; }
        public object? Component { get; set; }
        public object? GetComponent(Type type) => Component;
    }
}

namespace UnityEngine.UI
{
    public sealed class ScrollRect
    {
        private float position = 0.5f;
        public UnityEngine.GameObject gameObject { get; } = new();
        public bool vertical { get; set; } = true;
        public int Writes { get; private set; }
        public float verticalNormalizedPosition
        {
            get => position;
            set { position = value; Writes++; }
        }
    }
}

namespace UnityEngine.EventSystems
{
    public sealed class EventSystem
    {
        public static EventSystem? current { get; set; }
        public UnityEngine.GameObject? currentSelectedGameObject { get; set; }
    }
}
