_Prosjektidentifikatorer og identifikasjonsmetadata for byggesaker._

## Om tjenesten

En FtBID er en identifikator for et byggeprosjekt. Bruk den til å slå opp prosjektets metadata og knytte skjemaer, rapporter og andre referanser til samme prosjekt.

| Trinn | Kall | Hva gjør du? |
| --- | --- | --- |
| 1. Finn prosjektet | `GET /api/ftbid` eller `GET /api/ftbid/{ftbid}` | Søk med prosjektopplysninger, eller slå opp en identifikator du allerede har. |
| 2. Opprett ved behov | `POST /api/ftbid` | Send `Prosjektnavn`, `Prosjektnr`, `System`, `Tiltakstyper` og minst én eiendom i `Eiendom`. Ta vare på identifikatoren du får som JSON-streng. Ved dublett finner du den i `eksisterendeFtbid` i feilsvaret. |
| 3. Knytt referanser til prosjektet | `POST /api/ftbid/{ftbid}/tilknytninger` | Send en liste med referanser. Ved suksess får du `204 No Content`. Du kan se tilknytningene ved å slå opp prosjektet. |

Du kan liste eiendommer med `GET /api/ftbid/eiendom`. Ved endring av en eiendom finner du dens `Id` ved å slå opp prosjektet.

## FtBID-formatet

De 18 sifrene i en FtBID består av et GS1-prefiks på sju sifre, tre reserverte nuller, et sekvensnummer på sju sifre og ett kontrollsiffer. Behandle identifikatoren som tekst.

Oppslag godtar også de siste åtte sifrene. API-et utvider kortformen med det konfigurerte GS1-prefikset og de tre nullene. Bruk hele identifikatoren når du lagrer eller utveksler den. Hent identifikatorer fra det miljøet du skal bruke, siden prefikset og datagrunnlaget kan variere mellom miljøene.

## Søke og slå opp

| Kall | Hva får du? |
| --- | --- |
| `GET /api/ftbid` uten søkefiltre | Et objekt med `Resultater`, `Side`, `Sidestorrelse` og `HarNesteSide`. |
| `GET /api/ftbid` med søkefiltre | En liste med prosjekter som oppfyller alle filtrene. Søk med flere matrikkelfiltre krever at de treffer samme eiendom. Ingen treff gir `404` med `V0072`. |
| `GET /api/ftbid/{ftbid}` | En liste med prosjektmetadata. Ukjent FtBID med gyldig format gir `200` med `[]`. |
| `GET /api/ftbid/eiendom` | Et paginert objekt med eiendommer og tilhørende FtBID. |

Ved paginering starter `Side` på 1 og hver side har inntil 50 treff. Hent neste side så lenge `HarNesteSide` er `true`. En listeside uten treff gir `200` med tom `Resultater` og `HarNesteSide: false`. Filtrert prosjektsøk pagineres ikke.

## Tilknytninger

Send en ikke-tom liste i `Tilknytninger`. Hver `ReferanseId` må være en gyldig URN på høyst 80 tegn etter trimming. Du kan for eksempel bruke `urn:dibk:bygg:innsending-id:123456789`. Bruk `Typebeskrivelse` og `Tiltakstyper` til å registrere metadata for referansen.

Hele listen valideres og lagres samlet. Tilknytninger du utelater, beholdes. Referanser utenfor bærekraftsregisterets prefiks flyttes når de sendes til en annen FtBID. Eldre tilknytninger kan returneres med referanser som ikke er URN-er.

Bærekraftsregisteret bruker `urn:dibk:bygg:baerekraft:<rapporttype>:<rapport-id>`, for eksempel `urn:dibk:bygg:baerekraft:ombruk:1234`. En slik rapport kan knyttes til flere FtBID-er og har felles metadata for alle koblingene. Oppslag og søk returnerer typekoden i `Rapporttype`.

Bruk `DELETE /api/ftbid/{ftbid}/tilknytninger?referanseId=...` med URL-kodet rapportreferanse for å fjerne koblingen til én FtBID. En allerede fjernet kobling gir også `204`.

## Autentisering og tilgang

