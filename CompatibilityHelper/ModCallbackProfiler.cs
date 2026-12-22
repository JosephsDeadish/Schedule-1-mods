using System.Diagnostics;
using System.Reflection;
using System.Collections.Concurrent;
using HarmonyLib;
using MelonLoader;

namespace CompatibilityHelper;

internal sealed class ModCallbackProfiler
{
    private const int MaximumCallbacks = 256;
    private const int MaximumNesting = 64;
    private const int MaximumHarmonyTargetsScanned = 4096;
    private const int MaximumHarmonyCallbacksScanned = 8192;
    private static readonly string[] CallbackNames = { "OnUpdate", "OnLateUpdate", "OnFixedUpdate" };
    private static readonly BindingFlags InstanceMethods =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly MethodInfo PrefixMethod =
        typeof(ModCallbackProfiler).GetMethod(nameof(Prefix), BindingFlags.Static | BindingFlags.NonPublic)!;
    private static readonly MethodInfo FinalizerMethod =
        typeof(ModCallbackProfiler).GetMethod(nameof(Finalizer), BindingFlags.Static | BindingFlags.NonPublic)!;
    private static readonly ConcurrentDictionary<MethodBase, ConcurrentDictionary<MelonBase, CallbackStatistics>> CallbackIndices = new();
    private static readonly ConcurrentDictionary<MethodBase, CallbackStatistics> HarmonyCallbackIndices = new();
    private static readonly List<CallbackStatistics> Statistics = new();
    private static readonly List<MethodBase> PatchedMethods = new();
    [ThreadStatic] private static CallbackFrame[]? callbackStack;
    [ThreadStatic] private static int callbackDepth;
    private bool enabled;
    private long nextScanAt;
    private long profilingStartedAt;
    private string? activeScope;
    private bool limitWarningLogged;
    private bool targetScanLimitWarningLogged;
    private int mainThreadId;

    internal bool Enabled => enabled;

    internal void Shutdown(HarmonyLib.Harmony harmony, Action<string> warningLogger, Action<string> activityReporter)
    {
        enabled = false;
        Unpatch(harmony, warningLogger);
        ResetActivity(activityReporter);
    }

    internal void Update(
        HarmonyLib.Harmony harmony,
        bool shouldEnable,
        IEnumerable<MelonBase> melons,
        string configuredScope,
        Action<string> warningLogger,
        Action<string> activityReporter)
    {
        if (enabled && shouldEnable
            && !string.Equals(activeScope, configuredScope, StringComparison.Ordinal))
        {
            Unpatch(harmony, warningLogger);
            activeScope = configuredScope;
            profilingStartedAt = Stopwatch.GetTimestamp();
            nextScanAt = 0;
        }

        if (enabled != shouldEnable)
        {
            enabled = shouldEnable;
            if (!enabled)
            {
                Unpatch(harmony, warningLogger);
                activeScope = null;
                ResetActivity(activityReporter);
                return;
            }
            nextScanAt = 0;
            profilingStartedAt = Stopwatch.GetTimestamp();
            activeScope = configuredScope;
            mainThreadId = Environment.CurrentManagedThreadId;
        }

        if (mainThreadId == 0)
            mainThreadId = Environment.CurrentManagedThreadId;
        reportActivity = activityReporter;
        if (!enabled)
            return;
        activeProfiler = this;
        if (Stopwatch.GetTimestamp() < nextScanAt)
            return;

        nextScanAt = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 15;
        ProfilerScopeMatcher scope = ProfilerScopeMatcher.Parse(configuredScope);
        MelonBase[] snapshot;
        try { snapshot = melons.ToArray(); }
        catch (Exception ex)
        {
            warningLogger($"Mod callback inventory could not be refreshed ({ex.GetType().Name}); the current callback profile remains active.");
            return;
        }

        foreach (MelonBase melon in snapshot)
        {
            Type melonType;
            try { melonType = melon.GetType(); }
            catch { continue; }
            if (melonType.Assembly == typeof(CompatibilityHelperMod).Assembly)
                continue;
            if (!scope.Includes(melon.Info?.Name, melon.MelonTypeName, melon.HarmonyInstance?.Id,
                    melonType.Assembly.GetName().Name))
                continue;

            foreach (string callbackName in CallbackNames)
            {
                MethodInfo? callback;
                try { callback = melonType.GetMethod(callbackName, InstanceMethods, null, Type.EmptyTypes, null); }
                catch { continue; }
                if (!IsOverride(callback, typeof(MelonBase)))
                    continue;
                RegisterAndPatch(harmony, melon, callback!, warningLogger);
            }
        }

        ScanHarmonyCallbacks(harmony, snapshot, scope, warningLogger);
    }

