using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace LigaCup.Domain.Entities;

public sealed class OrganizationVenue
{
    public int Id { get; set; }
    public int OrganizationId { get; set; }
    public bool Archived { get; set; }
    public int Version { get; set; }
    public List<VenueVersion> Versions { get; set; } = [];
}

public sealed class VenueVersion
{
    public int Id { get; set; }
    public int VenueId { get; set; }
    public OrganizationVenue Venue { get; set; } = null!;
    public int Version { get; set; }
    public string Content { get; set; } = "";
    public VenueDetails Read() => JsonSerializer.Deserialize<VenueDetails>(Content)!;
}

public record VenuePitch(string Identifier, string Name, string? Description, string? Format, bool Active,
    PlayingEnvironment Environment = PlayingEnvironment.Unspecified, PlayingSurface Surface = PlayingSurface.Unspecified);
public record VenueDetails(string? Name, string? Street, string? PostalCode, string? City, string? Country,
    decimal? Latitude, decimal? Longitude, string? PlaceId, string? Directions, string? Parking,
    string? ParkingMap, string? Practical, VenuePitch[] Pitches, PlayingEnvironment Environment = PlayingEnvironment.Unspecified)
{
    public string Label() => string.IsNullOrWhiteSpace(Name) ? Address() : Name.Trim();
    public string Address() => string.Join(", ", new[] { Street, string.Join(" ", new[] { PostalCode, City }
        .Where(s => !string.IsNullOrWhiteSpace(s))), Country }.Where(s => !string.IsNullOrWhiteSpace(s)));
    public string DirectionsLink()
    {
        if (!string.IsNullOrWhiteSpace(Directions)) return Directions;
        var destination = Latitude.HasValue && Longitude.HasValue
            ? FormattableString.Invariant($"{Latitude},{Longitude}") : string.IsNullOrWhiteSpace(Name) ? Address() : $"{Name}, {Address()}";
        return "https://www.google.com/maps/dir/?api=1&destination=" + Uri.EscapeDataString(destination)
            + (Latitude.HasValue || string.IsNullOrWhiteSpace(PlaceId) ? "" : "&destination_place_id=" + Uri.EscapeDataString(PlaceId));
    }
}
