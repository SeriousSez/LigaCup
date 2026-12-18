namespace LigaCup.API;

internal static class ReadinessHeaders
{
    public static void Set(HttpResponse response, string contract)
    {
        response.Headers["X-LigaCup-Contract"] = contract;
    }
}