    private void ScanHarmonyCallbacks(
        HarmonyLib.Harmony harmony,
        MelonBase[] melons,
        ProfilerScopeMatcher scope,
        Action<string> warningLogger)
    {
        int scannedTargets = 0;
        int scannedCallbacks = 0;
        IEnumerable<MethodBase> targets;
        try { targets = HarmonyLib.Harmony.GetAllPatchedMethods(); }
        catch (Exception ex)
        {
            warningLogger($"Harmony callback inventory could not be refreshed ({ex.GetType().Name}); lifecycle callback profiling remains active.");
            return;
        }

        var registeredOwners = melons.Select(melon =>
        {
            try
            {
                return new HarmonyPatchOwnerAttribution.RegisteredOwner(
                    melon.Info?.Name,
                    melon.Info?.Version.ToString(),
                    melon.HarmonyInstance?.Id,
                    melon.MelonAssembly?.Assembly ?? melon.GetType().Assembly);
            }
            catch
            {
                return default;
            }
        }).ToArray();

        foreach (MethodBase target in targets)
        {
            if (++scannedTargets > MaximumHarmonyTargetsScanned)
            {
                if (!targetScanLimitWarningLogged)
                {
                    targetScanLimitWarningLogged = true;
                    warningLogger($"Harmony callback profiling stopped its inventory after {MaximumHarmonyTargetsScanned} patched targets; lifecycle callback profiling remains active.");
                }
                break;
            }

            HarmonyLib.Patches? patches;
            try { patches = HarmonyLib.Harmony.GetPatchInfo(target); }
            catch { continue; }
            if (patches == null)
                continue;

            foreach (HarmonyLib.Patch patch in patches.Prefixes
                .Concat(patches.Postfixes)
                .Concat(patches.Finalizers))
            {
                if (++scannedCallbacks > MaximumHarmonyCallbacksScanned)
                {
                    if (!targetScanLimitWarningLogged)
                    {
                        targetScanLimitWarningLogged = true;
                        warningLogger($"Harmony callback profiling stopped its inventory after {MaximumHarmonyCallbacksScanned} patch registrations; lifecycle callback profiling remains active.");
                    }
                    return;
                }
                if (Statistics.Count >= MaximumCallbacks)
                {
                    if (!limitWarningLogged)
                    {
                        limitWarningLogged = true;
                        warningLogger($"Mod callback profiler reached its {MaximumCallbacks}-callback limit; additional callbacks are not instrumented.");
                    }
                    return;
                }

                MethodInfo callback;
                try { callback = patch.PatchMethod; }
                catch { continue; }

                Assembly? assembly = callback.DeclaringType?.Assembly;
                if (assembly == null || assembly == typeof(CompatibilityHelperMod).Assembly)
                    continue;

                string assemblyName;
                try { assemblyName = assembly.GetName().Name ?? string.Empty; }
                catch { assemblyName = string.Empty; }
                bool selected = scope.Includes(patch.owner, assemblyName)
                    || registeredOwners.Any(owner =>
                        (string.Equals(owner.HarmonyId, patch.owner, StringComparison.Ordinal)
                            || ReferenceEquals(owner.Assembly, assembly))
                        && scope.Includes(owner.Name, owner.Version,
                            owner.HarmonyId, owner.Assembly?.GetName().Name));
                if (!selected)
                    continue;

                string owner = HarmonyPatchOwnerAttribution.Format(patch.owner ?? "(unknown Harmony owner)",
                    assembly, registeredOwners);
                RegisterHarmonyCallbackAndPatch(harmony, callback, owner, warningLogger);
            }
        }
    }

