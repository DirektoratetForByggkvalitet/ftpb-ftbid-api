CREATE TEMP TABLE maks ON COMMIT DROP AS
SELECT "archiveReference" AS arkivreferanse,
       'urn:dibk:bygg:innsending-id:' || "archiveReference" AS urn,
       "formType" AS skjematype,
       CASE WHEN liste = '' THEN ARRAY[]::text[]
            ELSE ARRAY(
                SELECT regexp_replace(type, '^[[:space:]]+|[[:space:]]+$', '', 'g')
                FROM unnest(string_to_array(liste, ',')) WITH ORDINALITY AS verdier(type, pos)
                ORDER BY pos
            )
       END AS tiltakstyper,
       "archiveTimestamp"::timestamptz AS opprettet
FROM (
    SELECT *, regexp_replace(coalesce(tiltakstyper, ''), '^[[:space:]]+|[[:space:]]+$', '', 'g') AS tekst
    FROM maks_csv
) AS csv
CROSS JOIN LATERAL (
    SELECT CASE WHEN left(tekst, 1) = '[' AND right(tekst, 1) = ']'
                THEN regexp_replace(substr(tekst, 2, length(tekst) - 2), '^[[:space:]]+|[[:space:]]+$', '', 'g')
                ELSE tekst
           END AS liste
) AS typer;
ALTER TABLE maks ADD PRIMARY KEY (arkivreferanse);
CREATE UNIQUE INDEX ON maks (urn);
ANALYZE maks;

CREATE TEMP TABLE forventet_kobling ON COMMIT DROP AS
SELECT DISTINCT coalesce(m.urn, k.arkivreferanse) AS arkivreferanse, k.ftbid,
       m.skjematype, coalesce(m.tiltakstyper, ARRAY[]::text[]) AS tiltakstyper, m.opprettet
FROM v1_kobling k
LEFT JOIN maks m ON k.arkivreferanse = m.arkivreferanse OR k.arkivreferanse = m.urn;
-- Rå referanse og URN kan forenes når de peker på samme FTBID.
-- Ulike FTBID-er for samme URN stoppes av primærnøkkelen.
ALTER TABLE forventet_kobling ADD PRIMARY KEY (arkivreferanse);
ANALYZE forventet_kobling;

CREATE TEMP TABLE forventet_ftbid ON COMMIT DROP AS
WITH tiltak AS (
    SELECT ftbid, type, translate(type, 'ABCDEFGHIJKLMNOPQRSTUVWXYZÆØÅ',
                                       'abcdefghijklmnopqrstuvwxyzæøå') COLLATE "C" AS normalisert
    FROM forventet_kobling CROSS JOIN LATERAL unnest(tiltakstyper) AS type
), unike_tiltak AS (
    SELECT ftbid, normalisert, min(type COLLATE "C") AS type
    FROM tiltak
    GROUP BY ftbid, normalisert
), prosjekttyper AS (
    -- Samme kompakte JSON og Unicode-escaping som TiltakstypeSett.ComputeHash.
    -- MAKS-valideringen begrenser tegnsettet til ASCII og æ/ø/å.
    SELECT ftbid, array_agg(type ORDER BY type COLLATE "C") AS tiltakstyper,
           encode(sha256(convert_to('[' || string_agg(
               '"' || replace(replace(replace(normalisert, 'æ', chr(92) || 'u00E6'),
                                        'ø', chr(92) || 'u00F8'), 'å', chr(92) || 'u00E5') || '"',
               ',' ORDER BY normalisert COLLATE "C"
           ) || ']', 'UTF8')), 'hex') AS tiltakstyper_hash
    FROM unike_tiltak
    GROUP BY ftbid
)
SELECT v.ean, v.system, nullif(v.prosjektnummer, '') AS prosjektnummer, v.prosjektnavn,
       lower(regexp_replace(v.prosjektnavn, '^[[:space:]]+|[[:space:]]+$', '', 'g')) AS normalisert_prosjektnavn,
       v.distributed::timestamp AT TIME ZONE 'Europe/Oslo' AS utstedt,
       coalesce(p.tiltakstyper, ARRAY[]::text[]) AS tiltakstyper, p.tiltakstyper_hash
FROM v1_ftbid v LEFT JOIN prosjekttyper p ON p.ftbid = v.ean;
ALTER TABLE forventet_ftbid ADD PRIMARY KEY (ean);

CREATE TEMP TABLE forventet_eiendom ON COMMIT DROP AS
SELECT ean AS ftbid, 0 AS rekkefolge, kommunenummer, gaardsnummer, bruksnummer,
       festenummer, seksjonsnummer
FROM v1_ftbid;
ALTER TABLE forventet_eiendom ADD PRIMARY KEY (ftbid, rekkefolge);

CREATE TEMP TABLE forventet_adresse ON COMMIT DROP AS
SELECT ean AS ftbid, 0 AS eiendom_rekkefolge, 0 AS rekkefolge, adresse AS adresselinje1
FROM v1_ftbid
WHERE adresse ~ '[^[:space:]]';

SELECT (SELECT count(*) FROM forventet_ftbid) AS ftbid,
       (SELECT count(*) FROM forventet_eiendom) AS eiendommer,
       (SELECT count(*) FROM forventet_adresse) AS adresser,
       (SELECT count(*) FROM v1_kobling) AS v1_koblinger,
       count(*) AS koblinger_etter_urn_mapping,
       count(opprettet) AS urn_beriket,
       count(*) FILTER (WHERE opprettet IS NULL) AS v1_koblinger_uten_maks,
       (SELECT count(*) FROM maks m WHERE NOT EXISTS (
            SELECT FROM v1_kobling k WHERE k.arkivreferanse IN (m.arkivreferanse, m.urn)
        )) AS maks_rader_uten_ftbid
FROM forventet_kobling;

DO $$
BEGIN
    IF EXISTS (
        SELECT FROM maks CROSS JOIN LATERAL unnest(tiltakstyper) AS type
        WHERE type COLLATE "C" !~ '^[A-Za-z0-9_æøåÆØÅ-]{1,200}$'
    ) THEN
        RAISE EXCEPTION 'MAKS-uttrekket inneholder ugyldig tiltakstype';
    END IF;
    IF NOT EXISTS (SELECT FROM forventet_kobling WHERE opprettet IS NOT NULL) THEN
        RAISE EXCEPTION 'Ingen MAKS-rader matcher en v1-kobling';
    END IF;
    IF EXISTS (
        SELECT FROM v1_ftbid v JOIN forventet_ftbid f USING (ean)
        WHERE f.utstedt AT TIME ZONE 'Europe/Oslo' <> v.distributed::timestamp
           OR (f.utstedt - interval '1 hour') AT TIME ZONE 'Europe/Oslo' = v.distributed::timestamp
           OR (f.utstedt + interval '1 hour') AT TIME ZONE 'Europe/Oslo' = v.distributed::timestamp
    ) THEN
        RAISE EXCEPTION 'Distributed inneholder lokal tid i et hull eller overlapp ved sommertidsskifte';
    END IF;
END $$;
