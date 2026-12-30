# Produksjonsmigrering fra FTBID v1 til v2

Kjør SQL-pakken manuelt mot v2-databasen etter at deployen har opprettet skjemaet med `dotnet Ftpb.Ftbid.Api.dll --migrer`. Hold v1-skriving, v2-trafikk og adresseberikelse stengt fra endelig kildeuttrekk til importen er godkjent. Bruk en fersk v2-database med kommuneregisteret lastet. Kommuneregisteret kan lastes med tjenestens `--importer` fra godkjente referansedata med tom `Skjemaer`-liste. Bekreft gjenopprettingspunkt før kjøring.

## Uttrekk

Plasser de tre CSV-filene i en tilgangsstyrt mappe utenfor repoet. Bruk UTF-8 uten BOM, komma som skilletegn og vanlig CSV-sitering. Kjør `psql` fra denne mappen. SQL-filenes plassering angis med absolutt sti.

`00_uttrekk_v1.sql` gir de to v1-resultatsettene og sekvenskontrollen i SQL Server. Eksporter hvert resultatsett med en CSV-skriver som bevarer tekst, anførselstegn og linjeskift i feltene.

| Fil | Kolonner i rekkefølge |
| --- | --- |
| `FtbIds.csv` uten header | `EAN,System,Distributed,Kommunenummer,Gaardsnummer,Bruksnummer,Prosjektnummer,Prosjektnavn,Festenummer,Seksjonsnummer,Adresse` |
| `FormWorkflowLogs.csv` uten header | `ArchiveReference,FtbId`. Eksporter én rad per faktisk tilknytning med FTBID. |
| `MAKS.csv` med header | `archiveReference,formType,tiltakstyper,archiveTimestamp`. Samme format som `importer_maks.py`. Siter CSV-feltet når tiltakstypene inneholder komma, for eksempel `"[nybygg,tilbygg]"`. |

Behold ledende nuller. `Distributed` må være lokal Oslo-tid uten offset og `archiveTimestamp` må være ISO 8601 i UTC. Avklar tvetydige lokale klokkeslett i kildeuttrekket. Arkiver kontrollsummer og kildeantall sammen med kjørerapporten.

På treff mot MAKS blir referansen til `urn:dibk:bygg:innsending-id:<archiveReference>`. SQL-pakken tar med skjematype, arkiveringstidspunkt og tiltakstyper per referanse, og bygger prosjektets liste og dubletthash fra de tilknyttede typene. Gamle koblinger uten MAKS-treff beholder den opprinnelige referansen med tomme metadata. MAKS-rader uten FTBID telles i rapporten. Avklar antall på begge sider før importen godkjennes.

## Kjøring

Bruk `psql` 17 og produksjonens godkjente tilkoblingsoppsett. Verifiser GS1-prefikset og øvre v1-grense mot produksjon før kjøring. Den øvre grensen må dekke historisk utstedte og reserverte numre under prefikset, inkludert status for v1-sekvensen `FtId_Sequence`. Sett `Ftbid__Gs1Prefiks` til samme prefiks for API-et.

```sh
psql -X --dbname='service=<tilkoblingsprofil>' \
  -v 'maal_database=<databasenavn>' -v 'api_rolle=<runtime-rolle>' \
  -v 'gs1_prefiks=<7-sifret-produksjonsprefiks>' \
  -v 'v1_hoyeste_reserverte=<bekreftet-produksjonsverdi>' -v 'v2_start=<godkjent-startverdi>' \
  -f /absolutt/sti/til/scripts/produksjonsmigrering/import.sql
```

Bruk faktiske verdier i stedet for plassholderne. Standardkjøringen validerer kildene, rapporterer forventet resultat og kontrollerer målet. Kjør samme kommando med `-v utfor=true` når rapporten er godkjent. Pakken skriver og avstemmer data i én transaksjon. Kjør som en rolle med rettigheter til å skrive prosjektdata og erstatte den EF-opprettede sekvensen. API-rollen får `USAGE` på den nye sekvensen.

`public.ftbid_sekvens` blir et nytt sekvensobjekt med startverdi `v2_start`, maksimum `9999999` og `NO CYCLE`. Den opprinnelige PostgreSQL-sekvensen arkiveres som `ftbid_sekvens_for_migrering`. Det gamle EAN-formatet og navnet API-et søker etter i databasen er bevart. Importen bruker ingen verdier fra den nye sekvensen. Et identisk uttrekk kan avstemmes på nytt før første v2-utstedelse.

Før trafikken åpnes, kontroller representative oppslag på full EAN, kort FTBID, URN og tiltakstype. Verifiser første v2-utstedelse mot det avtalte intervallet. Før v2 har mottatt skrivninger kan trafikken føres tilbake til v1. Etter første v2-skrivning må nye ID-er og endrede koblinger håndteres før v1 kan gjenåpnes.
