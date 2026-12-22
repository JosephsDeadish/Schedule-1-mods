using System.Collections;
using System.Collections.Concurrent;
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
    bool DialogueInProgress,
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
        && !DialogueInProgress
        && !ViewingAvatar
        && !FreeCamEnabled
        && !CameraTransformOverridden;
}

internal class OnFootBodyViewBinding
{
    private readonly Func<bool>? getMeshesVisible;
    private readonly Action<bool>? setMeshesVisible;
    private readonly Func<bool>? getHeadDisabled;
    private readonly Action<bool>? setHeadDisabled;
    private readonly Func<object?>? captureVisibilityMarker;
    private readonly Func<object?, bool>? isVisibilityMarkerCurrent;
    private readonly Func<object?>? hideFacialRenderers;
    private readonly Action<object?>? restoreFacialRenderers;

    protected OnFootBodyViewBinding(object ownerKey, int playerKey, bool eligible, bool canAcquire, bool vehicleStateActive)
    {
        OwnerKey = ownerKey;
        PlayerKey = playerKey;
        Eligible = eligible;
        CanAcquire = canAcquire;
        VehicleStateActive = vehicleStateActive;
    }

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
        Func<object?, bool> isVisibilityMarkerCurrent,
        Func<object?>? hideFacialRenderers = null,
        Action<object?>? restoreFacialRenderers = null)
        : this(ownerKey, playerKey, eligible, canAcquire, vehicleStateActive)
    {
        this.getMeshesVisible = getMeshesVisible;
        this.setMeshesVisible = setMeshesVisible;
        this.getHeadDisabled = getHeadDisabled;
        this.setHeadDisabled = setHeadDisabled;
        this.captureVisibilityMarker = captureVisibilityMarker;
        this.isVisibilityMarkerCurrent = isVisibilityMarkerCurrent;
        this.hideFacialRenderers = hideFacialRenderers;
        this.restoreFacialRenderers = restoreFacialRenderers;
    }

    internal object OwnerKey { get; }
    internal int PlayerKey { get; }
    internal bool Eligible { get; }
    internal bool CanAcquire { get; }
    internal bool VehicleStateActive { get; }
    internal virtual bool GetMeshesVisible() => getMeshesVisible!();
    internal virtual void SetMeshesVisible(bool value) => setMeshesVisible!(value);
    internal virtual bool GetHeadDisabled() => getHeadDisabled!();
    internal virtual void SetHeadDisabled(bool value) => setHeadDisabled!(value);
    internal virtual object? CaptureVisibilityMarker() => captureVisibilityMarker!();
    internal virtual bool IsVisibilityMarkerCurrent(object? marker) => isVisibilityMarkerCurrent!(marker);
    internal virtual object? HideFacialRenderers() => hideFacialRenderers?.Invoke();
    internal virtual void RestoreFacialRenderers(object? state) => restoreFacialRenderers?.Invoke(state);
}

internal sealed class OnFootBodyViewController
{
    private readonly Func<OnFootBodyViewBinding?> resolve;
    private readonly Action<string> log;
    private readonly Action<string>? reportActivity;
    private AppliedState? applied;
    private bool failed;
    private bool facialRendererWarningLogged;

    internal OnFootBodyViewController(
        Func<OnFootBodyViewBinding?> resolve,
        Action<string> log,
        Action<string>? reportActivity = null)
    {
        this.resolve = resolve;
        this.log = log;
        this.reportActivity = reportActivity;
    }

    internal bool HasFailed => failed;
    internal bool IsApplied => applied != null;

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
            reportActivity?.Invoke("S1CORE body-view player/camera capture");
            current = resolve();
            reportActivity?.Invoke("S1CORE body-view state evaluation");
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
                && applied.Binding.PlayerKey == current.PlayerKey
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
            reportActivity?.Invoke("S1CORE body-view ownership check");
            if (current.GetMeshesVisible() || current.GetHeadDisabled())
                return;

