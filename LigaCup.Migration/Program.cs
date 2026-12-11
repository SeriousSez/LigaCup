using System.Text.Json;
using System.Text.Json.Serialization;

namespace LigaCup.Migration;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
        try
        {
            var options = ImportOptions.Parse(args);
            var result = await TournamentImport.RunAsync(options, Environment.GetEnvironmentVariable("LIGACUP_IMPORT_MYSQL"));
            Console.WriteLine(JsonSerializer.Serialize(result, json));
            return result.ExitCode;
        }
        catch (ArgumentException)
        {
            Console.Error.WriteLine("Usage: LigaCup.Migration dry-run|import|verify --source FILE --database NAME --media-source DIRECTORY --media-target DIRECTORY [--old-base-url URL [--new-base-url URL]]. Set LIGACUP_IMPORT_MYSQL separately.");
            return 2;
        }
    }
}
