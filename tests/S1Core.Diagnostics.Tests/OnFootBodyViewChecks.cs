using CompatibilityHelper;

internal static class OnFootBodyViewChecks
{
    internal static void Run()
    {
        LocalHeldItemVisibilityGate();
        GatesFailClosed();
        DefaultOffDoesNothing();
        GateTransitionsRestore();
        OwnershipChangeRestoresBeforeReapply();
        VehicleEntryHandoffRestores();
        MissedVehicleHandoffYieldsWithoutWrites();
        MissedVehicleHandoffWithChangedOwnerYieldsWithoutWrites();
        VehicleStateOfReplacementPlayerRestoresOldOwner();
        SamePlayerOwnerChangeWithoutVehicleRestores();
        FailureRollsBackAndStops();
        ExternalLayerChangeIsNotOverwritten();
        FacialRendererStateRestores();
        SceneResetRestores();
        Console.WriteLine("On-foot body view checks passed.");
    }

    private static void LocalHeldItemVisibilityGate()
    {
        Require(!LocalHeldItemVisibilityPolicy.ShouldBeActive(true, false),
            "Held-item renderers must not change until the on-foot body view owns state.");
        Require(!LocalHeldItemVisibilityPolicy.ShouldBeActive(false, true),
            "Held-item renderers must restore when the feature is disabled.");
        Require(LocalHeldItemVisibilityPolicy.ShouldBeActive(true, true),
            "Held-item ownership should be active only alongside an acquired on-foot body view.");
    }

    private static void GatesFailClosed()
    {
        var eligible = new OnFootBodyViewGates(
            IsInVehicle: false,
            CurrentVehiclePresent: false,
            CurrentVehicleSeatPresent: false,
            IsSkating: false,
            ActiveSkateboardPresent: false,
            IsRagdolled: false,
            CameraModeIsDefault: true,
            DialogueInProgress: false,
            ViewingAvatar: false,
            FreeCamEnabled: false,
            CameraTransformOverridden: false);
        Require(eligible.IsEligible, "A normal on-foot/default-camera state was rejected.");

        OnFootBodyViewGates[] unsafeStates =
        {
            eligible with { IsInVehicle = true },
            eligible with { CurrentVehiclePresent = true },
            eligible with { CurrentVehicleSeatPresent = true },
            eligible with { IsSkating = true },
            eligible with { ActiveSkateboardPresent = true },
            eligible with { IsRagdolled = true },
            eligible with { CameraModeIsDefault = false },
            eligible with { DialogueInProgress = true },
            eligible with { ViewingAvatar = true },
            eligible with { FreeCamEnabled = true },
            eligible with { CameraTransformOverridden = true }
        };
        Require(unsafeStates.All(state => !state.IsEligible), "An unsafe camera/player gate did not fail closed.");
    }

    private static void DefaultOffDoesNothing()
    {
        var fixture = new Fixture();
        fixture.Controller.Tick(enabled: false);
        Require(!fixture.Binding.MeshesVisible && !fixture.Binding.HeadDisabled, "Disabled feature changed state.");
        Require(fixture.Binding.MeshWrites == 0 && fixture.Binding.HeadWrites == 0, "Disabled feature called setters.");
    }

    private static void GateTransitionsRestore()
    {
        var fixture = new Fixture();
        fixture.Controller.Tick(enabled: true);
        Require(fixture.Binding.MeshesVisible && fixture.Binding.HeadDisabled, "Eligible on-foot view was not applied.");
        fixture.Controller.Tick(enabled: true);
        Require(fixture.Binding.MeshesVisible && fixture.Binding.HeadDisabled,
            "The active body view was incorrectly mistaken for an unsafe pre-existing state.");

        fixture.Binding.Eligible = false;
        fixture.CurrentBinding = fixture.Binding.Create("player");
        fixture.Controller.Tick(enabled: true);
        Require(!fixture.Binding.MeshesVisible && !fixture.Binding.HeadDisabled,
            "An NPC dialogue transition was not restored.");

        fixture.Binding.Eligible = true;
        fixture.CurrentBinding = fixture.Binding.Create("player");
        fixture.Controller.Tick(enabled: true);
        Require(fixture.Binding.MeshesVisible && fixture.Binding.HeadDisabled,
            "The body view did not resume after dialogue ended.");

        fixture.Binding.Eligible = false;
        fixture.CurrentBinding = fixture.Binding.Create("player");
        fixture.Controller.Tick(enabled: true);
        Require(!fixture.Binding.MeshesVisible && !fixture.Binding.HeadDisabled, "An unsafe-state transition was not restored.");
    }

