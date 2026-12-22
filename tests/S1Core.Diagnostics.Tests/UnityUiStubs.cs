namespace UnityEngine
{
    public class Component
    {
    }

    public static class Object
    {
        public static object[] Objects { get; set; } = Array.Empty<object>();
        public static int SearchCount { get; set; }
        public static bool ThrowOnSearch { get; set; }
        public static bool? IncludeInactive { get; set; }

        public static object[] FindObjectsOfType(Type type, bool includeInactive)
        {
            SearchCount++;
            IncludeInactive = includeInactive;
            if (ThrowOnSearch)
                throw new InvalidOperationException("Search failed.");
            return Objects;
        }
    }

    public enum KeyCode
    {
        E
    }

    public static class Input
    {
        public static bool GetKey(KeyCode key) => false;
        public static bool GetKeyDown(KeyCode key) => false;
        public static bool GetKeyUp(KeyCode key) => false;
        public static float GetAxis(string axis) => 0;
        public static bool GetButton(string button) => false;
        public static bool GetMouseButton(int button) => false;
        public static float mouseScrollDelta => 0;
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

namespace Il2CppSystem
{
    public sealed class Type(System.Type managedType)
    {
        public System.Type ManagedType { get; } = managedType;
    }
}

namespace Il2CppInterop.Runtime
{
    public static class Il2CppType
    {
        public static bool ReturnNull { get; set; }
        public static bool ThrowOnConvert { get; set; }

        public static Il2CppSystem.Type? From(System.Type type)
        {
            if (ThrowOnConvert)
                throw new InvalidOperationException("Conversion failed.");
            return ReturnNull ? null : new Il2CppSystem.Type(type);
        }
    }
}

namespace UnityEngine.UI
{
    public class Selectable
    {
        public int navigation { get; set; }
    }

    public sealed class Button : Selectable
    {
        public ButtonClickedEvent onClick { get; } = new();
        public sealed class ButtonClickedEvent { }
    }

    public sealed class ScrollRect
    {
        private float position = 0.5f;
        public UnityEngine.GameObject gameObject { get; } = new();
        public bool enabled { get; set; } = true;
        public bool isActiveAndEnabled => enabled && gameObject.activeInHierarchy;
        public bool vertical { get; set; } = true;
        public bool horizontal { get; set; } = true;
        public int Writes { get; private set; }
        public bool ThrowOnWrite { get; set; }
        public float verticalNormalizedPosition
        {
            get => position;
            set
            {
                if (ThrowOnWrite)
                    throw new InvalidOperationException("Write failed.");
                position = value;
                Writes++;
            }
        }
        private float horizontalPosition = 0.5f;
        public int HorizontalWrites { get; private set; }
        public float horizontalNormalizedPosition
        {
            get => horizontalPosition;
            set
            {
                if (ThrowOnWrite)
                    throw new InvalidOperationException("Write failed.");
                horizontalPosition = value;
                HorizontalWrites++;
            }
        }
    }
}

namespace UnityEngine.EventSystems
{
    public sealed class EventTrigger { }

    public interface IPointerClickHandler { }
    public interface IBeginDragHandler { }
    public interface IDragHandler { }
    public interface IEndDragHandler { }
    public interface IDropHandler { }
    public interface IScrollHandler { }
    public interface ISelectHandler { }
    public interface IDeselectHandler { }
    public interface IMoveHandler { }
    public interface ISubmitHandler { }
    public interface ICancelHandler { }

    public sealed class EventSystem
    {
        public static EventSystem? current { get; set; }
        public UnityEngine.GameObject? currentSelectedGameObject { get; set; }
    }
}
