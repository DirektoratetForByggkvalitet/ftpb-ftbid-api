using Ftpb.Ftbid.Domain.Errors.Exceptions;
using Ftpb.Ftbid.Domain.Referansedata;
using Ftpb.Ftbid.Infrastructure.Persistence;
using Ftpb.Ftbid.Infrastructure.Referansedata;
using Ftpb.Ftbid.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Ftpb.Ftbid.Tests.Integration;

[Collection("Postgres")]
public sealed class ReferansedataImportTests(PostgresApiFixture fixture)
{
    private FtbidDbContext Database() => new(new DbContextOptionsBuilder<FtbidDbContext>()
        .UseNpgsql(fixture.ConnectionString).Options);

    [Theory]
    [InlineData(null, typeof(ImportFileMissingOrEmptyException))]
    [InlineData("", typeof(ImportFileMissingOrEmptyException))]
    [InlineData("{", typeof(DeserializationFailedException))]
    [InlineData("""{"Kommuner":null}""", typeof(UgyldigeReferansedataException))]
    [InlineData("""{"Kommuner":[{"Kommunenummer":"123"}]}""", typeof(UgyldigKommunenummerException))]
    [InlineData("""{"Kommuner":[{"Kommunenummer":"12A4"}]}""", typeof(UgyldigKommunenummerException))]
    [InlineData("""{"Kommuner":[{"Kommunenummer":"1234","GyldigFra":"2026-02-01","GyldigTil":"2026-01-01"}]}""",
        typeof(GyldigFraEtterGyldigTilException))]
    [InlineData("""{"Skjemaer":[{"Arkivreferanse":" "}]}""", typeof(UgyldigeSkjemametadataException))]
    [InlineData("""{"Skjemaer":[{"Arkivreferanse":"A","Tiltakstyper":[" "]}]}""", typeof(UgyldigeSkjemametadataException))]
    public async Task AvviserUgyldigFil(string? innhold, Type feil)
    {
        var fil = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        await using var database = Database();
        try
        {
            if (innhold != null) await File.WriteAllTextAsync(fil, innhold);
            await Assert.ThrowsAsync(feil, () => new ReferansedataImportService(database).ImportAsync(fil));
        }
        finally { File.Delete(fil); }
    }

    [Fact]
    public async Task SisteVerdiForSammeReferanseLagresBareEnGang()
    {
        var id = Guid.NewGuid().ToString("N");
        await using var database = Database();
        await ImportAsync(database, new() { Arkivreferanse = id, Skjematype = "A" },
            new() { Arkivreferanse = id, Skjematype = "B" });
        Assert.Equal("B", (await database.Skjemametadata.AsNoTracking().SingleAsync(s => s.Arkivreferanse == id)).Skjematype);
    }

    [Fact]
    public async Task UgyldigSisteSkjemaHindrerBaadeOppdateringOgInnsetting()
    {
        var id = Guid.NewGuid().ToString("N");
        await using var database = Database();
        await ImportAsync(database, new Skjemametadata { Arkivreferanse = id, Skjematype = "Original" });
        await Assert.ThrowsAsync<UgyldigeSkjemametadataException>(() => ImportAsync(database,
            new() { Arkivreferanse = id, Skjematype = "Endret" }, new() { Arkivreferanse = id + "ny" }, new()));
        await using var kontroll = Database();
        var rad = await kontroll.Skjemametadata.SingleAsync(s => s.Arkivreferanse.StartsWith(id));
        Assert.Equal("Original", rad.Skjematype);
    }

    private static async Task ImportAsync(FtbidDbContext database, params Skjemametadata[] skjemaer)
    {
        var fil = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(fil, System.Text.Json.JsonSerializer.Serialize(new { Skjemaer = skjemaer }));
            await new ReferansedataImportService(database).ImportAsync(fil);
        }
        finally { File.Delete(fil); }
    }
}
