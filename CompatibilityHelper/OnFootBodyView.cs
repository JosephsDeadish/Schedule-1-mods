using System.Collections;
using System.Reflection;

namespace CompatibilityHelper;

internal readonly record struct OnFootBodyViewGates(
    bool IsInVehicle,
    bool CurrentVehiclePresent,
    bool CurrentVehicleSeatPresent,
    bool IsSkating,
    bool ActiveSkateboardPresent,
    bool IsRagdolled,
    bool CameraModeIsDefault,
    bool ViewingAvatar,
    bool FreeCamEnabled,
    bool CameraTransformOverridden)
{
    internal bool VehicleStateActive =>
        IsInVehicle || CurrentVehiclePresent || CurrentVehicleSeatPresent;

    internal bool IsEligible =>
        !IsInVehicle
        && !CurrentVehiclePresent
        && !CurrentVehicleSeatPresent
        && !IsSkating
        && !ActiveSkateboardPresent
        && !IsRagdolled
        && CameraModeIsDefault
        && !ViewingAvatar
        && !FreeCamEnabled
        && !CameraTransformOverridden;
}

internal sealed class OnFootBodyViewBinding
{
    internal OnFootBodyViewBinding(
        object ownerKey,
        int playerKey,
        bool eligible,
        bool canAcquire,
        bool vehicleStateActive,
        Func<bool> getMeshesVisible,
        Action<bool> setMeshesVisible,
        Func<bool> getHeadDisabled,
        Action<bool> setHeadDisabled,
        Func<object?> captureVisibilityMarker,
        Func<object?, bool> isVisibilityMarkerCurrent)
    {
        OwnerKey = ownerKey;
        PlayerKey = playerKey;
        Eligible = eligible;
        CanAcquire = canAcquire;
        VehicleStateActive = vehicleStateActive;
        GetMeshesVisible = getMeshesVisible;
        SetMeshesVisible = setMeshesVisible;
        GetHeadDisabled = getHeadDisabled;
        SetHeadDisabled = setHeadDisabled;
        CaptureVisibilityMarker = captureVisibilityMarker;
        IsVisibilityMarkerCurrent = isVisibilityMarkerCurrent;
    }

    internal object OwnerKey { get; }
    internal int PlayerKey { get; }
    internal bool Eligible { get; }
    internal bool CanAcquire { get; }
    internal bool VehicleStateActive { get; }
    internal Func<bool> GetMeshesVisible { get; }
    internal Action<bool> SetMeshesVisible { get; }
    internal Func<bool> GetHeadDisabled { get; }
    internal Action<bool> SetHeadDisabled { get; }
    internal Func<object?> CaptureVisibilityMarker { get; }
    internal Func<object?, bool> IsVisibilityMarkerCurrent { get; }
}

internal sealed class OnFootBodyViewController
{
    private readonly Func<OnFootBodyViewBinding?> resolve;
    private readonly Action<string> log;
    private AppliedState? applied;
    private bool failed;

    internal OnFootBodyViewController(
        Func<OnFootBodyViewBinding?> resolve,
        Action<string> log)
    {
        this.resolve = resolve;
        this.log = log;
    }

    internal bool HasFailed => failed;

    internal void BeforeVehicleEntry(int? playerKey)
    {
        if (applied == null)
            return;

        if (playerKey == null)
        {
            Fail("Could not identify the player entering a vehicle; restoring and disabling the body view.");
            if (!RestoreAppliedState())
                AbandonAppliedState();
            return;
        }

        if (applied.Binding.PlayerKey == playerKey.Value && !RestoreAppliedState())
        {
            Fail("Vehicle entry took ownership before the body view could fully restore; no further changes will be made.");
            AbandonAppliedState();
            failed = true;
        }
    }

