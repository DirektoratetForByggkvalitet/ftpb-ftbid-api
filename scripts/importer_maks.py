#!/usr/bin/env python3
"""Importer MAKS-metadata for eksisterende tilknytninger i lokal Compose-PostgreSQL."""

import argparse
import csv
import gzip
import io
import json
import re
import subprocess
from datetime import datetime, timedelta
from pathlib import Path


KOLONNER = ["archiveReference", "formType", "tiltakstyper", "archiveTimestamp"]
URN_PREFIKS = "urn:dibk:bygg:innsending-id:"
PSQL = ["docker", "compose", "exec", "-T", "postgres", "psql",
        "-X", "-v", "ON_ERROR_STOP=1", "-U", "ftbid", "-d", "ftbid"]


def les_csv(fil):
    resultat = io.StringIO()
    skriver = csv.writer(resultat, lineterminator="\n")
    sett = set()
    with fil.open(encoding="utf-8-sig", newline="") as kilde:
        leser = csv.DictReader(kilde, strict=True)
        if leser.fieldnames != KOLONNER:
            raise ValueError(f"Forventet kolonnene {', '.join(KOLONNER)}")
        for rad in leser:
            try:
                if None in rad or None in rad.values() or any("\0" in verdi for verdi in rad.values()):
                    raise ValueError("ugyldig CSV-rad")
                referanse, formtype, typer, opprettet = (rad[kolonne] for kolonne in KOLONNER)
                urn = URN_PREFIKS + referanse
                if not re.fullmatch(r"[A-Za-z0-9-]+", referanse) or len(urn) > 80:
                    raise ValueError("ugyldig arkivreferanse")
                if referanse in sett:
                    raise ValueError("gjentatt arkivreferanse")
                if not formtype.strip() or len(formtype) > 500:
                    raise ValueError("ugyldig formType")
                typer = typer.strip()
                if typer.startswith("[") and typer.endswith("]"):
                    typer = typer[1:-1].strip()
                tiltakstyper = [verdi.strip() for verdi in typer.split(",")] if typer else []
                if any(not re.fullmatch(r"[A-Za-z0-9_æøåÆØÅ-]+", verdi) for verdi in tiltakstyper):
                    raise ValueError("ugyldige tiltakstyper")
                tid = datetime.fromisoformat(opprettet.replace("Z", "+00:00"))
                if tid.utcoffset() != timedelta(0):
                    raise ValueError("archiveTimestamp må være i UTC")
                sett.add(referanse)
                skriver.writerow((referanse, urn, formtype, json.dumps(tiltakstyper), tid.isoformat()))
            except ValueError as feil:
                raise ValueError(f"CSV-linje {leser.line_num}: {feil}") from feil
    if not sett:
        raise ValueError("CSV-filen inneholder ingen referanser")
    return resultat.getvalue()


KLARGJOR_SQL = """
CREATE TEMP TABLE maks (
    arkivreferanse text PRIMARY KEY,
    referanseid text UNIQUE NOT NULL,
    skjematype text NOT NULL,
    tiltakstyper jsonb NOT NULL,
    opprettet timestamptz NOT NULL
) ON COMMIT DROP;
"""

LAS_SQL = "LOCK TABLE skjemametadata, identifikasjonsmetadata IN SHARE ROW EXCLUSIVE MODE;\n"

MATCH_SQL = """
CREATE TEMP TABLE maks_treff ON COMMIT DROP AS
SELECT maks.*, eldre.arkivreferanse AS eldre_referanse,
       COALESCE(eldre.ftbid, urn.ftbid) AS ftbid,
       eldre.ftbid IS DISTINCT FROM urn.ftbid
           AND eldre.ftbid IS NOT NULL AND urn.ftbid IS NOT NULL AS konflikt
FROM maks
LEFT JOIN identifikasjonsmetadata eldre ON eldre.arkivreferanse = maks.arkivreferanse
LEFT JOIN identifikasjonsmetadata urn ON urn.arkivreferanse = maks.referanseid;

SELECT count(*) AS csv_rader,
       count(ftbid) AS med_ftbid,
       count(*) FILTER (WHERE ftbid IS NULL) AS uten_ftbid,
       count(eldre_referanse) AS eldre_referanser,
       count(*) FILTER (WHERE konflikt) AS ftbid_konflikter
FROM maks_treff;

DO $$
BEGIN
    IF EXISTS (SELECT FROM maks_treff WHERE konflikt) THEN
        RAISE EXCEPTION 'Arkivreferanse og URN er knyttet til ulike ftbid-er';
    END IF;
    IF NOT EXISTS (SELECT FROM maks_treff WHERE ftbid IS NOT NULL) THEN
        RAISE EXCEPTION 'Fant ingen tilknytninger for MAKS-referansene';
    END IF;
END $$;
"""