    internal void LogReport(Action<string> logger, int maximumEntries = 20)
    {
        foreach (string line in GetReportLines(maximumEntries))
            logger(line);
    }

    internal string[] GetReportLines(int maximumEntries = 20)
    {
        CallbackStatistics[] snapshot;
        lock (CallbackIndices)
            snapshot = Statistics.ToArray();
        CallbackStatistics[] ordered = snapshot
            .OrderByDescending(entry => Interlocked.Read(ref entry.TotalInclusiveTicks))
            .ThenBy(entry => entry.Label, StringComparer.OrdinalIgnoreCase)
            .Take(Math.Clamp(maximumEntries, 1, 50))
            .ToArray();

        double durationSeconds = Math.Max(0, Stopwatch.GetTimestamp() - profilingStartedAt)
            / (double)Stopwatch.Frequency;
        var lines = new List<string>(ordered.Length + 1)
        {
            $"Mod callback profiling: {snapshot.Length} callbacks tracked (top {ordered.Length}), maximum {MaximumCallbacks}, enabled for {durationSeconds:F1} s; per-callback managed allocations are current-thread deltas, and inclusive time includes nested callbacks."
        };
        foreach (CallbackStatistics entry in ordered)
        {
            long count = Interlocked.Read(ref entry.InvocationCount);
            long inclusive = Interlocked.Read(ref entry.TotalInclusiveTicks);
            long exclusive = Interlocked.Read(ref entry.TotalExclusiveTicks);
            long inclusiveAllocated = Interlocked.Read(ref entry.TotalInclusiveAllocatedBytes);
            long exclusiveAllocated = Interlocked.Read(ref entry.TotalExclusiveAllocatedBytes);
            double inclusiveMs = inclusive * 1000d / Stopwatch.Frequency;
            double exclusiveMs = exclusive * 1000d / Stopwatch.Frequency;
            double callsPerSecond = durationSeconds > 0 ? count / durationSeconds : 0;
            string owners = entry.Owners.Length == 0 ? string.Empty : $" owners: {string.Join(", ", entry.Owners)};";
            lines.Add($"{entry.Label}{owners} {count} calls ({callsPerSecond:F2}/s); inclusive total/avg/max {inclusiveMs:F2}/{AverageMs(inclusive, count):F4}/{TicksToMs(Interlocked.Read(ref entry.MaxInclusiveTicks)):F2} ms; exclusive total/avg/max {exclusiveMs:F2}/{AverageMs(exclusive, count):F4}/{TicksToMs(Interlocked.Read(ref entry.MaxExclusiveTicks)):F2} ms; managed allocations inclusive total/avg/max {inclusiveAllocated}/{Average(inclusiveAllocated, count):F1}/{Interlocked.Read(ref entry.MaxInclusiveAllocatedBytes)} bytes; exclusive total/avg/max {exclusiveAllocated}/{Average(exclusiveAllocated, count):F1}/{Interlocked.Read(ref entry.MaxExclusiveAllocatedBytes)} bytes.");
        }
        return lines.ToArray();
    }

    private static bool IsOverride(MethodInfo? method, Type baseType)
    {
        if (method == null || method.IsStatic || method.ReturnType != typeof(void)
            || method.GetParameters().Length != 0 || !method.IsVirtual
            || method.DeclaringType == null || method.DeclaringType == baseType)
            return false;
        try { return method.GetBaseDefinition().DeclaringType == baseType; }
        catch { return false; }
    }

