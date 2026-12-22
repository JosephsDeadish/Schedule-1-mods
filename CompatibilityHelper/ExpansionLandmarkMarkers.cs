using System.Reflection;

namespace CompatibilityHelper;

internal readonly record struct LandmarkPosition(float X, float Y, float Z);

internal interface IExpansionLandmarkInterop
{
    bool IsReady(string expansionId);
    bool TryToWorld(string expansionId, LandmarkPosition localPosition, out LandmarkPosition worldPosition);
    bool TryResolveLocation(string expansionId, string locationName, out LandmarkPosition worldPosition);
    bool HasMarker(string markerId);
    bool CreateMarker(string markerId, string label, LandmarkPosition worldPosition);
    bool RemoveMarker(string markerId);
}

internal sealed class ExpansionLandmarkRegistry
{
    private readonly IExpansionLandmarkInterop interop;
    private readonly Action<string> log;
    private readonly Func<long> getTimestamp;
    private readonly long retryTicks;
    private readonly Dictionary<string, Landmark> landmarks = new(StringComparer.Ordinal);
    private readonly HashSet<string> warnedLandmarks = new(StringComparer.Ordinal);
    private long nextUpdate;
    internal bool HasLandmarks => landmarks.Count != 0;

    internal ExpansionLandmarkRegistry(
        IExpansionLandmarkInterop interop,
        Action<string> log,
        Func<long>? getTimestamp = null,
        long? retryTicks = null)
    {
        this.interop = interop;
        this.log = log;
        this.getTimestamp = getTimestamp ?? (() => Environment.TickCount64);
        this.retryTicks = Math.Max(1, retryTicks ?? 2000);
    }

    internal bool Register(
        string ownerId,
        string landmarkId,
        string label,
        string expansionId,
        LandmarkPosition localPosition)
    {
        if (!IsValidPart(ownerId) || !IsValidPart(landmarkId)
            || string.IsNullOrWhiteSpace(label) || string.IsNullOrWhiteSpace(expansionId)
            || !float.IsFinite(localPosition.X) || !float.IsFinite(localPosition.Y) || !float.IsFinite(localPosition.Z))
            return false;

        string markerId = $"s1core.{ownerId.Trim()}.{landmarkId.Trim()}";
        if (landmarks.TryGetValue(markerId, out Landmark? existing))
        {
            if (existing.Published && !interop.RemoveMarker(markerId))
                return false;
            existing.Label = label.Trim();
            existing.ExpansionId = expansionId.Trim();
            existing.LocalPosition = localPosition;
            existing.Published = false;
        }
        else
        {
            landmarks.Add(markerId, new Landmark(
                markerId, label.Trim(), expansionId.Trim(), localPosition));
        }

        nextUpdate = 0;
        return true;
    }

    internal bool RegisterLocation(
        string ownerId,
        string landmarkId,
        string label,
        string expansionId,
        string locationName)
    {
        if (!IsValidPart(ownerId) || !IsValidPart(landmarkId)
            || string.IsNullOrWhiteSpace(label) || string.IsNullOrWhiteSpace(expansionId)
            || string.IsNullOrWhiteSpace(locationName) || locationName.Trim().Length > 128)
            return false;

        string markerId = $"s1core.{ownerId.Trim()}.{landmarkId.Trim()}";
        if (landmarks.TryGetValue(markerId, out Landmark? existing))
        {
            if (existing.Published && !interop.RemoveMarker(markerId))
                return false;
            existing.Label = label.Trim();
            existing.ExpansionId = expansionId.Trim();
            existing.LocationName = locationName.Trim();
            existing.Published = false;
        }
        else
        {
            landmarks.Add(markerId, new Landmark(
                markerId, label.Trim(), expansionId.Trim(), default)
            {
                LocationName = locationName.Trim()
            });
        }

        nextUpdate = 0;
        return true;
    }

    internal bool Unregister(string ownerId, string landmarkId)
    {
        if (!IsValidPart(ownerId) || !IsValidPart(landmarkId))
            return false;
        string markerId = GetMarkerId(ownerId, landmarkId);
        if (!landmarks.Remove(markerId, out Landmark? landmark))
            return false;
        warnedLandmarks.Remove(markerId);
        if (landmark.Published)
        {
            try { interop.RemoveMarker(markerId); }
            catch (Exception ex) { log($"Expansion map marker '{markerId}' could not be removed ({ex.GetType().Name}: {ex.Message})."); }
        }
        return true;
    }

