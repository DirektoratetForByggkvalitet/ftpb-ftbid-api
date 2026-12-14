using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ftpb.Ftbid.Application.Contracts;
using Ftpb.Ftbid.Tests.Fixtures;
using Xunit;

namespace Ftpb.Ftbid.Tests.Integration;

[Collection("Postgres")]
public sealed class OpenApiResponseTests(PostgresApiFixture fixture)
{
    [Fact]
    public async Task FtbidOperasjoneneDeklarererStatusOgMedietypeForSvarene()
    {
        using var client = fixture.CreateClient();
        using var spec = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json"));
        var paths = spec.RootElement.GetProperty("paths");
        const string basePath = "/api/ftbid";
        const string prosjektPath = basePath + "/{ftbid}";
        const string tilknytningerPath = prosjektPath + "/tilknytninger";
        const string eiendomPath = prosjektPath + "/eiendom";
        const string eiendomIdPath = eiendomPath + "/{eiendomId}";
        const string eiendomListePath = basePath + "/eiendom";

        var prosjekt = new OpprettFtbid
        {
            Prosjektnavn = Guid.NewGuid().ToString("N"),
            System = "Testsystem",
            Prosjektnr = "P-1",
            Tiltakstyper = ["Tilbygg"],
            Eiendom = [new() { Eiendomsidentifikasjon = new("0301", 10, 1) }]
        };
        using var opprettet = await client.PostAsJsonAsync(basePath, prosjekt);
        Check(HttpMethod.Post, basePath, opprettet, HttpStatusCode.OK);
        var ftbid = await opprettet.Content.ReadFromJsonAsync<string>();
        var prosjektUrl = $"{basePath}/{ftbid}";

        await Send(HttpMethod.Post, basePath, basePath, HttpStatusCode.BadRequest, new { });
        await Send(HttpMethod.Post, basePath, basePath, HttpStatusCode.Conflict, prosjekt);

        await Send(HttpMethod.Get, basePath, basePath, HttpStatusCode.OK);
        await Send(HttpMethod.Get, basePath, basePath + "?prosjektnavn=" + prosjekt.Prosjektnavn, HttpStatusCode.OK);
        await Send(HttpMethod.Get, basePath, basePath + "?Side=0", HttpStatusCode.BadRequest);
        await Send(HttpMethod.Get, basePath, basePath + "?prosjektnavn=" + Guid.NewGuid().ToString("N"), HttpStatusCode.NotFound);

        using var oppslag = await client.GetAsync(prosjektUrl);
        Check(HttpMethod.Get, prosjektPath, oppslag, HttpStatusCode.OK);
        var resultat = Assert.Single((await oppslag.Content.ReadFromJsonAsync<List<FtbidResult>>())!);
        var eiendomId = Assert.Single(resultat.Eiendom).Id;
        await Send(HttpMethod.Get, prosjektPath, basePath + "/ugyldig", HttpStatusCode.BadRequest);

        var tilknytning = new
        {
            Tilknytninger = new[] { new { ReferanseId = "urn:dibk:bygg:" + Guid.NewGuid().ToString("N") } }
        };
        var tilknytningerUrl = prosjektUrl + "/tilknytninger";
        await Send(HttpMethod.Post, tilknytningerPath, tilknytningerUrl, HttpStatusCode.NoContent, tilknytning);
        await Send(HttpMethod.Post, tilknytningerPath, tilknytningerUrl, HttpStatusCode.NoContent, tilknytning);
        await Send(HttpMethod.Post, tilknytningerPath, tilknytningerUrl, HttpStatusCode.BadRequest,
            new { Tilknytninger = new[] { new { ReferanseId = "ugyldig" } } });

        await Send(HttpMethod.Get, eiendomListePath, eiendomListePath, HttpStatusCode.OK);
        await Send(HttpMethod.Get, eiendomListePath, eiendomListePath + "?Side=0", HttpStatusCode.BadRequest);

        var eiendomUrl = prosjektUrl + "/eiendom";
        var eiendomIdUrl = $"{eiendomUrl}/{eiendomId}";
        var eiendom = new Eiendomsdata { Eiendomsidentifikasjon = new("0301", 12, 1) };
        await Send(HttpMethod.Post, eiendomPath, eiendomUrl, HttpStatusCode.NoContent, eiendom);
        await Send(HttpMethod.Post, eiendomPath, eiendomUrl, HttpStatusCode.BadRequest, new { });
        await Send(HttpMethod.Put, eiendomIdPath, eiendomIdUrl, HttpStatusCode.NoContent, prosjekt.Eiendom[0]);
        await Send(HttpMethod.Put, eiendomIdPath, eiendomUrl + "/0", HttpStatusCode.BadRequest, eiendom);
        await Send(HttpMethod.Delete, eiendomIdPath, eiendomIdUrl, HttpStatusCode.NoContent);
        await Send(HttpMethod.Delete, eiendomIdPath, eiendomUrl + "/0", HttpStatusCode.BadRequest);

        async Task Send(HttpMethod method, string path, string url, HttpStatusCode expectedStatus, object? body = null)
        {
            using var request = new HttpRequestMessage(method, url);
            if (body is not null)
                request.Content = JsonContent.Create(body);
            using var response = await client.SendAsync(request);
            Check(method, path, response, expectedStatus);
        }

        void Check(HttpMethod method, string path, HttpResponseMessage response, HttpStatusCode expectedStatus)
        {
            var status = ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
            var description = $"{method} {response.RequestMessage?.RequestUri?.PathAndQuery}";
            Assert.True(response.StatusCode == expectedStatus, $"{description} svarte {status}, forventet {(int)expectedStatus}.");
            Assert.True(paths.TryGetProperty(path, out var pathItem), $"{path} mangler i OpenAPI.");
            Assert.True(pathItem.TryGetProperty(method.Method.ToLowerInvariant(), out var operation),
                $"{method} {path} mangler i OpenAPI.");
            Assert.True(operation.GetProperty("responses").TryGetProperty(status, out var declared),
                $"{description} svarte {status}, som mangler i OpenAPI for {method} {path}.");
            var mediaType = response.Content.Headers.ContentType?.MediaType;
            if (mediaType is null)
                Assert.False(declared.TryGetProperty("content", out _), $"{description} svarte {status} uten medietype.");
            else
                Assert.True(declared.TryGetProperty("content", out var content) && content.TryGetProperty(mediaType, out _),
                    $"{description} svarte {status} med {mediaType}, som mangler i OpenAPI.");
        }
    }
}