    private void RegisterAndPatch(
        HarmonyLib.Harmony harmony,
        MelonBase melon,
        MethodInfo callback,
        Action<string> warningLogger)
    {
        lock (CallbackIndices)
        {
            if (CallbackIndices.TryGetValue(callback, out ConcurrentDictionary<MelonBase, CallbackStatistics>? instances)
                && instances.ContainsKey(melon))
                return;
            if (Statistics.Count >= MaximumCallbacks)
            {
                if (!limitWarningLogged)
                {
                    limitWarningLogged = true;
                    warningLogger($"Mod callback profiler reached its {MaximumCallbacks}-callback limit; additional callbacks are not instrumented.");
                }
                return;
            }

            string owner;
            try
            {
                string modName = melon.Info?.Name ?? melon.MelonTypeName;
                string version = melon.Info?.Version.ToString() ?? "version unavailable";
                AssemblyName assembly = callback.DeclaringType!.Assembly.GetName();
                owner = $"{modName} {version} ({assembly.Name} {assembly.Version}) [{callback.DeclaringType.FullName}]";
            }
            catch
            {
                owner = $"{callback.DeclaringType?.Assembly.GetName().Name ?? "unknown mod"} [{callback.DeclaringType?.FullName}]";
            }

            string label = $"{owner}.{callback.Name}";
            var entry = new CallbackStatistics(label);
            Statistics.Add(entry);
            instances ??= CallbackIndices.GetOrAdd(callback,
                static _ => new ConcurrentDictionary<MelonBase, CallbackStatistics>());
            instances.TryAdd(melon, entry);
            try
            {
                if (!PatchedMethods.Contains(callback))
                {
                    harmony.Patch(callback,
                        prefix: new HarmonyMethod(PrefixMethod),
                        finalizer: new HarmonyMethod(FinalizerMethod));
                    PatchedMethods.Add(callback);
                }
            }
            catch (Exception ex)
            {
                instances.TryRemove(melon, out _);
                if (instances.IsEmpty)
                    CallbackIndices.TryRemove(callback, out _);
                Statistics.RemoveAt(Statistics.Count - 1);
                warningLogger($"Callback profiler could not instrument {label} ({ex.GetType().Name}); the callback remains unchanged.");
            }
        }
    }

    private void RegisterHarmonyCallbackAndPatch(
        HarmonyLib.Harmony harmony,
        MethodInfo callback,
        string owner,
        Action<string> warningLogger)
    {
        if (HarmonyCallbackIndices.TryGetValue(callback, out CallbackStatistics? existing))
        {
            existing.AddOwner(owner);
            return;
        }

        lock (CallbackIndices)
        {
            if (HarmonyCallbackIndices.TryGetValue(callback, out existing))
            {
                existing.AddOwner(owner);
                return;
            }
            if (Statistics.Count >= MaximumCallbacks)
            {
                if (!limitWarningLogged)
                {
                    limitWarningLogged = true;
                    warningLogger($"Mod callback profiler reached its {MaximumCallbacks}-callback limit; additional callbacks are not instrumented.");
                }
                return;
            }

            string label = $"Harmony callback: {callback.DeclaringType?.FullName}.{callback.Name}";
            var entry = new CallbackStatistics(label);
            entry.AddOwner(owner);
            Statistics.Add(entry);
            try
            {
                harmony.Patch(callback,
                    prefix: new HarmonyMethod(PrefixMethod),
                    finalizer: new HarmonyMethod(FinalizerMethod));
                PatchedMethods.Add(callback);
                HarmonyCallbackIndices.TryAdd(callback, entry);
            }
            catch (Exception ex)
            {
                Statistics.RemoveAt(Statistics.Count - 1);
                warningLogger($"Callback profiler could not instrument {label} ({ex.GetType().Name}); the callback remains unchanged.");
            }
        }
    }