    internal int UnregisterOwner(string ownerId)
    {
        if (!IsValidPart(ownerId))
            return 0;
        string prefix = $"s1core.{ownerId.Trim()}.";
        string[] markerIds = landmarks.Keys
            .Where(id => id.StartsWith(prefix, StringComparison.Ordinal))
            .ToArray();
        foreach (string markerId in markerIds)
        {
            Landmark landmark = landmarks[markerId];
            if (landmark.Published)
            {
                try { interop.RemoveMarker(markerId); }
                catch (Exception ex) { log($"Expansion map marker '{markerId}' could not be removed ({ex.GetType().Name}: {ex.Message})."); }
            }
            landmarks.Remove(markerId);
            warnedLandmarks.Remove(markerId);
        }
        return markerIds.Length;
    }

    internal void Tick()
    {
        long now = getTimestamp();
        if (landmarks.Count == 0 || now < nextUpdate)
            return;

        nextUpdate = now + retryTicks;
        foreach (Landmark landmark in landmarks.Values)
        {
            try
            {
                if (landmark.Published)
                {
                    if (interop.HasMarker(landmark.MarkerId))
                        continue;
                    landmark.Published = false;
                }

                LandmarkPosition world;
                if (landmark.LocationName is string locationName)
                {
                    if (!interop.TryResolveLocation(landmark.ExpansionId, locationName, out world))
                        continue;
                }
                else if (!interop.IsReady(landmark.ExpansionId)
                         || !interop.TryToWorld(landmark.ExpansionId, landmark.LocalPosition, out world))
                    continue;

                landmark.Published = interop.CreateMarker(landmark.MarkerId, landmark.Label, world);
                if (landmark.Published)
                    warnedLandmarks.Remove(landmark.MarkerId);
            }
            catch (Exception ex)
            {
                if (warnedLandmarks.Add(landmark.MarkerId))
                    log($"Expansion map marker '{landmark.MarkerId}' was not updated ({ex.GetType().Name}: {ex.Message}).");
            }
        }
    }

    internal void Clear()
    {
        foreach (Landmark landmark in landmarks.Values)
        {
            if (landmark.Published)
            {
                try { interop.RemoveMarker(landmark.MarkerId); }
                catch (Exception ex)
                {
                    log($"Expansion map marker '{landmark.MarkerId}' could not be removed ({ex.GetType().Name}: {ex.Message}).");
                }
            }
        }
        landmarks.Clear();
        warnedLandmarks.Clear();
        nextUpdate = 0;
    }

    private static bool IsValidPart(string value)
        => !string.IsNullOrWhiteSpace(value)
            && value.Trim().Length <= 64
            && value.Trim().All(character => char.IsLetterOrDigit(character) || character is '.' or '_' or '-');

    private static string GetMarkerId(string ownerId, string landmarkId)
        => $"s1core.{ownerId.Trim()}.{landmarkId.Trim()}";

    private sealed class Landmark
    {
        internal Landmark(string markerId, string label, string expansionId, LandmarkPosition localPosition)
        {
            MarkerId = markerId;
            Label = label;
            ExpansionId = expansionId;
            LocalPosition = localPosition;
        }

        internal string MarkerId { get; }
        internal string Label { get; set; }
        internal string ExpansionId { get; set; }
        internal LandmarkPosition LocalPosition { get; set; }
        internal string? LocationName { get; set; }
        internal bool Published { get; set; }
    }
}

internal sealed class ReflectionExpansionLandmarkInterop : IExpansionLandmarkInterop
{
    private const BindingFlags PublicStatic = BindingFlags.Public | BindingFlags.Static;
    private static readonly AssemblyAwareCache<Type> ExpansionApiType =
        new(() => FindTypeCore("MapExpansions.MapExpansionsApi"));
    private static readonly AssemblyAwareCache<Type> LocationRefType =
        new(() => FindTypeCore("MapExpansions.LocationRef"));
    private static readonly AssemblyAwareCache<Type> Vector3Type =
        new(() => FindTypeCore("UnityEngine.Vector3"));
    private static readonly AssemblyAwareCache<Type> QuaternionType =
        new(() => FindTypeCore("UnityEngine.Quaternion"));
    private static readonly AssemblyAwareCache<Type> PoiBuilderType =
        new(() => FindTypeCore("S1API.Map.MapPOIBuilder"));
    private static readonly AssemblyAwareCache<Type> PoiManagerType =
        new(() => FindTypeCore("S1API.Map.MapPOIManager"));

    public bool IsReady(string expansionId)
    {
        Type api = ExpansionApiType.Value
            ?? throw new InvalidOperationException("MapExpansions API is not loaded.");
        MethodInfo method = api.GetMethod("IsReady", PublicStatic, null, new[] { typeof(string) }, null)
            ?? throw new MissingMethodException(api.FullName, "IsReady(string)");
        return method.Invoke(null, new object[] { expansionId }) is true;
    }