            var state = new AppliedState(current);
            applied = state;
            state.OwnsMeshesVisibility = true;
            reportActivity?.Invoke("S1CORE body-view body visibility apply");
            current.SetMeshesVisible(true);
            reportActivity?.Invoke("S1CORE body-view avatar layer snapshot");
            state.VisibilityMarker = current.CaptureVisibilityMarker();
            state.HasVisibilityMarker = true;
            if (!current.GetMeshesVisible())
                throw new InvalidOperationException("The game did not retain the requested body visibility.");

            state.OwnsHeadVisibility = true;
            reportActivity?.Invoke("S1CORE body-view head visibility apply");
            current.SetHeadDisabled(true);
            if (!current.GetHeadDisabled())
                throw new InvalidOperationException("The game did not retain the requested head visibility.");
            try
            {
                reportActivity?.Invoke("S1CORE body-view facial renderer filtering");
                state.FacialRendererState = current.HideFacialRenderers();
                state.HasFacialRendererState = true;
            }
            catch (Exception ex)
            {
                if (!facialRendererWarningLogged)
                {
                    facialRendererWarningLogged = true;
                    log($"Could not hide local first-person facial renderers ({ex.GetType().Name}: {ex.Message}); the body view remains active.");
                }
            }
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
        if (state.HasFacialRendererState)
        {
            try
            {
                reportActivity?.Invoke("S1CORE body-view facial renderer restore");
                state.Binding.RestoreFacialRenderers(state.FacialRendererState);
                state.HasFacialRendererState = false;
                state.FacialRendererState = null;
            }
            catch (Exception ex)
            {
                state.FacialRestoreAttempts++;
                if (state.FacialRestoreAttempts >= 3)
                {
                    log("On-foot body view could not restore facial renderer visibility after three attempts; no further changes will be made.");
                    state.HasFacialRendererState = false;
                    state.FacialRendererState = null;
                    failed = true;
                }
                else
                {
                    Fail($"Could not restore facial renderer visibility ({ex.GetType().Name}: {ex.Message}); will retry.");
                    complete = false;
                }
            }
        }

        if (state.OwnsMeshesVisibility)
        {
            try
            {
                reportActivity?.Invoke("S1CORE body-view body visibility restore");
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
                reportActivity?.Invoke("S1CORE body-view head visibility restore");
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

        if (!state.OwnsMeshesVisibility && !state.OwnsHeadVisibility && !state.HasFacialRendererState)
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
        internal bool HasFacialRendererState { get; set; }
        internal object? FacialRendererState { get; set; }
        internal int FacialRestoreAttempts { get; set; }
        internal int RestoreAttempts { get; set; }
    }
}

internal static class OnFootBodyViewRuntime
{
    private const BindingFlags InstanceMembers =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags StaticMembers =
        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy;
    private static readonly string[] PlayerTypeNames =
        { "Il2CppScheduleOne.PlayerScripts.Player", "ScheduleOne.PlayerScripts.Player" };
    private static readonly string[] CameraTypeNames =
        { "Il2CppScheduleOne.PlayerScripts.PlayerCamera", "ScheduleOne.PlayerScripts.PlayerCamera" };
    private static readonly string[] DialogueCanvasTypeNames =
        { "Il2CppScheduleOne.UI.DialogueCanvas", "ScheduleOne.UI.DialogueCanvas" };
    private static readonly string[] DialogueOpenMemberNames = { "IsOpen", "isActive" };
    private static readonly string[] TransformTypeNames =
        { "Il2CppUnityEngine.Transform", "UnityEngine.Transform" };
    private static readonly string[] RendererTypeNames =
        { "Il2CppUnityEngine.Renderer", "UnityEngine.Renderer" };
    private static readonly string[] AvatarIKTypeNames =
        { "Il2CppScheduleOne.AvatarFramework.AvatarIKController", "ScheduleOne.AvatarFramework.AvatarIKController" };
    private static readonly AssemblyAwareCache<Type> DialogueCanvasType =
        new(() => FindOptionalGameType(DialogueCanvasTypeNames));
    private static readonly ConcurrentDictionary<string[], Type> GameTypes = new(new TypeNamesComparer());
    private static readonly ConcurrentDictionary<(Type Type, string Name, bool IsStatic), MemberAccessor> Members = new();
    private static readonly ConcurrentDictionary<(Type Type, string Name, Type? Parameter), MethodInfo> Methods = new();
    private static readonly ConcurrentDictionary<(Type Avatar, Type Transform), ChildrenMethod> ChildrenMethods = new();
    private static readonly ConcurrentDictionary<Type, string> DialogueOpenMembers = new();
    // Bindings are immutable snapshots; a weak cache neither retargets restoration nor retains old scene objects.
    private static WeakReference<RuntimeBinding>? lastBinding;
    private static volatile bool gameplaySceneLoaded;