    private static void Prefix(object __instance, MethodBase __originalMethod, out CallbackInvocation __state)
    {
        __state = default;
        try
        {
            CallbackStatistics? statistics;
            if (__instance is MelonBase melon
                && CallbackIndices.TryGetValue(__originalMethod,
                    out ConcurrentDictionary<MelonBase, CallbackStatistics>? instances)
                && instances.TryGetValue(melon, out statistics))
            {
            }
            else if (!HarmonyCallbackIndices.TryGetValue(__originalMethod, out statistics))
                return;

            CallbackFrame[] stack = callbackStack ?? (callbackStack = new CallbackFrame[MaximumNesting]);
            int depth = callbackDepth;
            if (depth >= stack.Length)
                return;

            long startedAt = Stopwatch.GetTimestamp();
            long allocatedAt = GC.GetAllocatedBytesForCurrentThread();
            stack[depth] = new CallbackFrame(statistics, startedAt, allocatedAt);
            callbackDepth = depth + 1;
            __state = new CallbackInvocation(statistics, depth, startedAt, allocatedAt);
            ModCallbackProfiler? profiler = Volatile.Read(ref activeProfiler);
            if (profiler != null && Environment.CurrentManagedThreadId == profiler.mainThreadId)
                profiler.ReportActivity(statistics.Activity);
        }
        catch
        {
            __state = default;
        }
    }

    private Action<string>? reportActivity;

    private static Exception? Finalizer(Exception? __exception, CallbackInvocation __state)
    {
        if (!__state.IsValid)
            return __exception;
        try
        {
            long elapsedTicks = Math.Max(0, Stopwatch.GetTimestamp() - __state.StartedAt);
            long allocatedBytes = Math.Max(0,
                GC.GetAllocatedBytesForCurrentThread() - __state.AllocatedAtStart);
            CallbackFrame[]? stack = callbackStack;
            int depth = callbackDepth;
            if (stack == null || depth != __state.Depth + 1
                || !ReferenceEquals(stack[__state.Depth].Statistics, __state.Statistics))
                return __exception;

            long exclusiveTicks = Math.Max(0, elapsedTicks - stack[__state.Depth].ChildTicks);
            long exclusiveAllocatedBytes = Math.Max(0,
                allocatedBytes - stack[__state.Depth].ChildAllocatedBytes);
            Record(__state.Statistics, elapsedTicks, exclusiveTicks,
                allocatedBytes, exclusiveAllocatedBytes);
            callbackDepth = __state.Depth;
            if (__state.Depth > 0)
            {
                stack[__state.Depth - 1].ChildTicks += elapsedTicks;
                stack[__state.Depth - 1].ChildAllocatedBytes += allocatedBytes;
            }
            var profiler = Volatile.Read(ref activeProfiler);
            if (profiler != null && Environment.CurrentManagedThreadId == profiler.mainThreadId)
                profiler.ReportActivity(__state.Depth > 0
                    ? stack[__state.Depth - 1].Statistics.Activity
                    : "outside mod callback");
        }
        catch { }
        return __exception;
    }

    private static ModCallbackProfiler? activeProfiler;

    private void ReportActivity(string activity)
    {
        try { reportActivity?.Invoke(activity); }
        catch { }
    }

    private static void Record(
        CallbackStatistics entry,
        long inclusive,
        long exclusive,
        long inclusiveAllocated,
        long exclusiveAllocated)
    {
        Interlocked.Increment(ref entry.InvocationCount);
        Interlocked.Add(ref entry.TotalInclusiveTicks, inclusive);
        Interlocked.Add(ref entry.TotalExclusiveTicks, exclusive);
        Interlocked.Add(ref entry.TotalInclusiveAllocatedBytes, inclusiveAllocated);
        Interlocked.Add(ref entry.TotalExclusiveAllocatedBytes, exclusiveAllocated);
        UpdateMaximum(ref entry.MaxInclusiveTicks, inclusive);
        UpdateMaximum(ref entry.MaxExclusiveTicks, exclusive);
        UpdateMaximum(ref entry.MaxInclusiveAllocatedBytes, inclusiveAllocated);
        UpdateMaximum(ref entry.MaxExclusiveAllocatedBytes, exclusiveAllocated);
    }

