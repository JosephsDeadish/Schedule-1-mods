namespace CompatibilityHelper;

internal sealed class ControllerActionRuntime
{
    private readonly ControllerActionRegistry registry;
    private readonly ControllerInputContextRouter contexts;

    internal ControllerActionRuntime(
        ControllerActionRegistry? registry = null,
        ControllerInputContextRouter? contexts = null)
    {
        this.registry = registry ?? ControllerActionRegistry.Shared;
        this.contexts = contexts ?? ControllerInputContextRouter.Shared;
    }

    internal void Tick(bool allowDispatch = true)
    {
        registry.SetActiveContext(allowDispatch ? contexts.ActiveContext : null);
        registry.Tick();
    }
}