    private static void OwnershipChangeRestoresBeforeReapply()
    {
        var first = new Fixture();
        var second = new Fixture();
        first.Controller = new OnFootBodyViewController(
            () => first.CurrentBinding,
            _ => { });
        first.Controller.Tick(enabled: true);
        first.CurrentBinding = second.Binding.Create("new-player");
        first.Controller.Tick(enabled: true);
        Require(!first.Binding.MeshesVisible && !first.Binding.HeadDisabled, "Previous owner was not restored.");
        Require(second.Binding.MeshesVisible && second.Binding.HeadDisabled, "New eligible owner was not initialized.");
    }

    private static void FailureRollsBackAndStops()
    {
        var fixture = new Fixture();
        fixture.Binding.ThrowOnHeadEnable = true;
        fixture.Controller.Tick(enabled: true);
        Require(fixture.Controller.HasFailed, "Setter failure did not fail closed.");
        Require(!fixture.Binding.MeshesVisible && !fixture.Binding.HeadDisabled, "Setter failure did not roll back.");
    }

    private static void VehicleEntryHandoffRestores()
    {
        var fixture = new Fixture();
        fixture.CurrentBinding = fixture.Binding.Create("player", playerKey: 123);
        fixture.Controller = new OnFootBodyViewController(() => fixture.CurrentBinding, _ => { });
        fixture.Controller.Tick(enabled: true);
        fixture.Controller.BeforeVehicleEntry(123);
        Require(!fixture.Binding.MeshesVisible && !fixture.Binding.HeadDisabled,
            "Vehicle entry did not restore the on-foot state before handoff.");
    }

    private static void MissedVehicleHandoffYieldsWithoutWrites()
    {
        var fixture = new Fixture();
        fixture.CurrentBinding = fixture.Binding.Create("player", playerKey: 123);
        fixture.Controller.Tick(enabled: true);
        fixture.Binding.Eligible = false;
        fixture.Binding.VehicleStateActive = true;
        fixture.CurrentBinding = fixture.Binding.Create("player", playerKey: 123);
        int meshWrites = fixture.Binding.MeshWrites;
        int headWrites = fixture.Binding.HeadWrites;
        fixture.Controller.Tick(enabled: true);
        Require(fixture.Controller.HasFailed, "A missed vehicle handoff did not fail closed.");
        Require(fixture.Binding.MeshesVisible && fixture.Binding.HeadDisabled,
            "The fallback vehicle transition unexpectedly overrode vehicle-owned state.");
        Require(fixture.Binding.MeshWrites == meshWrites && fixture.Binding.HeadWrites == headWrites,
            "The fallback vehicle transition attempted further writes.");
    }

    private static void MissedVehicleHandoffWithChangedOwnerYieldsWithoutWrites()
    {
        var originalOwner = (Player: 123, Avatar: 10, Effects: 20, Camera: 30);
        foreach (var changedOwner in new[]
                 {
                     (Player: 123, Avatar: 10, Effects: 20, Camera: 31),
                     (Player: 123, Avatar: 11, Effects: 20, Camera: 30),
                     (Player: 123, Avatar: 10, Effects: 21, Camera: 30)
                 })
        {
            var fixture = new Fixture();
            fixture.CurrentBinding = fixture.Binding.Create(originalOwner, playerKey: 123);
            fixture.Controller.Tick(enabled: true);
            fixture.Binding.Eligible = false;
            fixture.Binding.VehicleStateActive = true;
            fixture.CurrentBinding = fixture.Binding.Create(changedOwner, playerKey: 123);
            int meshWrites = fixture.Binding.MeshWrites;
            int headWrites = fixture.Binding.HeadWrites;

            fixture.Controller.Tick(enabled: true);
            Require(fixture.Controller.HasFailed, "A missed handoff with a changed owner did not fail closed.");
            fixture.Controller.Tick(enabled: false);
            fixture.Controller.Reset();

            Require(!fixture.Controller.HasFailed, "Disabling should clear the failure after relinquishing.");
            Require(fixture.Binding.MeshesVisible && fixture.Binding.HeadDisabled,
                $"An owner transition to {changedOwner} overwrote potentially vehicle-owned visibility.");
            Require(fixture.Binding.MeshWrites == meshWrites && fixture.Binding.HeadWrites == headWrites,
                $"An owner transition to {changedOwner} attempted writes after the missed handoff.");
        }
    }

    private static void VehicleStateOfReplacementPlayerRestoresOldOwner()
    {
        var fixture = new Fixture();
        var replacement = new FakeBinding { Eligible = false, VehicleStateActive = true };
        fixture.CurrentBinding = fixture.Binding.Create("old-owner", playerKey: 123);
        fixture.Controller.Tick(enabled: true);
        fixture.CurrentBinding = replacement.Create("replacement-owner", playerKey: 456);

        fixture.Controller.Tick(enabled: true);

        Require(!fixture.Binding.MeshesVisible && !fixture.Binding.HeadDisabled,
            "A different player's vehicle state prevented restoration of the previous owner.");
        Require(!fixture.Controller.HasFailed && replacement.MeshWrites == 0 && replacement.HeadWrites == 0,
            "A replacement player in a vehicle should not be modified or fail the controller.");
    }