    private static void UpdateMaximum(ref long target, long value)
    {
        long current;
        while (value > (current = Interlocked.Read(ref target))
            && Interlocked.CompareExchange(ref target, value, current) != current) { }
    }

    private void Unpatch(HarmonyLib.Harmony harmony, Action<string> warningLogger)
    {
        foreach (MethodBase callback in PatchedMethods.ToArray())
        {
            try
            {
                harmony.Unpatch(callback, PrefixMethod);
                harmony.Unpatch(callback, FinalizerMethod);
            }
            catch (Exception ex)
            {
                warningLogger($"Callback profiler could not remove its hooks from {callback.DeclaringType?.FullName}.{callback.Name} ({ex.GetType().Name}).");
            }
        }
        PatchedMethods.Clear();
        lock (CallbackIndices)
        {
            CallbackIndices.Clear();
            HarmonyCallbackIndices.Clear();
            Statistics.Clear();
        }
        limitWarningLogged = false;
        targetScanLimitWarningLogged = false;
    }

    private void ResetActivity(Action<string> activityReporter)
    {
        reportActivity = activityReporter;
        activeProfiler = null;
        activityReporter("outside mod callback");
    }

    private static double TicksToMs(long ticks) => ticks * 1000d / Stopwatch.Frequency;
    private static double AverageMs(long ticks, long count) => count <= 0 ? 0 : TicksToMs(ticks) / count;
    private static double Average(long value, long count) => count <= 0 ? 0 : (double)value / count;

    private sealed class CallbackStatistics
    {
        internal CallbackStatistics(string label)
        {
            Label = label;
            Activity = $"Mod callback: {label}";
        }
        internal string Label { get; }
        internal string Activity { get; }
        private readonly HashSet<string> owners = new(StringComparer.Ordinal);
        internal void AddOwner(string owner)
        {
            lock (owners)
                owners.Add(owner);
        }
        internal string[] Owners
        {
            get
            {
                lock (owners)
                    return owners.OrderBy(owner => owner, StringComparer.OrdinalIgnoreCase).ToArray();
            }
        }
        internal long InvocationCount;
        internal long TotalInclusiveTicks;
        internal long TotalExclusiveTicks;
        internal long MaxInclusiveTicks;
        internal long MaxExclusiveTicks;
        internal long TotalInclusiveAllocatedBytes;
        internal long TotalExclusiveAllocatedBytes;
        internal long MaxInclusiveAllocatedBytes;
        internal long MaxExclusiveAllocatedBytes;
    }

    private struct CallbackFrame
    {
        internal CallbackFrame(CallbackStatistics statistics, long startedAt, long allocatedAtStart)
        {
            Statistics = statistics;
            StartedAt = startedAt;
            AllocatedAtStart = allocatedAtStart;
            ChildTicks = 0;
            ChildAllocatedBytes = 0;
        }
        internal CallbackStatistics Statistics;
        internal long StartedAt;
        internal long AllocatedAtStart;
        internal long ChildTicks;
        internal long ChildAllocatedBytes;
    }

    private readonly struct CallbackInvocation
    {
        internal CallbackInvocation(CallbackStatistics statistics, int depth, long startedAt, long allocatedAtStart)
        {
            Statistics = statistics;
            Depth = depth;
            StartedAt = startedAt;
            AllocatedAtStart = allocatedAtStart;
        }
        internal CallbackStatistics Statistics { get; }
        internal int Depth { get; }
        internal long StartedAt { get; }
        internal long AllocatedAtStart { get; }
        internal bool IsValid => StartedAt != 0 && Statistics != null;
    }
}
