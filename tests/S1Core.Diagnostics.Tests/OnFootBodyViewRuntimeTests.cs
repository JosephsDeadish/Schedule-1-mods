using System.Collections;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using CompatibilityHelper;

internal static class OnFootBodyViewRuntimeTests
{
    internal static void Run()
    {
        OnFootBodyViewRuntime.SetGameplaySceneLoaded(false);
        Check(OnFootBodyViewRuntime.Capture() == null,
            "The first-person body view must not capture or mutate a player in the menu.");
        OnFootBodyViewRuntime.SetGameplaySceneLoaded(true);
        try
        {
            LateTypeLookup();
            MissingMembersFailClosed();
            LiveCaptureAndMetadata();
            FacialRenderersAreScopedAndRestored();
            ReuseAndLiveGates();
            CollectedCachePreservesOwnerEquality();
            ReplacementAndHandoff();
        }
        finally
        {
            OnFootBodyViewRuntime.SetGameplaySceneLoaded(false);
        }
        Console.WriteLine("On-foot body view runtime metadata checks passed.");
    }

    private static void FacialRenderersAreScopedAndRestored()
    {
        var avatar = new FacialAvatar();
        avatar.FacialRenderer.bounds = new Il2CppUnityEngine.Bounds(
            new Il2CppUnityEngine.Vector3(0.1f, 0, 0),
            new Il2CppUnityEngine.Vector3(0.1f, 0.1f, 0.1f));
        avatar.TorsoRenderer.bounds = new Il2CppUnityEngine.Bounds(
            new Il2CppUnityEngine.Vector3(0, -1, 0),
            new Il2CppUnityEngine.Vector3(0.5f, 0.5f, 0.5f));
        avatar.DisabledFaceRenderer.enabled = false;
        var player = new ScheduleOne.PlayerScripts.Player { Avatar = avatar };
        ScheduleOne.PlayerScripts.Player.Local = player;
        ScheduleOne.PlayerScripts.PlayerCamera.Instance = new ScheduleOne.PlayerScripts.PlayerCamera();
        var controller = new OnFootBodyViewController(OnFootBodyViewRuntime.Capture, _ => { });
        try
        {
            controller.Tick(true);
            Check(avatar.FacialRenderer.shadowCastingMode == Il2CppUnityEngine.ShadowCastingMode.ShadowsOnly,
                "A small enabled renderer at the local avatar's head should remain shadow-only in first person.");
            Check(avatar.TorsoRenderer.shadowCastingMode == Il2CppUnityEngine.ShadowCastingMode.On
                  && avatar.DisabledFaceRenderer.shadowCastingMode == Il2CppUnityEngine.ShadowCastingMode.On,
                "Body renderers and disabled facial renderers must not be changed.");

            controller.Tick(false);
            Check(avatar.FacialRenderer.shadowCastingMode == Il2CppUnityEngine.ShadowCastingMode.On,
                "The original facial renderer shadow mode must be restored when body view ends.");
        }
        finally
        {
            ScheduleOne.PlayerScripts.Player.Local = null;
            ScheduleOne.PlayerScripts.PlayerCamera.Instance = null;
        }
    }