    private static void SamePlayerOwnerChangeWithoutVehicleRestores()
    {
        var fixture = new Fixture();
        fixture.CurrentBinding = fixture.Binding.Create("old-camera", playerKey: 123);
        fixture.Controller.Tick(enabled: true);
        fixture.Binding.Eligible = false;
        fixture.CurrentBinding = fixture.Binding.Create("new-camera", playerKey: 123);

        fixture.Controller.Tick(enabled: true);

        Require(!fixture.Binding.MeshesVisible && !fixture.Binding.HeadDisabled,
            "A same-player owner change without vehicle state did not restore visibility.");
        Require(!fixture.Controller.HasFailed, "A normal owner change should not fail the controller.");
    }

    private static void ExternalLayerChangeIsNotOverwritten()
    {
        var fixture = new Fixture();
        fixture.Controller.Tick(enabled: true);
        fixture.Binding.LayerMarker++;
        fixture.Controller.Tick(enabled: false);
        Require(fixture.Binding.MeshesVisible, "A changed avatar layer set was overwritten.");
        Require(!fixture.Binding.HeadDisabled, "The independently owned head state was not restored.");
    }

    private static void FacialRendererStateRestores()
    {
        bool meshVisible = false;
        bool headDisabled = false;
        bool faceShadowOnly = false;
        object? facialState = null;
        int restoreAttempts = 0;
        var binding = new OnFootBodyViewBinding(
            "player",
            123,
            eligible: true,
            canAcquire: true,
            vehicleStateActive: false,
            () => meshVisible,
            value => meshVisible = value,
            () => headDisabled,
            value => headDisabled = value,
            () => new object(),
            _ => true,
            () =>
            {
                faceShadowOnly = true;
                return facialState = new object();
            },
            state =>
            {
                if (ReferenceEquals(state, facialState))
                {
                    restoreAttempts++;
                    if (restoreAttempts < 3)
                        throw new InvalidOperationException("stubbed renderer restore failure");
                    faceShadowOnly = false;
                }
            });
        var controller = new OnFootBodyViewController(() => binding, _ => { });

        controller.Tick(enabled: true);
        Require(faceShadowOnly, "Eligible first-person view did not apply facial renderer filtering.");
        controller.Tick(enabled: false);
        Require(faceShadowOnly, "A failed facial renderer restore must retain ownership for retry.");
        controller.Tick(enabled: true);
        Require(faceShadowOnly, "A second failed facial renderer restore must retain ownership for retry.");
        controller.Tick(enabled: true);
        Require(!faceShadowOnly && facialState != null,
            "Facial renderer state was not restored after retrying the failed restore.");
    }

    private static void SceneResetRestores()
    {
        var fixture = new Fixture();
        fixture.Controller.Tick(enabled: true);
        fixture.Controller.Reset();
        Require(!fixture.Binding.MeshesVisible && !fixture.Binding.HeadDisabled, "Scene reset did not restore applied state.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private sealed class Fixture
    {
        internal readonly FakeBinding Binding = new();
        internal OnFootBodyViewBinding CurrentBinding;
        internal OnFootBodyViewController Controller;

        internal Fixture()
        {
            CurrentBinding = Binding.Create("player");
            Controller = new OnFootBodyViewController(() => CurrentBinding, _ => { });
        }
    }

    private sealed class FakeBinding
    {
        internal bool Eligible = true;
        internal bool MeshesVisible;
        internal bool HeadDisabled;
        internal bool ThrowOnHeadEnable;
        internal bool VehicleStateActive;
        internal int LayerMarker;
        internal int MeshWrites;
        internal int HeadWrites;

        internal OnFootBodyViewBinding Create(object ownerKey, int? playerKey = null) => new(
            ownerKey,
            playerKey ?? ownerKey.GetHashCode(),
            Eligible,
            !MeshesVisible && !HeadDisabled,
            VehicleStateActive,
            () => MeshesVisible,
            visible =>
            {
                MeshWrites++;
                MeshesVisible = visible;
            },
            () => HeadDisabled,
            disabled =>
            {
                HeadWrites++;
                if (disabled && ThrowOnHeadEnable)
                    throw new InvalidOperationException("stubbed head setter failure");
                HeadDisabled = disabled;
            },
            () => LayerMarker,
            marker => marker is int expected && expected == LayerMarker);
    }
}