    internal static void SetGameplaySceneLoaded(bool loaded) => gameplaySceneLoaded = loaded;

    internal static OnFootBodyViewBinding? Capture()
    {
        if (!gameplaySceneLoaded)
            return null;

        Type playerType = FindGameType(PlayerTypeNames);
        object? player = ReadMember(playerType, null, "Local", isStatic: true);
        if (player == null)
            return null;

        object? avatar = ReadMember(player.GetType(), player, "Avatar", isStatic: false);
        if (avatar == null)
            return null;
        object? effects = ReadMember(avatar.GetType(), avatar, "Effects", isStatic: false);
        if (effects == null)
            return null;

        Type cameraType = FindGameType(CameraTypeNames);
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
            IsNpcDialogueOpen(),
            ReadBool(camera, "ViewingAvatar"),
            ReadBool(camera, "FreeCamEnabled"),
            ReadBool(camera, "transformOverriden"));

        bool currentVisibility = ReadBool(player, "ThirdPersonMeshesVisibleToLocalPlayer");
        bool currentHeadDisabled = ReadBool(effects, "DisableHead");
        MethodInfo setMeshesVisibility = FindInstanceMethod(
            player.GetType(), "SetThirdPersonMeshesVisibility", typeof(bool));
        MemberAccessor headDisabled = FindMember(effects.GetType(), "DisableHead", isStatic: false);
        EnsureWritableBoolean(headDisabled, "DisableHead");
        RuntimeBinding? previous = null;
        bool hasPrevious = lastBinding?.TryGetTarget(out previous) == true && previous != null;
        bool sameReferences = hasPrevious && previous!.MatchesReferences(player, avatar, effects, camera);
        OwnerKey ownerKey = sameReferences
            ? previous!.Identity
            : new OwnerKey(GetInstanceId(player), GetInstanceId(avatar),
                GetInstanceId(effects), GetInstanceId(camera));
        int playerId = ownerKey.PlayerId;
        bool eligible = gates.IsEligible;
        bool canAcquire = !currentVisibility && !currentHeadDisabled;
        bool vehicleStateActive = gates.VehicleStateActive;
        if (sameReferences && previous!.MatchesOwner(ownerKey, player, avatar, effects, camera))
        {
            if (previous.Eligible == eligible && previous.CanAcquire == canAcquire
                && previous.VehicleStateActive == vehicleStateActive)
                return previous;
        }
        else
        {
            previous = null;
        }

        var binding = new RuntimeBinding(
            previous?.OwnerKey ?? (object)ownerKey,
            playerId,
            eligible,
            canAcquire,
            vehicleStateActive,
            player, avatar, effects, camera, setMeshesVisibility, headDisabled);
        if (lastBinding == null)
            lastBinding = new WeakReference<RuntimeBinding>(binding);
        else
            lastBinding.SetTarget(binding);
        return binding;
    }

    private static bool IsNpcDialogueOpen()
    {
        Type? canvasType = DialogueCanvasType.Value;
        if (canvasType == null)
            return true;

        object? canvas = ReadMember(canvasType, null, "Instance", isStatic: true);
        if (canvas == null)
            return true;

        string memberName = DialogueOpenMembers.GetOrAdd(canvas.GetType(), ResolveDialogueOpenMember);
        return memberName.Length == 0 || ReadBool(canvas, memberName);
    }

