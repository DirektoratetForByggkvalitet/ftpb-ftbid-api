using Ftpb.Ftbid.Domain.Referansedata;

namespace Ftpb.Ftbid.Application.Contracts;

/// <summary>Metadata for en tilknyttet referanse.</summary>
public sealed record Tilknytning(
    string ReferanseId,
    string? Typebeskrivelse,
    List<string> Tiltakstyper)
{
    public DateTimeOffset? Opprettet { get; init; }

    /// <summary>Stabil typekode for en bærekraftsrapport, utledet fra referansen.</summary>
    public string? Rapporttype => Rapportreferanse.HentType(ReferanseId);
}
