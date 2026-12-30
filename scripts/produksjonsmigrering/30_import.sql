SELECT to_regclass('public.ftbid_sekvens_for_migrering') IS NOT NULL AS allerede_importert \gset

\if :allerede_importert
    \ir 35_avstemming.sql
\else
    DO $$
    BEGIN
        IF EXISTS (SELECT FROM public.ftbid)
           OR EXISTS (SELECT FROM public.eiendom)
           OR EXISTS (SELECT FROM public.eiendomsadresse)
           OR EXISTS (SELECT FROM public.skjemametadata)
           OR EXISTS (SELECT FROM public.identifikasjonsmetadata) THEN
            RAISE EXCEPTION 'Førstegangsimporten forventer et tomt v2-mål for prosjektdata';
        END IF;
    END $$;

    \if :utfor
        INSERT INTO public.ftbid
            (ean, system, prosjektnummer, prosjektnavn, normalisert_prosjektnavn, utstedt,
             tiltakstyper, tiltakstyper_hash)
        SELECT ean, system, prosjektnummer, prosjektnavn, normalisert_prosjektnavn, utstedt,
               tiltakstyper, tiltakstyper_hash
        FROM forventet_ftbid;

        INSERT INTO public.eiendom
            (ftbid, rekkefolge, kommunenummer, gaardsnummer, bruksnummer, festenummer, seksjonsnummer)
        SELECT ftbid, rekkefolge, kommunenummer, gaardsnummer, bruksnummer, festenummer, seksjonsnummer
        FROM forventet_eiendom;

        INSERT INTO public.eiendomsadresse (eiendom_id, rekkefolge, adresselinje1)
        SELECT e.id, a.rekkefolge, a.adresselinje1
        FROM forventet_adresse a
        JOIN public.eiendom e ON (e.ftbid, e.rekkefolge) = (a.ftbid, a.eiendom_rekkefolge);

        INSERT INTO public.skjemametadata (arkivreferanse, skjematype, tiltakstyper, opprettet)
        SELECT arkivreferanse, skjematype, tiltakstyper, opprettet FROM forventet_kobling;

        INSERT INTO public.identifikasjonsmetadata (arkivreferanse, ftbid)
        SELECT arkivreferanse, ftbid FROM forventet_kobling;

        \ir 35_avstemming.sql
    \endif
\endif