    private static void CollectedCachePreservesOwnerEquality()
    {
        var avatar = new TypedAvatar();
        var player = new ScheduleOne.PlayerScripts.Player { Avatar = avatar };
        ScheduleOne.PlayerScripts.Player.Local = player;
        ScheduleOne.PlayerScripts.PlayerCamera.Instance = new ScheduleOne.PlayerScripts.PlayerCamera();
        var controller = new OnFootBodyViewController(OnFootBodyViewRuntime.Capture, _ => { });
        try
        {
            OnFootBodyViewBinding original = OnFootBodyViewRuntime.Capture()!;
            controller.Tick(true);
            WeakReference<OnFootBodyViewBinding> cached = CaptureWeakly();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Check(!cached.TryGetTarget(out _), "The transient cached binding should be collectible.");

            OnFootBodyViewBinding recaptured = OnFootBodyViewRuntime.Capture()!;
            Check(!ReferenceEquals(original.OwnerKey, recaptured.OwnerKey)
                  && Equals(original.OwnerKey, recaptured.OwnerKey),
                "A recreated owner key must compare equal by value.");
            int writes = player.MeshWrites;
            controller.Tick(true);
            Check(player.MeshWrites == writes && player.ThirdPersonMeshesVisibleToLocalPlayer
                  && avatar.Effects.DisableHead && !controller.HasFailed,
                "Collecting the cache must not trigger restoration or reacquisition.");
            controller.Tick(false);
            Check(!player.ThirdPersonMeshesVisibleToLocalPlayer && !avatar.Effects.DisableHead,
                "The original binding must remain available for restoration.");
        }
        finally
        {
            ScheduleOne.PlayerScripts.Player.Local = null;
            ScheduleOne.PlayerScripts.PlayerCamera.Instance = null;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<OnFootBodyViewBinding> CaptureWeakly()
    {
        OnFootBodyViewBinding binding = OnFootBodyViewRuntime.Capture()!;
        Check(!binding.CanAcquire, "The active body must prevent reacquisition.");
        return new WeakReference<OnFootBodyViewBinding>(binding);
    }

    private static void ReuseAndLiveGates()
    {
        var avatar = new TypedAvatar();
        var player = new ScheduleOne.PlayerScripts.Player { Avatar = avatar };
        var camera = new ScheduleOne.PlayerScripts.PlayerCamera();
        ScheduleOne.PlayerScripts.Player.Local = player;
        ScheduleOne.PlayerScripts.PlayerCamera.Instance = camera;
        try
        {
            OnFootBodyViewBinding initial = OnFootBodyViewRuntime.Capture()!;
            int instanceIdCalls = player.InstanceIdCalls + avatar.InstanceIdCalls
                + avatar.Effects.InstanceIdCalls + camera.InstanceIdCalls;
            Check(ReferenceEquals(initial, OnFootBodyViewRuntime.Capture()), "An unchanged capture should reuse its binding.");
            Check(instanceIdCalls == player.InstanceIdCalls + avatar.InstanceIdCalls
                    + avatar.Effects.InstanceIdCalls + camera.InstanceIdCalls,
                "A stable local player/avatar/effects/camera snapshot must not repeat GetInstanceID reflection calls.");
            var gates = new (Action Set, Action Clear, bool Vehicle)[]
            {
                (() => player.IsInVehicle = true, () => player.IsInVehicle = false, true),
                (() => player.CurrentVehicle = new object(), () => player.CurrentVehicle = null, true),
                (() => player.CurrentVehicleSeat = new object(), () => player.CurrentVehicleSeat = null, true),
                (() => player.IsSkating = true, () => player.IsSkating = false, false),
                (() => player.ActiveSkateboard = new object(), () => player.ActiveSkateboard = null, false),
                (() => player.IsRagdolled = true, () => player.IsRagdolled = false, false),
                (() => camera.CameraMode = "Other", () => camera.CameraMode = "Default", false),
                (() => ScheduleOne.UI.DialogueCanvas.Instance!.IsOpen = true,
                    () => ScheduleOne.UI.DialogueCanvas.Instance!.IsOpen = false, false),
                (() => camera.ViewingAvatar = true, () => camera.ViewingAvatar = false, false),
                (() => camera.FreeCamEnabled = true, () => camera.FreeCamEnabled = false, false),
                (() => camera.transformOverriden = true, () => camera.transformOverriden = false, false)
            };
            foreach (var gate in gates)
            {
                OnFootBodyViewBinding before = OnFootBodyViewRuntime.Capture()!;
                gate.Set();
                OnFootBodyViewBinding blocked = OnFootBodyViewRuntime.Capture()!;
                Check(!blocked.Eligible && blocked.VehicleStateActive == gate.Vehicle,
                    "A changed gate was not reflected in the capture.");
                Check(before.Eligible && ReferenceEquals(before.OwnerKey, blocked.OwnerKey),
                    "A gate change must retain the immutable prior snapshot and owner key.");
                gate.Clear();
                Check(OnFootBodyViewRuntime.Capture()!.Eligible, "A cleared gate remained cached.");
            }

            ScheduleOne.UI.DialogueCanvas? dialogueCanvas = ScheduleOne.UI.DialogueCanvas.Instance;
            ScheduleOne.UI.DialogueCanvas.Instance = null;
            Check(OnFootBodyViewRuntime.Capture()?.Eligible == false,
                "The body view must fail closed when dialogue state cannot be inspected.");
            ScheduleOne.UI.DialogueCanvas.Instance = dialogueCanvas;

            avatar.Effects.DisableHead = true;
            Check(!OnFootBodyViewRuntime.Capture()!.CanAcquire, "Head state must be read live.");
            avatar.Effects.DisableHead = false;
            player.SetThirdPersonMeshesVisibility(true);
            Check(!OnFootBodyViewRuntime.Capture()!.CanAcquire, "Body state must be read live.");
            player.SetThirdPersonMeshesVisibility(false);
            Check(OnFootBodyViewRuntime.Capture()!.CanAcquire, "Cleared visibility must be read live.");
        }
        finally
        {
            ScheduleOne.PlayerScripts.Player.Local = null;
            ScheduleOne.PlayerScripts.PlayerCamera.Instance = null;
        }
    }

    private static void ReplacementAndHandoff()
    {
        var firstAvatar = new TypedAvatar();
        var first = new ScheduleOne.PlayerScripts.Player { Avatar = firstAvatar };
        var camera = new ScheduleOne.PlayerScripts.PlayerCamera();
        ScheduleOne.PlayerScripts.Player.Local = first;
        ScheduleOne.PlayerScripts.PlayerCamera.Instance = camera;
        var controller = new OnFootBodyViewController(OnFootBodyViewRuntime.Capture, _ => { });
        try
        {
            controller.Tick(true);
            controller.Tick(true);
            var secondAvatar = new TypedAvatar();
            var second = new ScheduleOne.PlayerScripts.Player { Avatar = secondAvatar };
            ScheduleOne.PlayerScripts.Player.Local = second;
            controller.Tick(true);
            Check(!first.ThirdPersonMeshesVisibleToLocalPlayer && !firstAvatar.Effects.DisableHead
                  && second.ThirdPersonMeshesVisibleToLocalPlayer && secondAvatar.Effects.DisableHead,
                "A player replacement must restore the original binding before acquiring the replacement.");

            var previousEffects = secondAvatar.Effects;
            secondAvatar.Effects = new Effects();
            controller.Tick(true);
            Check(!second.ThirdPersonMeshesVisibleToLocalPlayer && !previousEffects.DisableHead
                  && !secondAvatar.Effects.DisableHead,
                "An effects replacement must restore the original owner before reacquiring.");
            controller.Tick(true);
            Check(second.ThirdPersonMeshesVisibleToLocalPlayer && secondAvatar.Effects.DisableHead,
                "An effects replacement must be acquired on a later eligible capture.");

            var replacementAvatar = new TypedAvatar();
            second.Avatar = replacementAvatar;
            controller.Tick(true);
            Check(!second.ThirdPersonMeshesVisibleToLocalPlayer && !secondAvatar.Effects.DisableHead
                  && !replacementAvatar.Effects.DisableHead,
                "An avatar replacement must restore the original owner before reacquiring.");
            controller.Tick(true);
            Check(second.ThirdPersonMeshesVisibleToLocalPlayer && replacementAvatar.Effects.DisableHead,
                "An avatar replacement must be acquired on a later eligible capture.");

            ScheduleOne.PlayerScripts.PlayerCamera.Instance = new ScheduleOne.PlayerScripts.PlayerCamera
                { FreeCamEnabled = true };
            controller.Tick(true);
            Check(!second.ThirdPersonMeshesVisibleToLocalPlayer && !replacementAvatar.Effects.DisableHead,
                "An unsafe replacement camera must restore the original owner.");

            ScheduleOne.PlayerScripts.PlayerCamera.Instance = camera;
            controller.Tick(true);
            controller.BeforeVehicleEntry(second.GetInstanceID());
            Check(!second.ThirdPersonMeshesVisibleToLocalPlayer && !replacementAvatar.Effects.DisableHead,
                "The vehicle handoff must restore the acquired binding.");
            controller.Tick(true);
            second.IsInVehicle = true;
            ScheduleOne.PlayerScripts.PlayerCamera.Instance = new ScheduleOne.PlayerScripts.PlayerCamera();
            controller.Tick(true);
            Check(controller.HasFailed && second.ThirdPersonMeshesVisibleToLocalPlayer
                  && replacementAvatar.Effects.DisableHead,
                "A missed vehicle handoff with a changed camera must relinquish without writes.");
        }
        finally
        {
            ScheduleOne.PlayerScripts.Player.Local = null;
            ScheduleOne.PlayerScripts.PlayerCamera.Instance = null;
        }
    }

    private static void MissingMembersFailClosed()
    {
        int before = CacheCount("Members");
        for (int i = 0; i < 2; i++)
        {
            try
            {
                OnFootBodyViewRuntime.ReadMember(typeof(MissingMember), new MissingMember(), "Value", false);
                throw new InvalidOperationException("Missing member did not fail.");
            }
            catch (MissingMemberException) { }
        }
        Check(CacheCount("Members") == before, "Missing members must not be cached.");
    }

    private static void LateTypeLookup()
    {
        string name = "LateGameType_" + Guid.NewGuid().ToString("N");
        try
        {
            OnFootBodyViewRuntime.FindGameType(name);
            throw new InvalidOperationException("Missing game type did not fail.");
        }
        catch (TypeLoadException) { }

        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(name), AssemblyBuilderAccess.Run);
        Type type = assembly.DefineDynamicModule(name).DefineType(name, TypeAttributes.Public).CreateType()!;
        string[] names = { name };
        Check(OnFootBodyViewRuntime.FindGameType(names) == type, "A later-loaded game type must be discovered.");
        names[0] = "changed";
        Check(OnFootBodyViewRuntime.FindGameType(name) == type, "Caller mutation must not corrupt cached keys.");
    }

    private static void LiveCaptureAndMetadata()
    {
        var avatar = new TypedAvatar();
        var player = new ScheduleOne.PlayerScripts.Player { Avatar = avatar };
        var camera = new ScheduleOne.PlayerScripts.PlayerCamera();
        ScheduleOne.PlayerScripts.Player.Local = player;
        ScheduleOne.PlayerScripts.PlayerCamera.Instance = camera;
        var messages = new List<string>();
        var controller = new OnFootBodyViewController(OnFootBodyViewRuntime.Capture, messages.Add);
        try
        {
            controller.Tick(true);
            Check(player.ThirdPersonMeshesVisibleToLocalPlayer && avatar.Effects.DisableHead,
                "The initial live player was not acquired.");
            int members = CacheCount("Members");
            int methods = CacheCount("Methods");
            int types = CacheCount("GameTypes");
            int children = CacheCount("ChildrenMethods");
            controller.Tick(true);
            Check(CacheCount("Members") == members && CacheCount("Methods") == methods
                  && CacheCount("GameTypes") == types && CacheCount("ChildrenMethods") == children,
                "Warm captures should reuse successful metadata.");
            Check(avatar.TypedCalls == 2 && avatar.GenericCalls == 0,
                "The typed child overload must win for both layer and facial renderer queries.");

            camera.ViewingAvatar = true;
            controller.Tick(true);
            Check(!player.ThirdPersonMeshesVisibleToLocalPlayer && !avatar.Effects.DisableHead,
                "Changed camera state must restore the original player.");
            camera.ViewingAvatar = false;
            var genericAvatar = new GenericAvatar();
            var replacement = new ScheduleOne.PlayerScripts.Player { Avatar = genericAvatar };
            ScheduleOne.PlayerScripts.Player.Local = replacement;
            controller.Tick(true);
            Check(replacement.ThirdPersonMeshesVisibleToLocalPlayer && genericAvatar.Effects.DisableHead,
                "The replacement player must be acquired using live values.");
            genericAvatar.Transform.gameObject.layer++;
            controller.Tick(false);
            Check(replacement.ThirdPersonMeshesVisibleToLocalPlayer && !genericAvatar.Effects.DisableHead,
                "External layer changes must still prevent body restoration.");
            Check(!controller.HasFailed && messages.Any(message => message.Contains("layers untouched", StringComparison.Ordinal))
                  && messages.Any(message => message.Contains("facial renderers", StringComparison.Ordinal)),
                "Layer ownership changes should preserve state and optional facial filtering should fail independently.");
            Check(genericAvatar.Calls == 3,
                "Generic child metadata must enumerate live layers and the optional facial renderer query.");

            ScheduleOne.PlayerScripts.Player.Local = null;
            Check(OnFootBodyViewRuntime.Capture() == null, "A missing live player must not be cached.");
            ScheduleOne.PlayerScripts.Player.Local = player;
            camera.FreeCamEnabled = true;
            Check(OnFootBodyViewRuntime.Capture()?.Eligible == false, "Changed gates must be read live.");
            camera.FreeCamEnabled = false;
            controller.Tick(true);
            player.Avatar = new object();
            controller.Tick(true);
            Check(controller.HasFailed && !player.ThirdPersonMeshesVisibleToLocalPlayer && !avatar.Effects.DisableHead,
                "A later reflection failure must restore the prior binding and fail closed.");
        }
        finally
        {
            ScheduleOne.PlayerScripts.Player.Local = null;
            ScheduleOne.PlayerScripts.PlayerCamera.Instance = null;
        }
    }

    private static int CacheCount(string name) =>
        ((IDictionary)typeof(OnFootBodyViewRuntime).GetField(name, BindingFlags.NonPublic | BindingFlags.Static)!
            .GetValue(null)!).Count;

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    internal sealed class Effects
    {
        public bool DisableHead { get; set; }
        public int InstanceIdCalls { get; private set; }
        public int GetInstanceID() { InstanceIdCalls++; return GetHashCode(); }
    }

    private sealed class MissingMember { }

    internal class Avatar
    {
        public Effects Effects { get; set; } = new();
        public Il2CppUnityEngine.Transform Transform { get; } = new();
        public int InstanceIdCalls { get; private set; }
        public int GetInstanceID() { InstanceIdCalls++; return GetHashCode(); }
    }

    internal sealed class TypedAvatar : Avatar
    {
        public int TypedCalls;
        public int GenericCalls;
        public object[] GetComponentsInChildren(Type type, bool includeInactive)
        {
            TypedCalls++;
            return new object[] { Transform };
        }
        public object[] GetComponentsInChildren<T>(bool includeInactive)
        {
            GenericCalls++;
            return new object[] { Transform };
        }
    }

    internal sealed class GenericAvatar : Avatar
    {
        public int Calls;
        public object[] GetComponentsInChildren<T>(bool includeInactive)
        {
            Calls++;
            return new object[] { Transform };
        }
    }

    internal sealed class FacialAvatar : Avatar
    {
        internal readonly Il2CppUnityEngine.Renderer FacialRenderer = new();
        internal readonly Il2CppUnityEngine.Renderer TorsoRenderer = new();
        internal readonly Il2CppUnityEngine.Renderer DisabledFaceRenderer = new();

        public object[] GetComponentsInChildren(Type type, bool includeInactive)
        {
            if (type == typeof(Il2CppUnityEngine.Transform))
                return new object[] { Transform };
            if (type == typeof(Il2CppScheduleOne.AvatarFramework.AvatarIKController))
                return new object[] { new Il2CppScheduleOne.AvatarFramework.AvatarIKController() };
            if (type == typeof(Il2CppUnityEngine.Renderer))
                return new object[] { FacialRenderer, TorsoRenderer, DisabledFaceRenderer };
            return Array.Empty<object>();
        }
    }
}

namespace Il2CppUnityEngine
{
    internal sealed class Transform
    {
        public GameObject gameObject { get; } = new();
        public Vector3 position { get; set; }
    }

