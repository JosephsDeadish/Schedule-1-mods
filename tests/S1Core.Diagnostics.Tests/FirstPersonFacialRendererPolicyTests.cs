using CompatibilityHelper;

internal static class FirstPersonFacialRendererPolicyTests
{
    internal static void Run()
    {
        Check(FirstPersonFacialRendererPolicy.IsFacialRenderer(
            0.1, 0, 0, 0.1, 0.1, 0.1, 0, 0, 0),
            "A small renderer near the head should be treated as facial geometry.");
        Check(FirstPersonFacialRendererPolicy.IsFacialRenderer(
            FirstPersonFacialRendererPolicy.MaximumHeadDistance, 0, 0, 0, 0, 0, 0, 0, 0),
            "The head-distance boundary should be inclusive.");
        Check(!FirstPersonFacialRendererPolicy.IsFacialRenderer(
            FirstPersonFacialRendererPolicy.MaximumHeadDistance + 0.001, 0, 0, 0, 0, 0, 0, 0, 0),
            "Renderers outside the head-distance boundary must remain visible.");
        Check(FirstPersonFacialRendererPolicy.IsFacialRenderer(
            0, 0, 0, FirstPersonFacialRendererPolicy.MaximumBoundsExtent, 0, 0, 0, 0, 0),
            "The renderer-size boundary should be inclusive.");
        Check(!FirstPersonFacialRendererPolicy.IsFacialRenderer(
            0, 0, 0, FirstPersonFacialRendererPolicy.MaximumBoundsExtent + 0.001, 0, 0, 0, 0, 0),
            "Large head-adjacent renderers must remain visible.");
        Check(!FirstPersonFacialRendererPolicy.IsFacialRenderer(
            double.NaN, 0, 0, 0, 0, 0, 0, 0, 0),
            "Non-finite renderer bounds must fail closed.");
        Console.WriteLine("First-person facial renderer policy checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