    public bool TryToWorld(string expansionId, LandmarkPosition localPosition, out LandmarkPosition worldPosition)
    {
        Type vectorType = Vector3Type.Value
            ?? throw new InvalidOperationException("UnityEngine.Vector3 is not loaded.");
        Type api = ExpansionApiType.Value
            ?? throw new InvalidOperationException("MapExpansions API is not loaded.");
        MethodInfo method = api.GetMethod("TryToWorld", PublicStatic, null,
            new[] { typeof(string), vectorType, vectorType.MakeByRefType() }, null)
            ?? throw new MissingMethodException(api.FullName, "TryToWorld(string, Vector3, out Vector3)");
        ConstructorInfo constructor = vectorType.GetConstructor(new[] { typeof(float), typeof(float), typeof(float) })
            ?? throw new MissingMethodException(vectorType.FullName, ".ctor(float, float, float)");
        object local = constructor.Invoke(new object[] { localPosition.X, localPosition.Y, localPosition.Z });
        object?[] arguments = { expansionId, local, Activator.CreateInstance(vectorType) };
        if (method.Invoke(null, arguments) is not true || arguments[2] == null)
        {
            worldPosition = default;
            return false;
        }

        object world = arguments[2]!;
        worldPosition = new LandmarkPosition(
            ReadCoordinate(vectorType, world, "x"),
            ReadCoordinate(vectorType, world, "y"),
            ReadCoordinate(vectorType, world, "z"));
        return true;
    }

    public bool TryResolveLocation(string expansionId, string locationName, out LandmarkPosition worldPosition)
    {
        Type api = ExpansionApiType.Value
            ?? throw new InvalidOperationException("MapExpansions API is not loaded.");
        Type locationRefType = LocationRefType.Value
            ?? throw new InvalidOperationException("MapExpansions LocationRef is not loaded.");
        Type vectorType = Vector3Type.Value
            ?? throw new InvalidOperationException("UnityEngine.Vector3 is not loaded.");
        Type quaternionType = QuaternionType.Value
            ?? throw new InvalidOperationException("UnityEngine.Quaternion is not loaded.");
        ConstructorInfo locationConstructor = locationRefType.GetConstructor(new[] { typeof(string), typeof(string) })
            ?? throw new MissingMethodException(locationRefType.FullName, ".ctor(string, string)");
        MethodInfo method = api.GetMethods(PublicStatic).SingleOrDefault(candidate =>
        {
            ParameterInfo[] parameters = candidate.GetParameters();
            return candidate.Name == "TryResolve"
                && candidate.ReturnType == typeof(bool)
                && parameters.Length == 3
                && parameters[0].ParameterType == locationRefType
                && parameters[1].ParameterType == vectorType.MakeByRefType()
                && parameters[2].ParameterType == quaternionType.MakeByRefType();
        }) ?? throw new MissingMethodException(api.FullName, "TryResolve(LocationRef, out Vector3, out Quaternion)");

        object location = locationConstructor.Invoke(new object[] { expansionId, locationName });
        object?[] arguments = { location, Activator.CreateInstance(vectorType), Activator.CreateInstance(quaternionType) };
        if (method.Invoke(null, arguments) is not true || arguments[1] == null)
        {
            worldPosition = default;
            return false;
        }

        object world = arguments[1]!;
        worldPosition = new LandmarkPosition(
            ReadCoordinate(vectorType, world, "x"),
            ReadCoordinate(vectorType, world, "y"),
            ReadCoordinate(vectorType, world, "z"));
        return float.IsFinite(worldPosition.X)
            && float.IsFinite(worldPosition.Y)
            && float.IsFinite(worldPosition.Z);
    }

    public bool HasMarker(string markerId)
    {
        Type manager = PoiManagerType.Value
            ?? throw new InvalidOperationException("S1API MapPOIManager is not loaded.");
        MethodInfo get = manager.GetMethod("Get", PublicStatic, null, new[] { typeof(string) }, null)
            ?? throw new MissingMethodException(manager.FullName, "Get(string)");
        return get.Invoke(null, new object[] { markerId }) != null;
    }

