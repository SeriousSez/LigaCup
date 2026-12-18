namespace LigaCup.API;

internal static class ReadinessHeaders
{
    // Per-worker nonce for staging continuity checks. Do not expose a PID,
    // machine name, start time or the platform rate-limiter partition.
    private static readonly string Worker = Guid.NewGuid().ToString("N");

    public static void Set(HttpResponse response, string contract)
    {
        response.Headers["X-LigaCup-Contract"] = contract;
        if (response.HttpContext.RequestServices.GetRequiredService<IHostEnvironment>().IsStaging())
            response.Headers["X-LigaCup-Worker"] = Worker;
    }
}
