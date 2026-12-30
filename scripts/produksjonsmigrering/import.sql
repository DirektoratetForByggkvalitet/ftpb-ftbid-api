\set ON_ERROR_STOP on
-- Kjør med psql -X -f. CSV-stier er relative til klientens arbeidsmappe.
\if :{?utfor}
\else
    \set utfor false
\endif

BEGIN;
SET LOCAL search_path = pg_catalog, pg_temp;
SET LOCAL client_encoding = 'UTF8';
SET LOCAL datestyle = 'ISO, YMD';
SET LOCAL timezone = 'UTC';
SET LOCAL lock_timeout = '15s';

CREATE TEMP TABLE importvalg (
    maal_database text NOT NULL CHECK (maal_database = current_database()),
    gs1_prefiks text NOT NULL CHECK (gs1_prefiks ~ '^[0-9]{7}$'),
    v1_hoyeste_reserverte bigint NOT NULL CHECK (v1_hoyeste_reserverte BETWEEN 1 AND 9999998),
    v2_start bigint NOT NULL CHECK (v2_start BETWEEN v1_hoyeste_reserverte + 1 AND 9999999),
    api_rolle name NOT NULL
) ON COMMIT DROP;
INSERT INTO importvalg VALUES
    (:'maal_database', :'gs1_prefiks', :'v1_hoyeste_reserverte', :'v2_start', :'api_rolle');

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT FROM public."__EFMigrationsHistory"
        WHERE "MigrationId" = '20261209081645_LeggTilOpprettetPaSkjemametadata'
    ) THEN
        RAISE EXCEPTION 'Kjør v2-migreringene før dataimporten';
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = (SELECT api_rolle FROM importvalg)) THEN
        RAISE EXCEPTION 'API-rollen finnes ikke i måldatabasen';
    END IF;
    IF NOT EXISTS (SELECT FROM public.kommune) THEN
        RAISE EXCEPTION 'Last inn det godkjente kommuneregisteret før dataimporten';
    END IF;
END $$;

\ir 10_staging.sql
\ir 20_transformasjon.sql

-- Samme låserekkefølge som API-et for prosjektoppretting og tilknytninger.
SELECT pg_advisory_xact_lock(7099999);
LOCK TABLE public.skjemametadata, public.identifikasjonsmetadata, public.ftbid,
    public.eiendom, public.eiendomsadresse IN SHARE ROW EXCLUSIVE MODE;

\ir 30_import.sql
\ir 40_sekvens.sql

\if :utfor
    COMMIT;
\else
    ROLLBACK;
    \echo Validering fullført. Bruk -v utfor=true for å utføre importen.
\endif
