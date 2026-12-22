using System.Collections.Concurrent;
using System.Reflection;
using HarmonyLib;

namespace CompatibilityHelper;

internal static class OnFootFirstPersonCameraOffset
{
    private const float MaximumOffsetMeters = 0.25f;
    private static readonly string[] CameraTypeNames =
        { "Il2CppScheduleOne.PlayerScripts.PlayerCamera", "ScheduleOne.PlayerScripts.PlayerCamera" };
    private static readonly ConcurrentDictionary<Type, TransformAccessors> TransformAccessorsByType = new();
    private static readonly ConcurrentDictionary<Type, VectorAccessors> VectorAccessorsByType = new();
    private static bool installAttempted;
    private static bool installed;
    private static bool enabled;
    private static int verticalOffsetCentimeters;
    private static int forwardOffsetCentimeters;
    private static Action<string>? logger;
    private static Action<string>? reportActivity;
    private static bool warned;

    internal static bool TryInstall(HarmonyLib.Harmony harmony, Action<string> warningLogger)
    {
        logger = warningLogger;
        if (installAttempted)
            return installed;

        installAttempted = true;
        try
        {
            Type cameraType = OnFootBodyViewRuntime.FindGameType(CameraTypeNames);
            MethodInfo[] candidates = cameraType.GetMethods(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(method => method.Name == "LateUpdate"
                    && method.ReturnType == typeof(void)
                    && method.GetParameters().Length == 0)
                .ToArray();
            if (candidates.Length != 1)
                throw new MissingMethodException(cameraType.FullName, "LateUpdate()");

            MethodInfo postfix = typeof(OnFootFirstPersonCameraOffset).GetMethod(
                nameof(CameraLateUpdatePostfix), BindingFlags.Static | BindingFlags.NonPublic)!;
            harmony.Patch(candidates[0], postfix: new HarmonyMethod(postfix)
            {
                priority = Priority.Last
            });
            installed = true;
            warningLogger("On-foot camera offset hook installed after PlayerCamera.LateUpdate; offsets apply only while the S1CORE body view owns the local player.");
        }
        catch (Exception ex)
        {
            warningLogger($"On-foot camera offsets are unavailable ({ex.GetType().Name}: {ex.Message}).");
        }

        return installed;
    }

    internal static void Configure(
        bool isBodyViewOwned,
        int verticalCentimeters,
        int forwardCentimeters,
        Action<string>? activityReporter = null)
    {
        enabled = isBodyViewOwned;
        verticalOffsetCentimeters = Math.Clamp(verticalCentimeters, -25, 25);
        forwardOffsetCentimeters = Math.Clamp(forwardCentimeters, -25, 25);
        reportActivity = activityReporter;
    }

    private static void CameraLateUpdatePostfix(object __instance)
    {
        if (!enabled || verticalOffsetCentimeters == 0 && forwardOffsetCentimeters == 0)
            return;

        reportActivity?.Invoke("S1CORE first-person camera-offset callback");
        try
        {
            if (!OnFootBodyViewRuntime.IsEligibleCamera(__instance))
                return;

            object? renderedCamera = OnFootBodyViewRuntime.ReadMember(
                __instance.GetType(), __instance, "Camera", isStatic: false);
            if (renderedCamera == null)
                return;

            object? transform = OnFootBodyViewRuntime.ReadMember(
                renderedCamera.GetType(), renderedCamera, "transform", isStatic: false);
            if (transform == null)
                return;

            TransformAccessors accessors = TransformAccessorsByType.GetOrAdd(
                transform.GetType(), ResolveTransformAccessors);
            object? position = accessors.Position.GetValue(transform);
            object? up = accessors.Up.GetValue(transform);
            object? forward = accessors.Forward.GetValue(transform);
            if (position == null || up == null || forward == null)
                return;

            VectorAccessors vectorAccessors = VectorAccessorsByType.GetOrAdd(
                position.GetType(), ResolveVectorAccessors);
            CameraOffsetVector offsetPosition = CameraOffsetVector.Apply(
                vectorAccessors.Read(position),
                vectorAccessors.Read(up),
                vectorAccessors.Read(forward),
                Math.Clamp(verticalOffsetCentimeters / 100f, -MaximumOffsetMeters, MaximumOffsetMeters),
                Math.Clamp(forwardOffsetCentimeters / 100f, -MaximumOffsetMeters, MaximumOffsetMeters));
            accessors.Position.SetValue(transform, vectorAccessors.Create(offsetPosition));
        }
        catch (Exception ex)
        {
            if (warned)
                return;

            warned = true;
            logger?.Invoke($"On-foot camera offset stopped after an error ({ex.GetType().Name}: {ex.Message}).");
        }
        finally
        {
            reportActivity?.Invoke("outside S1CORE update");
        }
    }

    private static TransformAccessors ResolveTransformAccessors(Type type)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
        PropertyInfo position = type.GetProperty("position", flags)
            ?? throw new MissingMemberException(type.FullName, "position");
        PropertyInfo up = type.GetProperty("up", flags)
            ?? throw new MissingMemberException(type.FullName, "up");
        PropertyInfo forward = type.GetProperty("forward", flags)
            ?? throw new MissingMemberException(type.FullName, "forward");
        if (!position.CanRead || !position.CanWrite || !up.CanRead || !forward.CanRead)
            throw new MissingMemberException(type.FullName, "camera transform position/up/forward accessors");
        return new TransformAccessors(position, up, forward);
    }

    private static VectorAccessors ResolveVectorAccessors(Type type)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
        FieldInfo x = type.GetField("x", flags)
            ?? throw new MissingFieldException(type.FullName, "x");
        FieldInfo y = type.GetField("y", flags)
            ?? throw new MissingFieldException(type.FullName, "y");
        FieldInfo z = type.GetField("z", flags)
            ?? throw new MissingFieldException(type.FullName, "z");
        ConstructorInfo constructor = type.GetConstructor(new[] { typeof(float), typeof(float), typeof(float) })
            ?? throw new MissingMethodException(type.FullName, ".ctor(float, float, float)");
        return new VectorAccessors(x, y, z, constructor);
    }

    private sealed record TransformAccessors(PropertyInfo Position, PropertyInfo Up, PropertyInfo Forward);

    private sealed record VectorAccessors(FieldInfo X, FieldInfo Y, FieldInfo Z, ConstructorInfo Constructor)
    {
        internal CameraOffsetVector Read(object value)
            => new((float)X.GetValue(value)!, (float)Y.GetValue(value)!, (float)Z.GetValue(value)!);

        internal object Create(CameraOffsetVector value)
            => Constructor.Invoke(new object[] { value.X, value.Y, value.Z });
    }
}