Med Maskinporten aktivert henter du et tilgangstoken fra `{{maskinporten}}` og sender `Authorization: Bearer <token>`. Be om scopet for operasjonen du skal utføre. Du trenger lesescope for oppslag selv om du har endrescope.

| Scope | Gir tilgang til |
| --- | --- |
| `{{lesScope}}` | Søk, oppslag og listing av prosjekter og eiendommer. |
| `{{endreScope}}` | Oppretting, tilknytning og endring av eiendommer. |
| `{{rapportEndreScope}}` | Tilknytning og fjerning av bærekraftsrapporter, i tillegg til vanlig endrescope. |

I Local og Development holder et Bearer-token for ordinære tilknytninger. Endringer av bærekraftsrapporter krever full validering av token og scopes i Test eller Production.

## Feilkoder

Feilsvar kan inneholde `ftbidFeil.Kode` i et ProblemDetails-objekt. Bruk koden for å skille regelbrudd med samme HTTP-status. Oppgi `sporingsidentifikator` hvis du kontakter brukerstøtte.

| Kode | Status | Situasjon | Hva bør du gjøre? |
| --- | --- | --- | --- |
| `V0038` | 400 | Forespørselen kunne ikke leses. | Kontroller JSON, feltnavn, datatyper og parametere. |
| `V0042` | 400 | En påkrevd verdi mangler. | Fyll inn feltet feilmeldingen viser til. |
| `V0047` | 400 | En tekstverdi er for lang. | Kort ned feltet til lengden i feilmeldingen. For `ReferanseId` er grensen 80 tegn. |
| `V0052` | 400 | FtBID har feil format. | Send 18 sifre eller de siste åtte sifrene. |
| `V0054` | 400 | FtBID finnes ikke ved tilknytning eller endring av eiendom. | Sjekk identifikatoren og miljøet, eller søk etter prosjektet. |
| `V0071` | 400 | Eiendommen som skal erstattes, finnes ikke på denne FtBID-en. | Slå opp prosjektet og bruk riktig eiendoms-ID. |
| `V0073` | 400 | `ReferanseId` er ikke en gyldig URN. | Kontroller URN-syntaksen. |
| `V0074` | 400 | `ReferanseId` har ugyldig format for en bærekraftsrapport. | Kontroller prefikset, typekoden og rapport-ID. |
|  | 401 | Token mangler eller kan ikke valideres. | Hent et gyldig token for miljøet og send det i `Authorization`. |
|  | 403 | Tokenet gir ikke tilgang til operasjonen. | Kontroller at tokenet har riktig scope. |
| `V0072` | 404 | Filtrert prosjektsøk ga ingen treff. | Kontroller eller utvid søkefiltrene. |
| `V0067` | 409 | Prosjektet er allerede registrert. | Bruk `eksisterendeFtbid` hvis det er samme prosjekt. |
|  | 429 | For mange opprettingskall. | Vent før du prøver igjen. Grensen er 200 kall per minutt per konsument og API-instans. |

## Gjenta et kall

- Du kan gjenta søk og oppslag.
- Samme tilknytning kan sendes på nytt til samme FtBID. Gjør det bare hvis referansen fortsatt skal høre til prosjektet, siden en tilknytning kan flytte den fra en annen FtBID.
- Du kan gjenta fjerning av en rapporttilknytning. Koblinger til andre FtBID-er beholdes.
- Du kan gjenta sletting av en eiendom. Når prosjektet finnes, gir en slettet eller ukjent eiendoms-ID fortsatt `204`.
- Hvis du mistet svaret på en oppretting og sender samme forespørsel på nytt, kan du få `409`. Bruk `eksisterendeFtbid` fra svaret hvis det er prosjektet du opprettet.

## Mer veiledning

- [Fellestjenester bygg ID (FtBID) versjon 2](https://dibk.atlassian.net/wiki/spaces/FB/pages/4837638148/Fellestjenester+bygg+ID+FtBID+versjon+2)
- [Slik bruker du Maskinporten som API-konsument](https://docs.digdir.no/docs/Maskinporten/maskinporten_guide_apikonsument.html)
