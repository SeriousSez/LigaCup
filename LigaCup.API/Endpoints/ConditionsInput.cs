using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;

namespace LigaCup.API.Endpoints;

public record ConditionsInput(PlayingEnvironment? Environment, PlayingSurface[]? Surfaces, bool RequireSurface)
{
    public static ConditionsInput From(PlayingEnvironment? environment, PlayingSurface? surfaces, bool required) =>
        new(environment, surfaces == null ? null : Enum.GetValues<PlayingSurface>()
            .Where(s => (surfaces.Value & s) != 0).ToArray(), required);

    public static ConditionsInput Effective(CommercialListing listing, ParticipationOffering category)
    {
        var c = PlayingConditions.Resolve(listing, category);
        return From(c.Environment, c.Surfaces, c.RequireSurface);
    }

    public PlayingSurface? Validate()
    {
        RequestValidation.Require(Environment == null || Enum.IsDefined(Environment.Value), "environment", "invalid");
        RequestValidation.Require(!RequireSurface || Surfaces is { Length: > 0 }, "surfaces", "required");
        if (Surfaces == null) return null;
        RequestValidation.Require(Surfaces.All(s => Enum.IsDefined(s) && s != PlayingSurface.Unspecified)
            && Surfaces.Distinct().Count() == Surfaces.Length, "surfaces", "invalid");
        return Surfaces.Aggregate(PlayingSurface.Unspecified, (mask, surface) => mask | surface);
    }
}
