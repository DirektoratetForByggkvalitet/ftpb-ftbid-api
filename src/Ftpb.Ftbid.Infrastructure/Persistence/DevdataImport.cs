using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ftpb.Ftbid.Domain.Prosjekter;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Ftpb.Ftbid.Infrastructure.Persistence;

/// <summary>Engangsinnlasting av snapshot og MAKS-metadata i dev og test.</summary>
public static class DevdataImport
{
    // Fast nøkkel: et nytt snapshot skal heller ikke importeres over eksisterende data.
    private const string ImportId = "lokal-database-v1";

    /// <summary>Returnerer true ved import, false når importen allerede er utført.</summary>
    public static Task<bool> ImportAsync(FtbidDbContext database, string filePath) =>
        KjorEnGangAsync(database, ImportId, transaction => ImporterFilAsync(database, transaction, filePath, krevTommeTabeller: true));

    /// <summary>Beriker eksisterende tilknytninger én gang per database.</summary>
    public static Task<bool> ImporterMaksAsync(FtbidDbContext database, string filePath) =>
        KjorEnGangAsync(database, "maks-metadata-v1", transaction =>
            ImporterFilAsync(database, transaction, filePath, krevTommeTabeller: false));

    /// <summary>Lagrer tiltakstypene fra tilknytninger på de tilhørende ftbid-ene én gang.</summary>
    public static Task<bool> OppdaterTiltakstyperAsync(FtbidDbContext database) =>
        KjorEnGangAsync(database, "tiltakstyper-fra-tilknytninger-v1", _ => LagreTiltakstyperAsync(database));

    private static async Task<bool> KjorEnGangAsync(FtbidDbContext database, string importId,
        Func<IDbContextTransaction, Task<string>> importer)
    {
        await using var transaction = await database.Database.BeginTransactionAsync();
        await database.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7099999)");
        await database.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS public.__devdata_import (
                id text PRIMARY KEY, sha256 text NOT NULL, importert timestamptz NOT NULL DEFAULT now())
            """);
        var ferdig = await database.Database.SqlQuery<bool>(
            $"SELECT EXISTS (SELECT 1 FROM public.__devdata_import WHERE id = {importId}) AS \"Value\"").SingleAsync();
        if (ferdig)
        {
            await transaction.CommitAsync();
            return false;
        }

        var hash = await importer(transaction);
        await database.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO public.__devdata_import (id, sha256) VALUES ({importId}, {hash})");
        await transaction.CommitAsync();
        return true;
    }

    private static async Task<string> ImporterFilAsync(FtbidDbContext database, IDbContextTransaction transaction,
        string filePath, bool krevTommeTabeller)
    {
        if (krevTommeTabeller)
        {
            // Lås tabellene, slik at andre skrivere ikke kan fylle dem mellom kontroll og import.
            await database.Database.ExecuteSqlRawAsync("""
                LOCK TABLE public.ftbid, public.eiendom, public.eiendomsadresse,
                    public.identifikasjonsmetadata, public.kommune, public.skjemametadata IN EXCLUSIVE MODE;
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM public.ftbid) OR EXISTS (SELECT 1 FROM public.eiendom)
                      OR EXISTS (SELECT 1 FROM public.eiendomsadresse) OR EXISTS (SELECT 1 FROM public.identifikasjonsmetadata)
                      OR EXISTS (SELECT 1 FROM public.kommune) OR EXISTS (SELECT 1 FROM public.skjemametadata)
                    THEN RAISE EXCEPTION 'Dataimport krever tomme datatabeller. Ingen eksisterende data er endret.';
                    END IF;
                END $$;
                """);
        }
        await using var fil = File.OpenRead(filePath);
        await using var pakket = new GZipStream(fil, CompressionMode.Decompress);
        using var leser = new StreamReader(pakket);
        var sql = await leser.ReadToEndAsync();
        await using var command = database.Database.GetDbConnection().CreateCommand();
        command.Transaction = transaction.GetDbTransaction();
        command.CommandTimeout = 300;
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
        return Hash(sql);
    }

    private static async Task<string> LagreTiltakstyperAsync(FtbidDbContext database)
    {
        await database.Database.ExecuteSqlRawAsync("""
            LOCK TABLE skjemametadata, identifikasjonsmetadata, ftbid IN SHARE ROW EXCLUSIVE MODE
            """);
        var prosjekter = await database.Database.SqlQueryRaw<ProsjektTiltakstyper>("""
            SELECT kobling.ftbid AS "Ftbid",
                   array_agg(DISTINCT type COLLATE "C" ORDER BY type COLLATE "C") AS "Tiltakstyper"
            FROM identifikasjonsmetadata kobling
            JOIN skjemametadata skjema USING (arkivreferanse)
            CROSS JOIN LATERAL unnest(skjema.tiltakstyper) AS type
            GROUP BY kobling.ftbid
            ORDER BY kobling.ftbid
            """).ToListAsync();
        var endringer = prosjekter.Select(prosjekt =>
        {
            var typer = prosjekt.Tiltakstyper.DistinctBy(TiltakstypeSett.NormalizeText, StringComparer.Ordinal).ToArray();
            return new { ean = prosjekt.Ftbid, tiltakstyper = typer, tiltakstyper_hash = TiltakstypeSett.ComputeHash(typer) };
        });
        var data = JsonSerializer.Serialize(endringer);
        await database.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE ftbid AS prosjekt
            SET tiltakstyper = data.tiltakstyper, tiltakstyper_hash = data.tiltakstyper_hash
            FROM jsonb_to_recordset(CAST({data} AS jsonb)) AS data(ean text, tiltakstyper text[], tiltakstyper_hash text)
            WHERE prosjekt.ean = data.ean
              AND (prosjekt.tiltakstyper, prosjekt.tiltakstyper_hash) IS DISTINCT FROM
                  (data.tiltakstyper, data.tiltakstyper_hash)
            """);
        return Hash(data);
    }

    private static string Hash(string verdi) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(verdi)));

    private sealed class ProsjektTiltakstyper
    {
        public string Ftbid { get; set; } = "";
        public string[] Tiltakstyper { get; set; } = [];
    }
}