IMPORT_SQL = """
INSERT INTO skjemametadata AS skjema (arkivreferanse, skjematype, tiltakstyper, opprettet)
SELECT referanseid, skjematype, ARRAY(SELECT jsonb_array_elements_text(treff.tiltakstyper)), opprettet
FROM maks_treff treff
WHERE ftbid IS NOT NULL
ON CONFLICT (arkivreferanse) DO UPDATE
SET skjematype = EXCLUDED.skjematype, tiltakstyper = EXCLUDED.tiltakstyper, opprettet = EXCLUDED.opprettet
WHERE (skjema.skjematype, skjema.tiltakstyper, skjema.opprettet)
    IS DISTINCT FROM (EXCLUDED.skjematype, EXCLUDED.tiltakstyper, EXCLUDED.opprettet);

INSERT INTO identifikasjonsmetadata (arkivreferanse, ftbid)
SELECT referanseid, ftbid FROM maks_treff WHERE ftbid IS NOT NULL
ON CONFLICT (arkivreferanse) DO NOTHING;

DELETE FROM identifikasjonsmetadata eldre
USING maks_treff treff WHERE eldre.arkivreferanse = treff.eldre_referanse;

DELETE FROM skjemametadata eldre
USING maks_treff treff WHERE eldre.arkivreferanse = treff.eldre_referanse;

DO $$
BEGIN
    IF EXISTS (
        SELECT FROM maks_treff treff
        LEFT JOIN identifikasjonsmetadata kobling ON kobling.arkivreferanse = treff.referanseid
        LEFT JOIN skjemametadata skjema ON skjema.arkivreferanse = treff.referanseid
        WHERE treff.ftbid IS NOT NULL
          AND (kobling.ftbid, skjema.skjematype, skjema.tiltakstyper, skjema.opprettet)
              IS DISTINCT FROM (treff.ftbid, treff.skjematype,
                  ARRAY(SELECT jsonb_array_elements_text(treff.tiltakstyper)), treff.opprettet)
    ) THEN
        RAISE EXCEPTION 'Importerte tilknytninger eller metadata avviker fra uttrekket';
    END IF;
END $$;
"""


def bygg_deploydata(data, fil):
    # Snapshotlastingen kjører SQL gjennom Npgsql, uten psql eller COPY fra stdin.
    def sitat(verdi):
        return "'" + verdi.replace("'", "''") + "'"

    rader = ["(" + ", ".join(map(sitat, rad)) + ")" for rad in csv.reader(io.StringIO(data))]
    sql = ["SET LOCAL standard_conforming_strings = on;", KLARGJOR_SQL]
    for start in range(0, len(rader), 500):
        sql.append("INSERT INTO maks VALUES\n" + ",\n".join(rader[start:start + 500]) + ";")
    sql.extend((LAS_SQL, MATCH_SQL, IMPORT_SQL))
    fil.write_bytes(gzip.compress("\n".join(sql).encode("utf-8"), mtime=0))
    print(f"Skrev {len(rader)} MAKS-rader til {fil}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("csv", type=Path, help="MAKS-uttrekk med overskriftsrad")
    handling = parser.add_mutually_exclusive_group()
    handling.add_argument("--utfor", action="store_true", help="Skriv til databasen")
    handling.add_argument("--bygg-deploydata", type=Path, metavar="FIL", help="Generer komprimert SQL for dev og test")
    args = parser.parse_args()
    try:
        data = les_csv(args.csv)
        if args.bygg_deploydata:
            bygg_deploydata(data, args.bygg_deploydata)
            return 0
    except (OSError, UnicodeError, csv.Error, ValueError) as feil:
        parser.exit(1, f"{feil}\n")

    sql = "BEGIN;\n" + KLARGJOR_SQL + "COPY maks FROM STDIN WITH (FORMAT csv);\n" + data + "\\.\n"
    if args.utfor:
        sql += LAS_SQL
    sql += MATCH_SQL + (IMPORT_SQL + "COMMIT;\n" if args.utfor else "ROLLBACK;\n")
    prosjekt = Path(__file__).resolve().parents[1]
    return subprocess.run(PSQL, cwd=prosjekt, input=sql, text=True, encoding="utf-8").returncode


if __name__ == "__main__":
    raise SystemExit(main())
