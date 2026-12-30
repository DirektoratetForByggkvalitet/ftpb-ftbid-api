CREATE TEMP TABLE v1_ftbid (
    ean text PRIMARY KEY,
    system text NOT NULL,
    distributed text NOT NULL,
    kommunenummer text NOT NULL,
    gaardsnummer integer NOT NULL CHECK (gaardsnummer >= 0),
    bruksnummer integer NOT NULL CHECK (bruksnummer >= 0),
    prosjektnummer text,
    prosjektnavn text NOT NULL,
    festenummer integer NOT NULL CHECK (festenummer >= 0),
    seksjonsnummer integer NOT NULL CHECK (seksjonsnummer >= 0),
    adresse text
) ON COMMIT DROP;
CREATE TEMP TABLE v1_kobling (
    arkivreferanse text PRIMARY KEY CHECK (
        arkivreferanse ~ '[^[:space:]]' AND char_length(arkivreferanse) <= 80
    ),
    ftbid text NOT NULL REFERENCES v1_ftbid (ean)
) ON COMMIT DROP;
CREATE TEMP TABLE maks_csv (
    "archiveReference" text PRIMARY KEY CHECK (
        "archiveReference" COLLATE "C" ~ '^[A-Za-z0-9-]+$'
        AND char_length('urn:dibk:bygg:innsending-id:' || "archiveReference") <= 80
    ),
    "formType" text NOT NULL CHECK ("formType" ~ '[^[:space:]]' AND char_length("formType") <= 500),
    tiltakstyper text,
    "archiveTimestamp" text NOT NULL CHECK (
        "archiveTimestamp" ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}[T ][0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]{1,6})?(Z|\+00:00)$'
    )
) ON COMMIT DROP;

\copy v1_ftbid FROM 'FtbIds.csv' WITH (FORMAT csv)
\copy v1_kobling FROM 'FormWorkflowLogs.csv' WITH (FORMAT csv)
\copy maks_csv FROM 'MAKS.csv' WITH (FORMAT csv, HEADER MATCH)

ANALYZE v1_ftbid;
ANALYZE v1_kobling;
ANALYZE maks_csv;

DO $$
BEGIN
    IF NOT EXISTS (SELECT FROM v1_ftbid) OR NOT EXISTS (SELECT FROM v1_kobling)
       OR NOT EXISTS (SELECT FROM maks_csv) THEN
        RAISE EXCEPTION 'Et av uttrekkene er tomt';
    END IF;

    IF EXISTS (
        SELECT FROM v1_ftbid CROSS JOIN importvalg
        WHERE ean !~ '^[0-9]{18}$' OR left(ean, 10) <> gs1_prefiks || '000'
           OR substring(ean FROM 11 FOR 7) = '0000000'
           OR substring(ean FROM 11 FOR 7) > lpad(v1_hoyeste_reserverte::text, 7, '0')
           OR kommunenummer !~ '^[0-9]{4}$'
           OR system !~ '[^[:space:]]' OR char_length(system) > 200
           OR prosjektnavn !~ '[^[:space:]]' OR char_length(prosjektnavn) > 500
           OR char_length(prosjektnummer) > 200 OR char_length(adresse) > 1000
           OR distributed !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}[T ][0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]{1,6})?$'
    ) THEN
        RAISE EXCEPTION 'V1-uttrekket har ugyldig EAN, løpenummer, matrikkelnummer, prosjektfelt eller tidsformat';
    END IF;

    IF EXISTS (
        SELECT FROM v1_ftbid
        WHERE (SELECT sum(substring(ean FROM pos FOR 1)::int *
                         CASE WHEN pos % 2 = 1 THEN 3 ELSE 1 END)
               FROM generate_series(1, 18) AS pos) % 10 <> 0
    ) THEN
        RAISE EXCEPTION 'V1-uttrekket inneholder ugyldig EAN-kontrollsiffer';
    END IF;
END $$;