    internal void Tick(bool enabled)
    {
        if (!enabled)
        {
            if (RestoreAppliedState())
                failed = false;
            return;
        }

        if (failed)
        {
            RestoreAppliedState();
            return;
        }

        OnFootBodyViewBinding? current;
        try
        {
            current = resolve();
        }
        catch (Exception ex)
        {
            Fail($"Could not inspect the local player/camera ({ex.GetType().Name}: {ex.Message}).");
            RestoreAppliedState();
            return;
        }

        if (applied != null
            && (current == null
                || !Equals(applied.Binding.OwnerKey, current.OwnerKey)
                || !current.Eligible))
        {
            if (current != null
                && Equals(applied.Binding.OwnerKey, current.OwnerKey)
                && current.VehicleStateActive)
            {
                Fail("Vehicle state appeared without the pre-entry handoff; relinquishing body/head state to avoid overriding vehicle code.");
                AbandonAppliedState();
                return;
            }

            if (!RestoreAppliedState())
                return;
        }

        if (applied != null || current == null || !current.Eligible || !current.CanAcquire)
            return;

        try
        {
            // An already-visible body or already-hidden head may be owned by another mod.
            if (current.GetMeshesVisible() || current.GetHeadDisabled())
                return;

            var state = new AppliedState(current);
            applied = state;
            state.OwnsMeshesVisibility = true;
            current.SetMeshesVisible(true);
            state.VisibilityMarker = current.CaptureVisibilityMarker();
            state.HasVisibilityMarker = true;
            if (!current.GetMeshesVisible())
                throw new InvalidOperationException("The game did not retain the requested body visibility.");

            state.OwnsHeadVisibility = true;
            current.SetHeadDisabled(true);
            if (!current.GetHeadDisabled())
                throw new InvalidOperationException("The game did not retain the requested head visibility.");
        }
        catch (Exception ex)
        {
            Fail($"On-foot body view stopped after an application error ({ex.GetType().Name}: {ex.Message}).");
            RestoreAppliedState();
        }
    }

    internal void Reset()
    {
        if (RestoreAppliedState())
            failed = false;
    }

    private bool RestoreAppliedState()
    {
        AppliedState? state = applied;
        if (state == null)
            return true;

        bool complete = true;
        if (state.OwnsMeshesVisibility)
        {
            try
            {
                if (!state.Binding.GetMeshesVisible())
                {
                    state.OwnsMeshesVisibility = false;
                }
                else if (state.HasVisibilityMarker
                         && !state.Binding.IsVisibilityMarkerCurrent(state.VisibilityMarker))
                {
                    state.OwnsMeshesVisibility = false;
                    log("On-foot body view left avatar layers untouched because another game/mod change was detected.");
                }
                else
                {
                    state.Binding.SetMeshesVisible(false);
                    state.OwnsMeshesVisibility = false;
                }
            }
            catch (Exception ex)
            {
                complete = RecordRestoreFailure(state, isMeshes: true, "body visibility", ex);
            }
        }

        if (state.OwnsHeadVisibility)
        {
            try
            {
                if (!state.Binding.GetHeadDisabled())
                    state.OwnsHeadVisibility = false;
                else
                {
                    state.Binding.SetHeadDisabled(false);
                    state.OwnsHeadVisibility = false;
                }
            }
            catch (Exception ex)
            {
                complete = RecordRestoreFailure(state, isMeshes: false, "head visibility", ex) && complete;
            }
        }

        if (!state.OwnsMeshesVisibility && !state.OwnsHeadVisibility)
        {
            applied = null;
            return true;
        }

        return complete;
    }

    private bool RecordRestoreFailure(AppliedState state, bool isMeshes, string part, Exception exception)
    {
        state.RestoreAttempts++;
        if (state.RestoreAttempts >= 3)
        {
            log($"On-foot body view could not restore {part} after three attempts; no further changes will be made.");
            if (isMeshes)
                state.OwnsMeshesVisibility = false;
            else
                state.OwnsHeadVisibility = false;
            failed = true;
            return true;
        }

        Fail($"Could not restore {part} ({exception.GetType().Name}: {exception.Message}); will retry.");
        return false;
    }

    private void Fail(string message)
    {
        if (failed)
            return;

        failed = true;
        log(message);
    }

    private void AbandonAppliedState()
    {
        if (applied == null)
            return;

        applied.OwnsMeshesVisibility = false;
        applied.OwnsHeadVisibility = false;
        applied = null;
    }

    private sealed class AppliedState
    {
        internal AppliedState(OnFootBodyViewBinding binding) => Binding = binding;

        internal OnFootBodyViewBinding Binding { get; }
        internal bool OwnsMeshesVisibility { get; set; }
        internal bool OwnsHeadVisibility { get; set; }
        internal bool HasVisibilityMarker { get; set; }
        internal object? VisibilityMarker { get; set; }
        internal int RestoreAttempts { get; set; }
    }
}

internal static class OnFootBodyViewRuntime
{
    private const BindingFlags InstanceMembers =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags StaticMembers =
        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy;

