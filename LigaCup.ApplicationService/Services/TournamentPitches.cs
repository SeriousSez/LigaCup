using LigaCup.Domain.Entities;

namespace LigaCup.ApplicationService.Services;

// Use the pinned version only. Numbers index the full selection across all categories.
public sealed class TournamentPitches
{
    public string[] Labels { get; }
    public int[] Suitable { get; }
    public bool RequiresSelection { get; }
    public PlayingConditions[] Conditions { get; }
    public VenuePitch?[] Facilities { get; }

    public TournamentPitches(CommercialListing? plan, int competitionId)
    {
        Labels = TournamentService.SelectedPitches(plan);
        var venue = plan?.VenueVersion?.Read();
        Conditions = plan == null ? [] : plan.Offerings.Where(o => o.CompetitionId == competitionId)
            .Select(o => PlayingConditions.Resolve(plan, o)).DefaultIfEmpty(PlayingConditions.Resolve(plan, null)).Distinct().ToArray();
        var strict = Conditions.Any(c => c.RequiresPitch);
        RequiresSelection = strict || Labels.Length > 0 || venue?.Pitches.Length > 0;
        var byId = venue?.Pitches.ToDictionary(p => p.Identifier);
        Facilities = Labels.Select(id => byId?.GetValueOrDefault(id)).ToArray();
        Suitable = Enumerable.Range(1, Labels.Length).Where(number =>
        {
            if (venue == null) return !strict; // Legacy labels without a venue snapshot.
            return Facilities[number - 1] is { Active: true } pitch && Conditions.All(c => c.Accepts(pitch));
        }).ToArray();
    }

    public void RequireAvailable()
    {
        if (RequiresSelection && Suitable.Length == 0)
            throw new RequestValidationException("facilities",
                "Select an active pitch or hall with a verified environment and surface matching the category, or change its requirements.");
    }

    public bool Accepts(string? label, int? number) => !RequiresSelection ? label == null : number.HasValue &&
        Suitable.Contains(number.Value) && Labels[number.Value - 1] == label;

    public void Validate(string? label, int? number)
    {
        RequireAvailable();
        if (!Accepts(label, number))
            throw new RequestValidationException("facility",
                "Choose a selected pitch or hall that meets the category's environment and surface requirements.");
    }
}
