DO $$
BEGIN
    IF (SELECT count(*) FROM public.ftbid) <> (SELECT count(*) FROM forventet_ftbid)
       OR EXISTS (
           SELECT * FROM forventet_ftbid
           EXCEPT
           SELECT ean, system, prosjektnummer, prosjektnavn, normalisert_prosjektnavn, utstedt,
                  tiltakstyper, tiltakstyper_hash
           FROM public.ftbid
       ) THEN
        RAISE EXCEPTION 'Avstemming av ftbid og prosjekttyper feilet';
    END IF;

    IF (SELECT count(*) FROM public.eiendom) <> (SELECT count(*) FROM forventet_eiendom)
       OR EXISTS (
           SELECT * FROM forventet_eiendom
           EXCEPT
           SELECT ftbid, rekkefolge, kommunenummer, gaardsnummer, bruksnummer, festenummer, seksjonsnummer
           FROM public.eiendom
       ) THEN
        RAISE EXCEPTION 'Avstemming av eiendommer feilet';
    END IF;

    IF (SELECT count(*) FROM public.eiendomsadresse) <> (SELECT count(*) FROM forventet_adresse)
       OR EXISTS (
           SELECT * FROM forventet_adresse
           EXCEPT
           SELECT e.ftbid, e.rekkefolge, a.rekkefolge, a.adresselinje1
           FROM public.eiendomsadresse a JOIN public.eiendom e ON e.id = a.eiendom_id
       ) THEN
        RAISE EXCEPTION 'Avstemming av adresser feilet';
    END IF;

    IF (SELECT count(*) FROM public.identifikasjonsmetadata) <> (SELECT count(*) FROM forventet_kobling)
       OR (SELECT count(*) FROM public.skjemametadata) <> (SELECT count(*) FROM forventet_kobling)
       OR EXISTS (
           SELECT * FROM forventet_kobling
           EXCEPT
           SELECT k.arkivreferanse, k.ftbid, m.skjematype, m.tiltakstyper, m.opprettet
           FROM public.identifikasjonsmetadata k JOIN public.skjemametadata m USING (arkivreferanse)
       ) THEN
        RAISE EXCEPTION 'Avstemming av arkivreferanser og skjemametadata feilet';
    END IF;
END $$;
