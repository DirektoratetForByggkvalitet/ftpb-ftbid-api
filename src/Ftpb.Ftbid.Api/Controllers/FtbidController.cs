using Ftpb.Ftbid.Api.Authentication;
using Ftpb.Ftbid.Application.Contracts;
using Ftpb.Ftbid.Application.Services;
using Ftpb.Ftbid.Domain.Referansedata;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Ftpb.Ftbid.Api.Controllers;

/// <summary>Tilbyr ftbid-endepunktene fra adapteren på /api/ftbid.</summary>
[ApiController]
[Route("api/ftbid")]
public sealed class FtbidController(IFtbidOpprettingService oppretting, IFtbidOppslagService oppslag,
    IFtbidTilknytningService tilknytning, IAuthorizationService authorization) : ControllerBase
{
    /// <summary>Oppretter en ftbid etter kontroll av dubletter.</summary>
    [HttpPost]
    [Authorize(Policy = MaskinportenAuthentication.Endre)]
    [EnableRateLimiting("oppretting")]
    [EndpointSummary("Opprett en ftbid")]
    [EndpointDescription("Returnerer en 18-sifret identifikator. Send Prosjektnavn, Prosjektnr, System, Tiltakstyper og Eiendom med minst én matrikkelenhet. Samme prosjektnavn, prosjektnummer, tiltakstyper og en felles matrikkelenhet (kommune, gård, bruk) gir 409 med ProblemDetails og eksisterende ftbid.")]
    [ProducesResponseType<string>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<ActionResult<string>> CreateAsync([FromBody] OpprettFtbid request, CancellationToken cancellationToken) =>
        new JsonResult(await oppretting.CreateAsync(request, cancellationToken)) { StatusCode = StatusCodes.Status200OK };

    /// <summary>Knytter en liste av referanser til en ftbid.</summary>
    [HttpPost("{ftbid}/tilknytninger")]
    [Authorize(Policy = MaskinportenAuthentication.Endre)]
    [EndpointSummary("Knytt skjema, rapport eller annen referanse til ftbid")]
    [EndpointDescription("Send en ikke-tom liste Tilknytninger med ReferanseId (en gyldig URN på maksimalt 80 tegn), Typebeskrivelse og Tiltakstyper. Listen lagres atomisk. Referanser i urn:dibk:bygg:baerekraft: krever eget rapportendrescope i tillegg til vanlig endrescope og kan knyttes til flere ftbid-er. Øvrige referanser flyttes ved tilknytning til en annen ftbid. En ukjent ftbid gir 400/V0054.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> TilknyttAsync([FromRoute] string ftbid,
        [FromBody] TilknyttFtbidRequest request, CancellationToken cancellationToken)
    {
        if (request.Tilknytninger?.Any(t => Rapportreferanse.ErReservert(t?.ReferanseId)) == true &&
            !(await authorization.AuthorizeAsync(User, MaskinportenAuthentication.EndreRapport)).Succeeded)
            return Problem(statusCode: StatusCodes.Status403Forbidden, detail: "Rapporttilknytninger krever rapportendrescope.");

        await tilknytning.TilknyttAsync(new TilknyttFtbid
        {
            Ftbid = ftbid,
            Tilknytninger = request.Tilknytninger
        }, cancellationToken);
        return NoContent();
    }

    /// <summary>Fjerner en rapportreferanse fra én ftbid.</summary>
    [HttpDelete("{ftbid}/tilknytninger")]
    [Authorize(Policy = MaskinportenAuthentication.Endre)]
    [EndpointSummary("Fjern tilknytningen til en bærekraftsrapport")]
    [EndpointDescription("Angi ReferanseId som queryparameter. Krever rapportendrescope i tillegg til vanlig endrescope. Returnerer 204 også når rapporten allerede er frakoblet fra denne ftbid-en. En ukjent ftbid gir 400/V0054.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> FjernRapporttilknytningAsync([FromRoute] string ftbid,
        [FromQuery] string? referanseId, CancellationToken cancellationToken)
    {
        if (!(await authorization.AuthorizeAsync(User, MaskinportenAuthentication.EndreRapport)).Succeeded)
            return Problem(statusCode: StatusCodes.Status403Forbidden, detail: "Rapporttilknytninger krever rapportendrescope.");

        await tilknytning.FjernRapporttilknytningAsync(ftbid, referanseId, cancellationToken);
        return NoContent();
    }

    /// <summary>Lister alle ftbid-er med paginering, eller søker med angitte filtre.</summary>
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [HttpGet]
    [Authorize(Policy = MaskinportenAuthentication.Les)]
    [EndpointSummary("List eller søk etter ftbid og metadata")]
    [EndpointDescription("Uten søkefiltre returneres en paginert liste med inntil 50 resultater, Side, Sidestorrelse og HarNesteSide. Side starter på 1 og er valgfri. Med søkefiltre returneres en vanlig resultatliste som tidligere; side brukes ikke. Flere matrikkelfiltre må treffe samme matrikkelenhet. Søk uten treff gir 404. En listeside uten treff gir 200 med tom Resultater.")]
    [ProducesResponseType<object>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> SearchAsync([FromQuery] Pagination pagination, CancellationToken cancellationToken,
        [FromQuery] string? kommunenummer = null, [FromQuery] int? gaardsnummer = null,
        [FromQuery] int? bruksnummer = null, [FromQuery] string? prosjektnavn = null, [FromQuery] string? adresse = null,
        [FromQuery] string? ftid = null,
        [FromQuery] string? tiltaksnavn = null, [FromQuery] string? tiltakstype = null,
        [FromQuery] string? eksternprosjektreferanse = null, [FromQuery] string? kommunaltsaksnummer = null,
        [FromQuery] string? ansvarligsokerorganisasjonsnummer = null, [FromQuery] string? bygningsnummer = null,
        [FromQuery] string? bolignummer = null, [FromQuery] int? festenummer = null,
        [FromQuery] int? seksjonsnummer = null)
    {
        var filter = new FtbidSok(kommunenummer, gaardsnummer, bruksnummer, prosjektnavn, adresse,
            ftid, tiltaksnavn, tiltakstype, eksternprosjektreferanse, kommunaltsaksnummer,
            ansvarligsokerorganisasjonsnummer, bygningsnummer, bolignummer, festenummer, seksjonsnummer);
        if (!filter.HasFilters())
            return Ok(await oppslag.ListAsync(pagination, cancellationToken));
        return Ok(await oppslag.SearchAsync(filter, cancellationToken));
    }

    /// <summary>Henter prosjekt og metadata med full ftbid eller de siste åtte sifrene.</summary>
    [HttpGet("{ftbid}")]
    [Authorize(Policy = MaskinportenAuthentication.Les)]
    [EndpointSummary("Hent metadata for en ftbid")]
    [EndpointDescription("Bruk hele ftbid-en eller de siste åtte sifrene. En ukjent ftbid med gyldig format gir 200 med tom liste. Ugyldig format gir 400.")]
    [ProducesResponseType<List<FtbidResult>>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<FtbidResult>>> GetAsync(string ftbid, CancellationToken cancellationToken) =>
        Ok(await oppslag.GetAsync(ftbid, cancellationToken));
}