    internal static OnFootBodyViewBinding? Capture()
    {
        Type playerType = FindGameType(
            "Il2CppScheduleOne.PlayerScripts.Player",
            "ScheduleOne.PlayerScripts.Player");
        object? player = ReadMember(playerType, null, "Local", isStatic: true);
        if (player == null)
            return null;

        object? avatar = ReadMember(player.GetType(), player, "Avatar", isStatic: false);
        if (avatar == null)
            return null;
        object? effects = ReadMember(avatar.GetType(), avatar, "Effects", isStatic: false);
        if (effects == null)
            return null;

        Type cameraType = FindGameType(
            "Il2CppScheduleOne.PlayerScripts.PlayerCamera",
            "ScheduleOne.PlayerScripts.PlayerCamera");
        object? camera = ReadMember(cameraType, null, "Instance", isStatic: true);
        if (camera == null)
            return null;

        var gates = new OnFootBodyViewGates(
            ReadBool(player, "IsInVehicle"),
            !IsNull(ReadMember(player.GetType(), player, "CurrentVehicle", isStatic: false)),
            !IsNull(ReadMember(player.GetType(), player, "CurrentVehicleSeat", isStatic: false)),
            ReadBool(player, "IsSkating"),
            !IsNull(ReadMember(player.GetType(), player, "ActiveSkateboard", isStatic: false)),
            ReadBool(player, "IsRagdolled"),
            string.Equals(ReadMember(camera.GetType(), camera, "CameraMode", isStatic: false)?.ToString(),
                "Default", StringComparison.Ordinal),
            ReadBool(camera, "ViewingAvatar"),
            ReadBool(camera, "FreeCamEnabled"),
            ReadBool(camera, "transformOverriden"));

        bool currentVisibility = ReadBool(player, "ThirdPersonMeshesVisibleToLocalPlayer");
        bool currentHeadDisabled = ReadBool(effects, "DisableHead");
        MethodInfo setMeshesVisibility = FindInstanceMethod(
            player.GetType(), "SetThirdPersonMeshesVisibility", typeof(bool));
        MemberAccessor headDisabled = FindMember(effects.GetType(), "DisableHead", isStatic: false);
        EnsureWritableBoolean(headDisabled, "DisableHead");
        int playerId = GetInstanceId(player);
        int avatarId = GetInstanceId(avatar);
        int effectsId = GetInstanceId(effects);
        int cameraId = GetInstanceId(camera);

        return new OnFootBodyViewBinding(
            new OwnerKey(playerId, avatarId, effectsId, cameraId),
            playerId,
            gates.IsEligible,
            !currentVisibility && !currentHeadDisabled,
            gates.VehicleStateActive,
            () => ReadBool(player, "ThirdPersonMeshesVisibleToLocalPlayer"),
            visible => setMeshesVisibility.Invoke(player, new object[] { visible }),
            () => ReadBool(effects, "DisableHead"),
            disabled => WriteMember(headDisabled, effects, disabled),
            () => CaptureAvatarLayers(avatar),
            marker => IsAvatarLayersCurrent(avatar, marker));
    }

    internal static Type FindGameType(params string[] names)
    {
        foreach (string name in names)
        {
            Type? type = Type.GetType(name, throwOnError: false);
            if (type != null)
                return type;
        }

        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            foreach (string name in names)
            {
                Type? type = assembly.GetType(name, throwOnError: false);
                if (type != null)
                    return type;
            }
        }

