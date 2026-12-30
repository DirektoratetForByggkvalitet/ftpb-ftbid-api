using System.Text.RegularExpressions;

namespace Ftpb.Ftbid.Domain.Referansedata;

/// <summary>Identifiserer referanser i bærekraftsregisterets reserverte del av DiBKs URN-struktur.</summary>
public static partial class Rapportreferanse
{
    public const string Prefiks = "urn:dibk:bygg:baerekraft:";

    public static bool ErReservert(string? referanse) =>
        referanse?.Trim().StartsWith(Prefiks, StringComparison.OrdinalIgnoreCase) == true;

    public static string? HentType(string referanse)
    {
        var treff = Format().Match(referanse);
        return treff.Success ? treff.Groups[1].Value : null;
    }

    [GeneratedRegex("\\A" + Prefiks + "([a-z0-9]+(?:-[a-z0-9]+)*):[A-Za-z0-9._~-]+\\z", RegexOptions.CultureInvariant)]
    private static partial Regex Format();
}
