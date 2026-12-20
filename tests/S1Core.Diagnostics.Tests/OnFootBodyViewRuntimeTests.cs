using System.Collections;
using System.Reflection;
using System.Reflection.Emit;
using CompatibilityHelper;

internal static class OnFootBodyViewRuntimeTests
{
    internal static void Run()
    {
        LateTypeLookup();
        MissingMembersFailClosed();
        LiveCaptureAndMetadata();
        Console.WriteLine("On-foot body view runtime metadata checks passed.");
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
            Check(avatar.TypedCalls == 1 && avatar.GenericCalls == 0, "The typed child overload must win.");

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
            Check(!controller.HasFailed && messages.Count == 1, "Layer ownership changes should not fail the controller.");
            Check(genericAvatar.Calls == 2, "Generic child metadata must still enumerate live layers.");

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
        public int GetInstanceID() => GetHashCode();
    }

    private sealed class MissingMember { }

    internal class Avatar
    {
        public Effects Effects { get; } = new();
        public Il2CppUnityEngine.Transform Transform { get; } = new();
        public int GetInstanceID() => GetHashCode();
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
}

namespace Il2CppUnityEngine
{
    internal sealed class Transform
    {
        public GameObject gameObject { get; } = new();
    }

    internal sealed class GameObject
    {
        public int layer { get; set; }
        public int GetInstanceID() => GetHashCode();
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
        public void SetThirdPersonMeshesVisibility(bool visible) => ThirdPersonMeshesVisibleToLocalPlayer = visible;
        public int GetInstanceID() => GetHashCode();
    }

    internal sealed class PlayerCamera
    {
        public static PlayerCamera? Instance { get; set; }
        public string CameraMode { get; set; } = "Default";
        public bool ViewingAvatar { get; set; }
        public bool FreeCamEnabled { get; set; }
        public bool transformOverriden { get; set; }
        public int GetInstanceID() => GetHashCode();
    }
}
