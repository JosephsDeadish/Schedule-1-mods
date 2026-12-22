using System.Reflection;
using System.Reflection.Emit;
using CompatibilityHelper;
using UnityEngine.InputSystem;

internal static class ControllerCompatibilityTests
{
    internal static void Run()
    {
        NullReferencesAreNotActions();
        MissingTypesAreRetriedAfterAssemblyLoad();
        Console.WriteLine("Controller compatibility checks passed.");
    }

    private static void NullReferencesAreNotActions()
    {
        var reference = new NullActionReference();
        Check(!ControllerCompatibility.WasActionPressedThisFrame(reference),
            "A reference with a null action must not be treated as an action.");
        Check(!ControllerCompatibility.WasGamepadActionPressedThisFrame(reference),
            "A reference with a null action must not report a gamepad press.");
        Check(ControllerCompatibility.GetBindingDisplayString(reference) == null,
            "A reference with a null action must not report a binding.");
        Check(reference.Calls == 0, "A null reference's action-like members must not be invoked.");

        reference.action = new ActionStub();
        Check(ControllerCompatibility.WasActionPressedThisFrame(reference),
            "A reference whose action becomes available must use the live action.");
        Check(ControllerCompatibility.GetBindingDisplayString(reference) == "Gamepad:action",
            "Binding lookup must use the live action.");
    }

    private static void MissingTypesAreRetriedAfterAssemblyLoad()
    {
        const string typeName = "LateInputSystem.TestDevice";
        MethodInfo findType = typeof(ControllerCompatibility).GetMethod("FindInputSystemType",
            BindingFlags.Static | BindingFlags.NonPublic)!;
        int searches = 0;
        var cache = new AssemblyAwareCache<Type>(() =>
        {
            searches++;
            return (Type?)findType.Invoke(null, new object[] { typeName });
        });

        Check(cache.Value == null, "A missing type must return null.");
        // The first lookup can itself load assemblies, so stabilize before checking a cache hit.
        _ = cache.Value;
        int warmedSearches = searches;
        Check(cache.Value == null && searches == warmedSearches,
            "A missing type must not trigger an assembly scan on every call.");

        AssemblyBuilder assembly = AssemblyBuilder.DefineDynamicAssembly(
            new AssemblyName("LateInputSystemTest"), AssemblyBuilderAccess.Run);
        Type lateType = assembly.DefineDynamicModule("Main").DefineType(typeName,
            TypeAttributes.Public).CreateType()!;
        Check(cache.Value == lateType && searches > warmedSearches,
            "A type loaded after a miss must be discovered.");
        int successfulSearches = searches;
        _ = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("AnotherLateAssembly"),
            AssemblyBuilderAccess.Run);
        Check(cache.Value == lateType && searches == successfulSearches,
            "Successful lookups must remain cached across assembly loads.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private sealed class NullActionReference
    {
        public ActionStub? action { get; set; }
        public int Calls { get; private set; }
        public object activeControl => new ControlStub { device = new Gamepad() };
        public bool WasPressedThisFrame() { Calls++; return true; }
        public string GetBindingDisplayString(string scheme) { Calls++; return scheme; }
    }

    private sealed class ActionStub
    {
        public bool WasPressedThisFrame() => true;
        public string GetBindingDisplayString(string scheme) => $"{scheme}:action";
    }

    private sealed class ControlStub
    {
        public object? device { get; set; }
    }
}