        throw new TypeLoadException($"Could not find game type {string.Join(" or ", names)}.");
    }

    private static bool ReadBool(object instance, string name)
    {
        object? value = ReadMember(instance.GetType(), instance, name, isStatic: false);
        return value is bool boolean
            ? boolean
            : throw new InvalidCastException($"{instance.GetType().FullName}.{name} was not a Boolean.");
    }

    internal static object? ReadMember(Type type, object? instance, string name, bool isStatic)
    {
        MemberAccessor member = FindMember(type, name, isStatic);
        return member.Property != null
            ? member.Property.GetValue(instance)
            : member.Field!.GetValue(instance);
    }

    private static MemberAccessor FindMember(Type type, string name, bool isStatic)
    {
        BindingFlags flags = isStatic ? StaticMembers : InstanceMembers;
        PropertyInfo? property = type.GetProperty(name, flags);
        if (property != null && (isStatic ? property.GetMethod?.IsStatic == true : property.GetMethod?.IsStatic != true))
            return new MemberAccessor(property, null);

        FieldInfo? field = type.GetField(name, flags);
        if (field != null && (isStatic ? field.IsStatic : !field.IsStatic))
            return new MemberAccessor(null, field);

        throw new MissingMemberException(type.FullName, name);
    }

    private static MethodInfo FindInstanceMethod(Type type, string name, params Type[] parameterTypes)
    {
        MethodInfo? method = type.GetMethod(name, InstanceMembers, null, parameterTypes, null);
        return method is { IsStatic: false }
            ? method
            : throw new MissingMethodException(type.FullName,
                $"{name}({string.Join(", ", parameterTypes.Select(parameter => parameter.Name))})");
    }

    private static void EnsureWritableBoolean(MemberAccessor member, string name)
    {
        Type? valueType = member.Property?.PropertyType ?? member.Field?.FieldType;
        bool writable = member.Property?.SetMethod != null || member.Field is { IsInitOnly: false };
        if (valueType != typeof(bool) || !writable)
            throw new MissingMemberException($"Expected a writable Boolean member named {name}.");
    }

    private static void WriteMember(MemberAccessor member, object instance, bool value)
    {
        if (member.Property != null)
            member.Property.SetValue(instance, value);
        else
            member.Field!.SetValue(instance, value);
    }

    private static bool IsNull(object? value)
    {
        // A non-null Unity wrapper is treated conservatively, including destroyed wrappers.
        return value == null;
    }

    internal static int GetInstanceId(object value)
    {
        MethodInfo method = FindInstanceMethod(value.GetType(), "GetInstanceID");
        object? result = method.Invoke(value, null);
        return result is int instanceId
            ? instanceId
            : throw new InvalidCastException($"{value.GetType().FullName}.GetInstanceID() did not return an Int32.");
    }

    private static object CaptureAvatarLayers(object avatar)
    {
        Type transformType = FindGameType("Il2CppUnityEngine.Transform", "UnityEngine.Transform");
        MethodInfo? getChildren = avatar.GetType().GetMethod(
            "GetComponentsInChildren", InstanceMembers, null, new[] { typeof(Type), typeof(bool) }, null);
        object? result;
        if (getChildren != null)
        {
            result = getChildren.Invoke(avatar, new object[] { transformType, true });
        }
        else
        {
            MethodInfo? generic = avatar.GetType().GetMethods(InstanceMembers)
                .FirstOrDefault(method => method.Name == "GetComponentsInChildren"
                    && method.IsGenericMethodDefinition
                    && method.GetParameters() is { Length: 1 } parameters
                    && parameters[0].ParameterType == typeof(bool));
            if (generic == null)
                throw new MissingMethodException(avatar.GetType().FullName, "GetComponentsInChildren");
            result = generic.MakeGenericMethod(transformType).Invoke(avatar, new object[] { true });
        }

        if (result is not IEnumerable transforms)
            throw new InvalidCastException("Avatar child transforms could not be enumerated.");

        var layers = new Dictionary<int, int>();
        foreach (object? transform in transforms)
        {
            if (transform == null)
                throw new InvalidOperationException("Avatar child enumeration contained a null transform.");

            object? gameObject = ReadMember(transform.GetType(), transform, "gameObject", isStatic: false);
            if (gameObject == null)
                throw new InvalidOperationException("Avatar transform had no GameObject.");
            int instanceId = GetInstanceId(gameObject);
            object? layer = ReadMember(gameObject.GetType(), gameObject, "layer", isStatic: false);
            if (layer is not int layerIndex || !layers.TryAdd(instanceId, layerIndex))
                throw new InvalidOperationException("Avatar child layers could not be recorded uniquely.");
        }

        if (layers.Count == 0)
            throw new InvalidOperationException("Avatar hierarchy was empty.");
        return layers;
    }

    private static bool IsAvatarLayersCurrent(object avatar, object? marker)
    {
        if (marker is not Dictionary<int, int> expected)
            return false;

        var current = (Dictionary<int, int>)CaptureAvatarLayers(avatar);
        return expected.Count == current.Count
            && expected.All(pair => current.TryGetValue(pair.Key, out int layer) && layer == pair.Value);
    }

    private readonly record struct OwnerKey(int PlayerId, int AvatarId, int EffectsId, int CameraId);

    private sealed class MemberAccessor
    {
        internal MemberAccessor(PropertyInfo? property, FieldInfo? field)
        {
            Property = property;
            Field = field;
        }

        internal PropertyInfo? Property { get; }
        internal FieldInfo? Field { get; }
    }
}
