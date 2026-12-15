namespace LigaCup.Domain.Entities;

public enum PlayingEnvironment { Unspecified, Indoor, Outdoor, Mixed }

// Each pitch has exactly one value. A tournament or category can accept several.
[Flags]
public enum PlayingSurface { Unspecified = 0, NaturalGrass = 1, ArtificialGrass = 2, SportsFloor = 4, Other = 8 }

public readonly record struct PlayingConditions(PlayingEnvironment Environment, PlayingSurface Surfaces, bool RequireSurface)
{
    public static PlayingConditions Resolve(CommercialListing listing, ParticipationOffering? category) =>
        new(category?.Environment ?? listing.Environment,
            category?.Surfaces ?? listing.Surfaces,
            category?.Surfaces == null ? listing.RequireSurface : category.RequireSurface);

    public bool RequiresPitch => Environment is PlayingEnvironment.Indoor or PlayingEnvironment.Outdoor || RequireSurface;

    public bool Accepts(VenuePitch pitch) => pitch.Active
        && (Environment is PlayingEnvironment.Unspecified or PlayingEnvironment.Mixed || Environment == pitch.Environment)
        && (!RequireSurface || (Surfaces & pitch.Surface) != 0);

    public static PlayingEnvironment Summary(IEnumerable<PlayingEnvironment> environments)
    {
        var values = environments.ToHashSet();
        if (values.Contains(PlayingEnvironment.Mixed)
            || values.Contains(PlayingEnvironment.Indoor) && values.Contains(PlayingEnvironment.Outdoor))
            return PlayingEnvironment.Mixed;
        return values.Count == 1 ? values.Single() : PlayingEnvironment.Unspecified;
    }
}