    internal sealed class GameObject
    {
        public int layer { get; set; }
        public int GetInstanceID() => GetHashCode();
    }

    internal enum ShadowCastingMode { Off, On, TwoSided, ShadowsOnly }

    internal sealed class Renderer
    {
        public bool enabled { get; set; } = true;
        public ShadowCastingMode shadowCastingMode { get; set; } = ShadowCastingMode.On;
        public Bounds bounds { get; set; }
    }

    internal readonly struct Bounds(Vector3 center, Vector3 extents)
    {
        public Vector3 center { get; } = center;
        public Vector3 extents { get; } = extents;
    }

    internal readonly struct Vector3(float x, float y, float z)
    {
        public float x { get; } = x;
        public float y { get; } = y;
        public float z { get; } = z;
    }
}

namespace Il2CppScheduleOne.AvatarFramework
{
    internal sealed class AvatarIKController
    {
        public AvatarBodyIK BodyIK { get; } = new();
    }

    internal sealed class AvatarBodyIK
    {
        public AvatarReferences references { get; } = new();
    }

    internal sealed class AvatarReferences
    {
        public Il2CppUnityEngine.Transform head { get; } = new();
    }
}

namespace ScheduleOne.PlayerScripts
{
    internal sealed class Player
    {
        public static Player? Local { get; set; }
        public object? Avatar { get; set; }
        public bool IsInVehicle { get; set; }
        public object? CurrentVehicle { get; set; }
        public object? CurrentVehicleSeat { get; set; }
        public bool IsSkating { get; set; }
        public object? ActiveSkateboard { get; set; }
        public bool IsRagdolled { get; set; }
        public bool ThirdPersonMeshesVisibleToLocalPlayer { get; private set; }
        public int MeshWrites { get; private set; }
        public int InstanceIdCalls { get; private set; }
        public void SetThirdPersonMeshesVisibility(bool visible)
        {
            MeshWrites++;
            ThirdPersonMeshesVisibleToLocalPlayer = visible;
        }
        public int GetInstanceID() { InstanceIdCalls++; return GetHashCode(); }
    }

    internal sealed class PlayerCamera
    {
        public static PlayerCamera? Instance { get; set; }
        public string CameraMode { get; set; } = "Default";
        public bool ViewingAvatar { get; set; }
        public bool FreeCamEnabled { get; set; }
        public bool transformOverriden { get; set; }
        public int InstanceIdCalls { get; private set; }
        public int GetInstanceID() { InstanceIdCalls++; return GetHashCode(); }
    }
}

namespace ScheduleOne.UI
{
    internal sealed class DialogueCanvas
    {
        public static DialogueCanvas? Instance { get; set; } = new();
        public bool IsOpen { get; set; }
    }
}
