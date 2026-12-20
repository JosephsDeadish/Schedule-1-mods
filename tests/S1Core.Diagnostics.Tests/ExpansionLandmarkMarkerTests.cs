using CompatibilityHelper;

internal static class ExpansionLandmarkMarkerTests
{
    internal static void Run()
    {
        long now = 0;
        var api = new FakeInterop();
        var registry = new ExpansionLandmarkRegistry(api, _ => throw new InvalidOperationException(),
            () => now, retryTicks: 10);

        Check(!registry.Register("", "shop", "Shop", "expansion", new(1, 2, 3)),
            "Empty owner IDs must be rejected.");
        Check(!registry.Register("test.mod", "shop", "Shop", "expansion", new(float.NaN, 2, 3)),
            "Non-finite local coordinates must be rejected.");
        Check(registry.Register("test.mod", "shop", "Test Shop", "expansion", new(1, 2, 3)),
            "Valid expansion landmarks must register.");

        registry.Tick();
        Check(api.ReadyChecks == 1 && api.Conversions == 0 && api.Created.Count == 0,
            "Markers must wait until their expansion is ready.");
        api.Ready = true;
        now = 10;
        registry.Tick();
        Check(api.Created.TryGetValue("s1core.test.mod.shop", out var marker)
            && marker.Label == "Test Shop"
            && marker.Position == new LandmarkPosition(11, 22, 33),
            "Ready expansions must convert local coordinates before creating a phone-map marker.");
        int creates = api.CreateCalls;
        now = 20;
        registry.Tick();
        Check(api.CreateCalls == creates, "Existing markers must not be registered repeatedly.");

        api.Created.Remove("s1core.test.mod.shop");
        now = 30;
        registry.Tick();
        Check(api.CreateCalls == creates + 1,
            "A marker invalidated by a scene/world reload must be recreated.");

        Check(registry.Unregister("test.mod", "shop")
            && !api.Created.ContainsKey("s1core.test.mod.shop")
            && api.Removed.Contains("s1core.test.mod.shop"),
            "Unregistering a landmark must remove only its namespaced marker.");
        registry.Register("test.mod", "one", "One", "expansion", new(0, 0, 0));
        registry.Register("test.mod", "two", "Two", "expansion", new(0, 0, 0));
        registry.Register("other.mod", "one", "One", "expansion", new(0, 0, 0));
        Check(registry.UnregisterOwner("test.mod") == 2,
            "Owner cleanup must remove only that owner's registrations.");
        registry.Clear();
        Console.WriteLine("Expansion landmark marker checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private sealed class FakeInterop : IExpansionLandmarkInterop
    {
        internal bool Ready { get; set; }
        internal int ReadyChecks { get; private set; }
        internal int Conversions { get; private set; }
        internal int CreateCalls { get; private set; }
        internal Dictionary<string, (string Label, LandmarkPosition Position)> Created { get; } = new();
        internal HashSet<string> Removed { get; } = new();

        public bool IsReady(string expansionId)
        {
            ReadyChecks++;
            return Ready;
        }

        public bool TryToWorld(string expansionId, LandmarkPosition localPosition, out LandmarkPosition worldPosition)
        {
            Conversions++;
            worldPosition = new(localPosition.X + 10, localPosition.Y + 20, localPosition.Z + 30);
            return true;
        }

        public bool HasMarker(string markerId) => Created.ContainsKey(markerId);

        public bool CreateMarker(string markerId, string label, LandmarkPosition worldPosition)
        {
            CreateCalls++;
            return Created.TryAdd(markerId, (label, worldPosition));
        }

        public bool RemoveMarker(string markerId)
        {
            Removed.Add(markerId);
            return Created.Remove(markerId);
        }
    }
}