    private static string ResolveDialogueOpenMember(Type type)
    {
        foreach (string name in DialogueOpenMemberNames)
        {
            try
            {
                MemberAccessor member = FindMember(type, name, isStatic: false);
                Type? valueType = member.Property?.PropertyType ?? member.Field?.FieldType;
                if (valueType == typeof(bool))
                    return name;
            }
            catch (MissingMemberException)
            {
                // Older builds expose the dialogue canvas state under a different name.
            }
        }

        return string.Empty;
    }

    private static Type? FindOptionalGameType(params string[] names)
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

        return null;
    }

    internal static bool IsEligibleCamera(object camera)
    {
        try
        {
            Type cameraType = FindGameType(CameraTypeNames);
            object? currentCamera = ReadMember(cameraType, null, "Instance", isStatic: true);
            return ReferenceEquals(camera, currentCamera) && Capture()?.Eligible == true;
        }
        catch
        {
            return false;
        }
    }

    internal static Type FindGameType(params string[] names)
    {
        if (GameTypes.TryGetValue(names, out Type? cached))
            return cached;

        foreach (string name in names)
        {
            Type? type = Type.GetType(name, throwOnError: false);
            if (type != null)
                return GameTypes.GetOrAdd((string[])names.Clone(), type);
        }

        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            foreach (string name in names)
            {
                Type? type = assembly.GetType(name, throwOnError: false);
                if (type != null)
                    return GameTypes.GetOrAdd((string[])names.Clone(), type);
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
        return Members.GetOrAdd((type, name, isStatic), key => ResolveMember(key.Type, key.Name, key.IsStatic));
    }

    private static MemberAccessor ResolveMember(Type type, string name, bool isStatic)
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

    private static MethodInfo FindInstanceMethod(Type type, string name, Type? parameterType = null)
    {
        return Methods.GetOrAdd((type, name, parameterType), key =>
            ResolveInstanceMethod(key.Type, key.Name, key.Parameter));
    }

    private static MethodInfo ResolveInstanceMethod(Type type, string name, Type? parameterType)
    {
        Type[] parameterTypes = parameterType == null ? Type.EmptyTypes : new[] { parameterType };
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
        Type transformType = FindGameType(TransformTypeNames);
        ChildrenMethod getChildren = ChildrenMethods.GetOrAdd((avatar.GetType(), transformType),
            key => ResolveChildrenMethod(key.Avatar, key.Transform));
        object? result = getChildren.Method.Invoke(avatar,
            getChildren.IsTyped ? new object[] { transformType, true } : new object[] { true });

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

    private static ChildrenMethod ResolveChildrenMethod(Type avatarType, Type transformType)
    {
        MethodInfo? getChildren = avatarType.GetMethod(
            "GetComponentsInChildren", InstanceMembers, null, new[] { typeof(Type), typeof(bool) }, null);
        if (getChildren != null)
            return new ChildrenMethod(getChildren, true);

        MethodInfo? generic = avatarType.GetMethods(InstanceMembers)
                .FirstOrDefault(method => method.Name == "GetComponentsInChildren"
                    && method.IsGenericMethodDefinition
                    && method.GetParameters() is { Length: 1 } parameters
                    && parameters[0].ParameterType == typeof(bool));
        if (generic == null)
            throw new MissingMethodException(avatarType.FullName, "GetComponentsInChildren");
        return new ChildrenMethod(generic.MakeGenericMethod(transformType), false);
    }

    private static bool IsAvatarLayersCurrent(object avatar, object? marker)
    {
        if (marker is not Dictionary<int, int> expected)
            return false;

        var current = (Dictionary<int, int>)CaptureAvatarLayers(avatar);
        return expected.Count == current.Count
            && expected.All(pair => current.TryGetValue(pair.Key, out int layer) && layer == pair.Value);
    }

    private static object HideFacialRenderers(object avatar)
    {
        Type ikType = FindGameType(AvatarIKTypeNames);
        object? ik = GetChildComponents(avatar, ikType).FirstOrDefault();
        if (ik == null)
            throw new MissingMemberException(avatar.GetType().FullName, "AvatarIKController");
        object? bodyIk = ReadMember(ik.GetType(), ik, "BodyIK", isStatic: false);
        object? references = bodyIk == null
            ? null
            : ReadMember(bodyIk.GetType(), bodyIk, "references", isStatic: false);
        object? head = references == null
            ? null
            : ReadMember(references.GetType(), references, "head", isStatic: false);
        object? headPosition = head == null
            ? null
            : ReadMember(head.GetType(), head, "position", isStatic: false);
        if (headPosition == null)
            throw new MissingMemberException(ikType.FullName, "BodyIK.references.head.position");
        (double X, double Y, double Z) headPoint = ReadVector(headPosition);

        Type rendererType = FindGameType(RendererTypeNames);
        PropertyInfo rendererShadowMode = rendererType.GetProperty("shadowCastingMode", InstanceMembers)
            ?? throw new MissingMemberException(rendererType.FullName, "shadowCastingMode");
        object shadowsOnly = Enum.Parse(rendererShadowMode.PropertyType, "ShadowsOnly");
        var snapshots = new List<FacialRendererSnapshot>();
        try
        {
            foreach (object renderer in GetChildComponents(avatar, rendererType))
            {
                PropertyInfo? enabled = renderer.GetType().GetProperty("enabled", InstanceMembers);
                if (enabled?.GetValue(renderer) is not true)
                    continue;

                PropertyInfo shadowMode = renderer.GetType().GetProperty("shadowCastingMode", InstanceMembers)
                    ?? throw new MissingMemberException(renderer.GetType().FullName, "shadowCastingMode");
                object? originalMode = shadowMode.GetValue(renderer);
                if (originalMode == null || originalMode.Equals(shadowsOnly))
                    continue;

                object? bounds = ReadMember(renderer.GetType(), renderer, "bounds", isStatic: false);
                object? center = bounds == null ? null : ReadMember(bounds.GetType(), bounds, "center", isStatic: false);
                object? extents = bounds == null ? null : ReadMember(bounds.GetType(), bounds, "extents", isStatic: false);
                if (center == null || extents == null)
                    continue;
                var centerPoint = ReadVector(center);
                var extentVector = ReadVector(extents);
                if (!FirstPersonFacialRendererPolicy.IsFacialRenderer(
                        centerPoint.X, centerPoint.Y, centerPoint.Z,
                        extentVector.X, extentVector.Y, extentVector.Z,
                        headPoint.X, headPoint.Y, headPoint.Z))
                    continue;

                snapshots.Add(new FacialRendererSnapshot(renderer, shadowMode, originalMode, shadowsOnly));
                shadowMode.SetValue(renderer, shadowsOnly);
            }

            return snapshots;
        }
        catch
        {
            RestoreFacialRenderers(snapshots);
            throw;
        }
    }

    private static void RestoreFacialRenderers(object? state)
    {
        if (state is not IEnumerable<FacialRendererSnapshot> snapshots)
            return;
        RestoreFacialRenderers(snapshots);
    }

    private static void RestoreFacialRenderers(IEnumerable<FacialRendererSnapshot> snapshots)
    {
        foreach (FacialRendererSnapshot snapshot in snapshots)
        {
            try
            {
                if (snapshot.ShadowMode.GetValue(snapshot.Renderer)?.Equals(snapshot.ShadowsOnly) == true)
                    snapshot.ShadowMode.SetValue(snapshot.Renderer, snapshot.OriginalMode);
            }
            catch
            {
                // Renderers may be destroyed during avatar or scene changes.
            }
        }
    }

    private static IEnumerable<object> GetChildComponents(object avatar, Type componentType)
    {
        ChildrenMethod getChildren = ChildrenMethods.GetOrAdd((avatar.GetType(), componentType),
            key => ResolveChildrenMethod(key.Avatar, key.Transform));
        object? result = getChildren.Method.Invoke(avatar,
            getChildren.IsTyped ? new object[] { componentType, true } : new object[] { true });
        if (result is not IEnumerable components)
            throw new InvalidCastException($"Avatar {componentType.Name} components could not be enumerated.");
        foreach (object? component in components)
            if (component != null)
                yield return component;
    }

    private static (double X, double Y, double Z) ReadVector(object vector)
    {
        object? x = ReadMember(vector.GetType(), vector, "x", isStatic: false);
        object? y = ReadMember(vector.GetType(), vector, "y", isStatic: false);
        object? z = ReadMember(vector.GetType(), vector, "z", isStatic: false);
        if (x is not float xValue || y is not float yValue || z is not float zValue)
            throw new InvalidCastException($"{vector.GetType().FullName} was not a float vector.");
        return (xValue, yValue, zValue);
    }

    private readonly record struct OwnerKey(int PlayerId, int AvatarId, int EffectsId, int CameraId);

    private readonly record struct ChildrenMethod(MethodInfo Method, bool IsTyped);
    private sealed record FacialRendererSnapshot(
        object Renderer,
        PropertyInfo ShadowMode,
        object OriginalMode,
        object ShadowsOnly);

    private sealed class RuntimeBinding : OnFootBodyViewBinding
    {
        private readonly object player;
        private readonly object avatar;
        private readonly object effects;
        private readonly object camera;
        private readonly MethodInfo setMeshesVisibility;
        private readonly MemberAccessor headDisabled;

        internal RuntimeBinding(object ownerKey, int playerKey, bool eligible, bool canAcquire, bool vehicleStateActive,
            object player, object avatar, object effects, object camera,
            MethodInfo setMeshesVisibility, MemberAccessor headDisabled)
            : base(ownerKey, playerKey, eligible, canAcquire, vehicleStateActive)
        {
            this.player = player;
            this.avatar = avatar;
            this.effects = effects;
            this.camera = camera;
            this.setMeshesVisibility = setMeshesVisibility;
            this.headDisabled = headDisabled;
        }

        internal bool MatchesOwner(OwnerKey ownerKey, object player, object avatar, object effects, object camera) =>
            (OwnerKey)OwnerKey == ownerKey
            && MatchesReferences(player, avatar, effects, camera);

        internal OwnerKey Identity => (OwnerKey)OwnerKey;
        internal bool MatchesReferences(object player, object avatar, object effects, object camera) =>
            ReferenceEquals(this.player, player)
            && ReferenceEquals(this.avatar, avatar)
            && ReferenceEquals(this.effects, effects)
            && ReferenceEquals(this.camera, camera);

        internal override bool GetMeshesVisible() => ReadBool(player, "ThirdPersonMeshesVisibleToLocalPlayer");
        internal override void SetMeshesVisible(bool value) => setMeshesVisibility.Invoke(player, new object[] { value });
        internal override bool GetHeadDisabled() => ReadBool(effects, "DisableHead");
        internal override void SetHeadDisabled(bool value) => WriteMember(headDisabled, effects, value);
        internal override object CaptureVisibilityMarker() => CaptureAvatarLayers(avatar);
        internal override bool IsVisibilityMarkerCurrent(object? marker) => IsAvatarLayersCurrent(avatar, marker);
        internal override object HideFacialRenderers() => OnFootBodyViewRuntime.HideFacialRenderers(avatar);
        internal override void RestoreFacialRenderers(object? state) =>
            OnFootBodyViewRuntime.RestoreFacialRenderers(state);
    }

    private sealed class TypeNamesComparer : IEqualityComparer<string[]>
    {
        public bool Equals(string[]? x, string[]? y) =>
            ReferenceEquals(x, y) || (x != null && y != null && x.SequenceEqual(y, StringComparer.Ordinal));

        public int GetHashCode(string[] names)
        {
            var hash = new HashCode();
            foreach (string name in names)
                hash.Add(name, StringComparer.Ordinal);
            return hash.ToHashCode();
        }
    }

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
