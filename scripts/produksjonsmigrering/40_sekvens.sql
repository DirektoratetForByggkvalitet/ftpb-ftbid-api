DO $$
DECLARE
    valg importvalg%ROWTYPE;
    sekvensinfo pg_sequence%ROWTYPE;
    sekvensverdi bigint;
    tatt_i_bruk boolean;
BEGIN
    SELECT * INTO STRICT valg FROM importvalg;
    SELECT last_value, is_called INTO STRICT sekvensverdi, tatt_i_bruk FROM public.ftbid_sekvens;
    SELECT * INTO STRICT sekvensinfo FROM pg_sequence
    WHERE seqrelid = 'public.ftbid_sekvens'::regclass;

    IF to_regclass('public.ftbid_sekvens_for_migrering') IS NULL THEN
        IF tatt_i_bruk OR sekvensverdi <> 1 OR sekvensinfo.seqstart <> 1 THEN
            RAISE EXCEPTION 'Førstegangsimporten forventer en ubrukt sekvens fra EF-migreringene';
        END IF;
    ELSE
        IF tatt_i_bruk OR sekvensverdi <> valg.v2_start OR sekvensinfo.seqstart <> valg.v2_start
           OR sekvensinfo.seqmin <> valg.v2_start OR sekvensinfo.seqmax <> 9999999
           OR sekvensinfo.seqincrement <> 1 OR sekvensinfo.seqcycle
           OR NOT has_sequence_privilege(valg.api_rolle, 'public.ftbid_sekvens', 'USAGE') THEN
            RAISE EXCEPTION 'V2-sekvensen avviker fra importvalget eller er tatt i bruk';
        END IF;
    END IF;
END $$;

\if :utfor
    \if :allerede_importert
        \echo Data og ubrukt v2-sekvens stemmer med uttrekket. Ingen oppdatering nødvendig.
    \else
        -- Ny sekvens med eget objekt-ID under navnet som eksisterende API bruker.
        ALTER SEQUENCE public.ftbid_sekvens RENAME TO ftbid_sekvens_for_migrering;
        CREATE SEQUENCE public.ftbid_sekvens AS bigint
            INCREMENT BY 1 MINVALUE :v2_start MAXVALUE 9999999 START WITH :v2_start
            CACHE 1 NO CYCLE;
        GRANT USAGE ON SEQUENCE public.ftbid_sekvens TO :"api_rolle";
    \endif
\endif

SELECT v1_hoyeste_reserverte, v2_start, 9999999 - v2_start + 1 AS kapasitet_v2
FROM importvalg;