    public bool CreateMarker(string markerId, string label, LandmarkPosition worldPosition)
    {
        Type builderType = PoiBuilderType.Value
            ?? throw new InvalidOperationException("S1API MapPOIBuilder is not loaded.");
        Type vectorType = Vector3Type.Value
            ?? throw new InvalidOperationException("UnityEngine.Vector3 is not loaded.");
        Type manager = PoiManagerType.Value
            ?? throw new InvalidOperationException("S1API MapPOIManager is not loaded.");
        MethodInfo get = manager.GetMethod("Get", PublicStatic, null, new[] { typeof(string) }, null)
            ?? throw new MissingMethodException(manager.FullName, "Get(string)");
        if (get.Invoke(null, new object[] { markerId }) != null)
            throw new InvalidOperationException($"Marker ID '{markerId}' is already registered.");

        ConstructorInfo builderConstructor = builderType.GetConstructor(new[] { typeof(string) })
            ?? throw new MissingMethodException(builderType.FullName, ".ctor(string)");
        object builder = builderConstructor.Invoke(new object[] { markerId });
        MethodInfo withLabel = builderType.GetMethod("WithLabel", BindingFlags.Public | BindingFlags.Instance,
            null, new[] { typeof(string) }, null)
            ?? throw new MissingMethodException(builderType.FullName, "WithLabel(string)");
        MethodInfo withPosition = builderType.GetMethod("WithPosition", BindingFlags.Public | BindingFlags.Instance,
            null, new[] { vectorType }, null)
            ?? throw new MissingMethodException(builderType.FullName, "WithPosition(Vector3)");
        MethodInfo build = builderType.GetMethod("Build", BindingFlags.Public | BindingFlags.Instance,
            null, Type.EmptyTypes, null)
            ?? throw new MissingMethodException(builderType.FullName, "Build()");
        ConstructorInfo vectorConstructor = vectorType.GetConstructor(new[] { typeof(float), typeof(float), typeof(float) })
            ?? throw new MissingMethodException(vectorType.FullName, ".ctor(float, float, float)");
        object vector = vectorConstructor.Invoke(new object[] { worldPosition.X, worldPosition.Y, worldPosition.Z });
        builder = withLabel.Invoke(builder, new object[] { label }) ?? builder;
        builder = withPosition.Invoke(builder, new[] { vector }) ?? builder;
        return build.Invoke(builder, null) != null;
    }

    public bool RemoveMarker(string markerId)
    {
        Type manager = PoiManagerType.Value
            ?? throw new InvalidOperationException("S1API MapPOIManager is not loaded.");
        MethodInfo remove = manager.GetMethod("Remove", PublicStatic, null, new[] { typeof(string) }, null)
            ?? throw new MissingMethodException(manager.FullName, "Remove(string)");
        return remove.Invoke(null, new object[] { markerId }) is true;
    }

    private static float ReadCoordinate(Type vectorType, object vector, string name)
        => vectorType.GetField(name, BindingFlags.Public | BindingFlags.Instance)?.GetValue(vector) is float field
            ? field
            : vectorType.GetProperty(name, BindingFlags.Public | BindingFlags.Instance)?.GetValue(vector) is float property
                ? property
                : throw new MissingMemberException(vectorType.FullName, name);

    private static Type? FindTypeCore(string fullName)
    {
        Type? type = Type.GetType(fullName, throwOnError: false);
        if (type != null)
            return type;
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            type = assembly.GetType(fullName, throwOnError: false);
            if (type != null)
                return type;
        }
        return null;
    }
}

public static class ExpansionMapMarkers
{
    private static ExpansionLandmarkRegistry? registry;

    public static bool RegisterLandmark(
        string ownerId,
        string landmarkId,
        string label,
        string expansionId,
        float localX,
        float localY,
        float localZ)
    {
        registry ??= new ExpansionLandmarkRegistry(
            new ReflectionExpansionLandmarkInterop(),
            message => logger?.Invoke(message));
        return registry.Register(ownerId, landmarkId, label, expansionId,
            new LandmarkPosition(localX, localY, localZ));
    }

    public static bool RegisterKnownLocation(
        string ownerId,
        string landmarkId,
        string label,
        string expansionId,
        string locationName)
    {
        registry ??= new ExpansionLandmarkRegistry(
            new ReflectionExpansionLandmarkInterop(),
            message => logger?.Invoke(message));
        return registry.RegisterLocation(ownerId, landmarkId, label, expansionId, locationName);
    }

    public static bool UnregisterLandmark(string ownerId, string landmarkId)
        => registry?.Unregister(ownerId, landmarkId) == true;

    public static int UnregisterOwner(string ownerId)
        => registry?.UnregisterOwner(ownerId) ?? 0;

    private static Action<string>? logger;

    internal static void Initialize(Action<string> warningLogger)
    {
        logger = warningLogger;
        registry ??= new ExpansionLandmarkRegistry(
            new ReflectionExpansionLandmarkInterop(), message => logger?.Invoke(message));
    }

    internal static void Tick() => registry?.Tick();
    internal static bool HasLandmarks => registry?.HasLandmarks == true;

    internal static void Shutdown()
    {
        registry?.Clear();
        registry = null;
        logger = null;
    }
}
