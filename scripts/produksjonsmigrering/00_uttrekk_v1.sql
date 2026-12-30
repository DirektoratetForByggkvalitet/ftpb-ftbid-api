-- Kjør mot v1 i SQL Server etter skriving er stanset.
-- Eksporter de to første resultatsettene hver for seg som UTF-8 CSV uten header.
SET NOCOUNT ON;

-- FtbIds.csv
SELECT EAN, [System], CONVERT(varchar(23), Distributed, 126) AS Distributed,
       Kommunenummer, Gaardsnummer, Bruksnummer, Prosjektnummer, Prosjektnavn,
       Festenummer, Seksjonsnummer, Adresse
FROM dbo.FtIds
ORDER BY EAN;

-- FormWorkflowLogs.csv
SELECT ArchiveReference, FtId
FROM dbo.FormWorkflowLogs
ORDER BY ArchiveReference;

-- Avstem eksporten og kontroller tildelingsstatus uten å ta ut et nytt løpenummer.
SELECT COUNT_BIG(*) AS prosjektantall,
       MAX(TRY_CONVERT(bigint, SUBSTRING(EAN, 11, 7))) AS hoyeste_lopenummer_i_tabellen
FROM dbo.FtIds;

SELECT COUNT_BIG(*) AS koblingsantall
FROM dbo.FormWorkflowLogs;

SELECT CONVERT(bigint, current_value) AS sekvensens_verdi,
       CONVERT(bigint, increment) AS steg, is_cycling
FROM sys.sequences
WHERE schema_id = SCHEMA_ID(N'dbo') AND [name] = N'FtId_Sequence';
