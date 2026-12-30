# ftpb-ftbid-api

Selvstendig .NET 10 API med PostgreSQL med Maskinporten-autentisering etter mønsteret i NIREG.

## Lokal oppstart

Forutsetning for containerdrift: Docker med Compose. .NET 10 SDK trengs bare ved direkte kjøring og testing på vertsmaskinen. Kjør kommandoene fra denne mappen.

Du må være logget inn for å hente minimale base-images fra Github Container Registry. En oppskrift på hvordan du gjør dette finnes
på Confluence.  
https://arkitektum.atlassian.net/wiki/spaces/dfpob/pages/5253562369/Base+container+images#Hvordan-henter-jeg-et-base-image-lokalt-som-utvikler%3F

```sh
docker compose up -d --build --wait
```

Compose starter både API-et og PostgreSQL. API-et kjører i `Local`, venter på en frisk database og bruker servicenavnet `postgres` som databasevert. Migrasjoner kjøres ved oppstart. Det eksisterende PostgreSQL-volumet og importerte data gjenbrukes.

For en ny, tom database kan eksemplenes Oslo-kommune og arkivreferanse importeres slik:

```sh
docker compose exec api dotnet Ftpb.Ftbid.Api.dll --importer /data/referansedata.eksempel.json
```

Se logger, bygg på nytt etter kodeendringer eller stopp containerne:

```sh
docker compose logs -f api
docker compose up -d --build --wait
docker compose down
```

`down` beholder databasevolumet. API-et kjører uten administratorrettigheter og har en helsesjekk mot `/helse`. Begge containere starter igjen etter omstart av Docker, med mindre de er stoppet manuelt. Lokale CSV-uttrekk, sikkerhetskopier, tester og IDE-filer inngår ikke i Docker-byggekonteksten.

Hvis du vil kjøre API-et direkte med .NET under utvikling, stopp API-containeren først for å frigjøre port 5080:

```sh
docker compose stop api
docker compose up -d --wait postgres
dotnet restore
dotnet run --project src/Ftpb.Ftbid.Api
```

API-et kjører på `http://localhost:5080`. RapiDoc finnes på `/dokumentasjon.html`, Swagger UI på `/swagger` og OpenAPI-dokumentet på `/openapi/v1.json`. Alle tre styres av `Swagger:Aktivert`, som er av i Production. Databaseberedskap på `/helse` kontrollerer tilkobling og ftbid-tabellen og returnerer 503 ved databasefeil. Prosesshelse på `/helse/levende` kontrollerer at API-prosessen svarer.

Oppdater [innledningen for integratører](src/Ftpb.Ftbid.Api/Dokumentasjon/innledning.md) når kontrakten endres. `OpenApiResponseTests` sammenligner HTTP-status og medietype fra API-kall med OpenAPI-dokumentet.

API-containerens port 8080 publiseres som `localhost:5080`. PostgreSQL og API-et kommuniserer på Compose-nettverket.

Compose oppretter databasen `ftbid` på `localhost:55432`, med brukernavn `ftbid` og lokalt passord `ftbid_lokal`. Porten bindes bare til lokal maskin. Data beholdes i et Docker-volum. Eksempelfilen inneholder **kun Oslo og én eksempelarkivreferanse**; den er ikke et komplett kommuneregister. Importer egne referansedata før reell bruk.

## Logging og Elastic APM

I `appsettings.Local.json` er `ElasticApm:Enabled` og `Serilog:Enabled` satt til `false`. Local bruker dermed vanlig .NET-logging uten Elastic APM eller Serilog. Begge er aktivert som standard i andre miljøer og kan styres via de samme konfigurasjonsnøklene.

Serilog logger til konsollen og registrerer HTTP-kall, med APM-korrelasjon som i NIREG. Når `Serilog:ConnectionUrl`, `Serilog:Username` og `Serilog:Password` er satt, sendes loggene også til Elasticsearch-datastrømmen `logs-ftbid-backend`. Development, Test og Production bruker samme miljøspesifikke Elastic-adresser som NIREG.

Elastic APM bruker `ServiceName` lik `Ftbid.Backend` og automatisk instrumentering. Sett hemmelighetene via konfigurasjonsleverandøren i driftsmiljøet, for eksempel miljøvariablene `ElasticApm__SecretToken`, `Serilog__Username` og `Serilog__Password`. `ElasticApm__ServerUrls` og `Serilog__ConnectionUrl` kan overstyre adressene. `Serilog__SelfLogEnabled=true` aktiverer intern Serilog-diagnostikk. For lokal kjøring uten APM kan `ElasticApm__Enabled=false` settes.

## Prosjekter og ansvar

| Prosjekt | Ansvar |
| --- | --- |
| Api | HTTP-kontrakter, Maskinporten, scopes, ratebegrensning, helse og Swagger |
| Domain | Ftbid, eiendommer med identifikasjon og strukturerte adresser, identifikasjonsmetadata, EAN og regelunntak |
| Application | Grensesnitt, validering, forretningsregler og resultatmodeller |
| Infrastructure | PostgreSQL, EF Core, migrasjoner og referansedataimport |
| Tests | xUnit-enhetstester og HTTP-integrasjonstester med ekte PostgreSQL |

Avhengighetene går fra Api til Application og Infrastructure, fra Infrastructure til Application og Domain, og fra Application til Domain. Domain har ingen eksterne pakkeavhengigheter. Offentlige metoder har vanlige `///`-kodedokumentasjonskommentarer eller arver dokumentasjonen fra grensesnittet. Separate XML-dokumentasjonsfiler genereres ikke.

### Navngivning, mapper og services

Domeneord er norske, for eksempel `Eiendom`, `Tilknytning` og `Matrikkel`. Tekniske navn følger engelske .NET-konvensjoner: `Controllers`, `Services`, `Repositories`, `Validation`, `Configuration`, `Options`, `Factory` og `Tests`. Det gjelder også generiske metode- og variabelnavn. API-felter, ruter, feilmeldinger, konfigurasjonsnøkler og historiske migrasjonsnavn beholdes på norsk. OpenAPI-skjemaenes typenavn følger de nye C#-navnene, for eksempel `FtbidResult` og `TilknyttFtbidRequest`; regenererte klienter vil derfor få disse typenavnene.

Hver modell og kontrakt ligger i en egen fil. Mappene og navnerommene beskriver ansvaret:

| Prosjekt | Mapper |
| --- | --- |
| Api | `Controllers`, `Authentication`, `ErrorHandling`, `HealthChecks`, `Configuration` |
| Domain | `Prosjekter`, `Referansedata`, `Identifikatorer`, `Errors/Exceptions` |
| Application | `Contracts`, `Services`, `Repositories`, `Validation`, `Configuration`, `Errors` |
| Infrastructure | `Persistence/Repositories`, `Referansedata`, `Migrations` |
| Tests | `Unit`, `Integration`, `Fixtures` |

`FtbidOpprettingService` validerer prosjektdata og oppretter en identifikator. `FtbidDublettService` kontrollerer den samlede dublettnøkkelen før lagring, under PostgreSQL-transaksjonslåsen. `FtbidOppslagService` håndterer søk, oppslag og resultatmodeller. `FtbidTilknytningService` håndterer URN-referanser. `FtbidEiendomService` validerer tillegg og sletting av adresser og matrikkelenheter, med atomisk lagring gjennom `IFtbidEiendomRepository` og `PostgresFtbidEiendomRepository`. Servicene har egne grensesnitt som kontrolleren får gjennom avhengighetsinjeksjon.

`IFtbidRepository` samler PostgreSQL-operasjonene for prosjektet og dets tilknytninger. Opprettingens transaksjon, sekvenstildeling og duplikatbeskyttelse ligger samlet i `PostgresFtbidRepository`. Kommuneoppslag har en egen kontrakt, `IKommuneregister`, og implementeres av `PostgresKommuneregister`. `IReferansedataImportService` brukes av importkommandoen og implementeres i Infrastructure, med atomisk oppdatering av kommuner og skjemaer.

Felles tekstvalidering og normalisering er interne hjelpefunksjoner i Application. De trenger ingen egen injisert service. Serviceregistreringen er samlet i `Api/Configuration/ServiceRegistration.cs`. API-kontrakten og databaseskjemaet er uendret av denne oppdelingen.

## Endepunkter

| Metode | Sti | Scope | Svar ved suksess |
| --- | --- | --- | --- |
| POST | `/api/ftbid` | `dibk:bygg/ftbid.endre` | 200 med ftbid som JSON-streng; 409 ved dublett |
| POST | `/api/ftbid/{ftbid}/tilknytninger` | `dibk:bygg/ftbid.endre` | 204 |
| GET | `/api/ftbid` | `dibk:bygg/ftbid.les` | 200 med liste av prosjekter og metadata; 404 uten treff |
| GET | `/api/ftbid/{ftbid}` | `dibk:bygg/ftbid.les` | 200 med liste, tom ved ukjent ftbid |
| POST | `/api/ftbid/{ftbid}/eiendom` | `dibk:bygg/ftbid.endre` | 204 |
| PUT | `/api/ftbid/{ftbid}/eiendom/{eiendomId}` | `dibk:bygg/ftbid.endre` | 204 |
| DELETE | `/api/ftbid/{ftbid}/eiendom/{eiendomId}` | `dibk:bygg/ftbid.endre` | 204 |

API-ruter og JSON-feltnavn er på norsk. Tilknytning bruker `Ftbid` og en liste `Tilknytninger`, og svarene bruker `Tilknytninger` med `ReferanseId`, `Typebeskrivelse` og `Tiltakstyper`. Strukturen støtter skjemaer, rapporter og andre referanser. JSON-svar inkluderer nullverdier, tomme strenger og tomme lister, også i nestede objekter og feilsvar. Verdiene bevares som `null`, `""` og `[]`. JSON-inndata er ikke følsomme for store og små bokstaver. Dette er en bevisst endring fra adapterens engelske ruter og JSON-feltnavn; klienter må oppdateres til den nye kontrakten.

### Eiendomsmodell og oppretting

Ved oppretting må `Eiendom` inneholde **1 til 100 eiendommer**. Eksisterende prosjekter kan ha en tom liste, og siste eiendom kan fortsatt slettes. Hver eiendom inneholder ett `Eiendomsidentifikasjon`-objekt, en `Adresse`-liste med 0 til 100 adresseobjekter, og valgfrie `Bygningsnummer`, `Bolignummer` og `Kommunenavn`. Rekkefølgen bevares. Oppretting og endring av eiendommer bruker lokal validering. Valgfri adresseberikelse fra Matrikkel kjøres separat i bakgrunnen, se nedenfor.

```json
{
  "Prosjektnavn": "Utvidelse av bygget",
  "Prosjektnr": "P-1001",
  "Tiltakstyper": ["Tilbygg", "Riving"],
  "System": "Søknadssystem",
  "Eiendom": [
    {
      "Eiendomsidentifikasjon": {
        "Kommunenummer": "3901",
        "Gaardsnummer": 124,
        "Bruksnummer": 55,
        "Festenummer": 2,
        "Seksjonsnummer": 0
      },
      "Adresse": [
        {
          "Adresselinje1": "Admiralveien 2A",
          "Adresselinje2": "Hyttefelt 1",
          "Adresselinje3": null,
          "Postnr": "3183",
          "Poststed": "Horten",
          "Landkode": "NO",
          "Gatenavn": "Admiralveien",
          "Husnr": "2",
          "Bokstav": "A"
        }
      ],
      "Bygningsnummer": "300827824",
      "Bolignummer": "H0201",
      "Kommunenavn": "Horten"
    }
  ]
}
```

Kommunen må finnes og være gyldig i prosjektets lokale kommuneregister ved oppretting eller endring. Eksempelet bruker Horten (`3901`); den lokale referansefilen inneholder kun Oslo (`0301`). Kommuneformat og ikke-negative matrikkelnummer kontrolleres lokalt. Feste- og seksjonsnummer er 0 når de utelates. En eiendom uten identifikasjon avvises. Adressefelter er valgfrie, men et adresseobjekt må inneholde minst én verdi; null-elementer tillates ikke. Postnummer, husnummer, bygningsnummer og bolignummer er tekst, slik at ledende nuller bevares.

`Adresselinje1`–`Adresselinje3` tillater 1000 tegn hver, `Postnr` 20, `Poststed` 200, `Landkode` 2, `Gatenavn` 500, `Husnr` 50 og `Bokstav` 20. Landkode normaliseres til store bokstaver. `Bygningsnummer` og `Bolignummer` tillater 50 tegn, `Kommunenavn` 200. Tekst trimmes og tom valgfritekst blir null.

Dette erstatter de tidligere flate `Adresser`, `Matrikkelopplysninger`, adresse-, matrikkel-, bygningsnummer- og bruksenhetsfeltene på prosjektnivå. Klienter må bruke den nye kontrakten; gamle eller ukjente felt i oppretting, eiendom og adresse avvises med 400 for å unngå stille tap av opplysninger. API-et bruker PascalCase på feltnavn, og inndata er ikke følsomme for store/små bokstaver. Oppslag og søk returnerer samme struktur; hvert eiendomselement har i tillegg en stabil `Id` for endring og sletting.

Prosjektet støtter `EksternProsjektreferanse` (200 tegn), `KommunaltSaksnummer` (200), `Tiltakshaver` (500), `Organisasjonsnummer` (9), `AnsvarligSokerOrganisasjonsnummer` (ni sifre) og `Tiltakstyper` (liste med inntil 200 tegn per verdi). `Prosjektnavn` er også tiltaksnavn; `Prosjektnr` brukes som reserve for ekstern referanse.

Dublettkontrollen bruker kun kombinasjonen av `Prosjektnavn`, `Prosjektnr` (prosjektnummer), `Tiltakstyper` og matrikkelens `Kommunenummer`, `Gaardsnummer` og `Bruksnummer`. `Prosjektnavn` og `Prosjektnr` er påkrevd og kan ikke være null, tomme eller bare mellomrom. `Tiltakstyper` må inneholde minst én verdi, og hver verdi må være utfylt. `Eiendom` må inneholde minst én eiendom med alle tre matrikkelfeltene. Gårds- og bruksnummer må oppgis som ikke-negative heltall; manglende eller null verdier avvises med 400.

Klienter må sende og lese `Tiltakstyper` som en liste; det tidligere feltet `Tiltakstype` er erstattet. Søkeparameteren `tiltakstype` er fortsatt én verdi og matcher enhver type i prosjektet eller en tilknyttet referanse.

Tiltakstyper sammenlignes som et helt sett: rekkefølge og gjentatte verdier ignoreres. En SHA-256-hash av det normaliserte, sorterte settet (entydig JSON) lagres internt og indekseres for nye prosjekter. Selve settet kontrolleres også ved hashmatch. Migreringen bevarer gamle enkeltverdier som lister; eldre poster uten lagret hash inkluderes i oppslaget og får hashen beregnet ved sammenligning. Manglende eldre tiltakstyper blir en tom liste.

Alle fire opplysninger må samsvare. Ved flere eiendommer er ett felles matrikkelnummer tilstrekkelig, og kommune, gård og bruk må treffe samme eiendom. Feste- og seksjonsnummer inngår ikke i dublettnøkkelen. Tekst sammenlignes uten hensyn til store/små bokstaver og med normaliserte mellomrom og Unicode. Andre felter og lignende navn gir ikke dublett. Ved flere treff returneres ftbid i stigende rekkefølge.

En dublett avvises med **409 Conflict** og ProblemDetails med `ftbidFeil.Kode = V0067`, en beskrivende feilmelding, `eksisterendeFtbid` og `samsvarendeFelter`. Svaret har ingen `Location`-header. Eksisterende prosjekt endres ikke. Samtidige opprettinger beskyttes av PostgreSQL-transaksjonslåsen på tvers av serviceinstanser.


EAN-formatet er sju sifre GS1-prefiks, tre reserverte nuller, sju sifre PostgreSQL-sekvens og ett kontrollsiffer. Grunnkonfigurasjonen beholder adapterens eksempelprefiks `7099999`. Lokal utvikling bruker `7073387`, som samsvarer med det importerte v1-uttrekket. Prefikset kan endres med `Ftbid__Gs1Prefiks`; bruk samme prefiks som datagrunnlaget for kortoppslag. Sekvensen kan ikke gå rundt og gjenbruke identifikatorer.

Søk bruker nå `GET /api/ftbid` i stedet for `/api/ftbid/sok`. Tilknytning bruker `POST /api/ftbid/{ftbid}/tilknytninger` i stedet for `/api/ftbid/tilknytt`, og `Ftbid` utgår fra request body. Klienter må oppdatere disse kallene.

### Paginerte lister

Alle FTBID-prosjektresponser ved oppslag, søk og listing inkluderer `Utstedt`, det lagrede utstedelsestidspunktet som ISO 8601-dato og klokkeslett med tidssone.

`GET /api/ftbid?side=1` uten søkefiltre lister alle ftbid-er med prosjektdata, eiendommer og tilknytninger.
`GET /api/ftbid/eiendom?side=1` lister alle eiendomsrader på tvers av prosjekter. Hvert resultat har `Ftbid` og `Eiendom` med ID, matrikkelopplysninger og adresser.
Begge krever `dibk:bygg/ftbid.les`. `side` er valgfri og starter på 1. Sidestørrelsen er fast 50.
Svaret har `Resultater`, `Side`, `Sidestorrelse` og `HarNesteSide`. Be om neste side ved å øke `side` med 1 så lenge `HarNesteSide` er `true`.
Ugyldige sidetall gir 400. Sider uten treff gir 200 med tom `Resultater` og `HarNesteSide: false`.
Ftbid-er sorteres på ftbid og eiendommer på ID. Listene viser gjeldende data ved hvert kall; samtidige endringer kan forskyve sidegrensene.

### Tilknytning og oppslag

Send `POST /api/ftbid/{ftbid}/tilknytninger` med følgende JSON-body:

```json
{
  "Tilknytninger": [
    {
      "ReferanseId": "urn:dibk:bygg:innsending-id:65465411-34184-13213",
      "Typebeskrivelse": "Søknad om rammetillatelse",
      "Tiltakstyper": ["nybygg"]
    },
    {
      "ReferanseId": "urn:dibk:bygg:rapport-id:65465411-34184-13213",
      "Typebeskrivelse": "Rapport bygningsavfall",
      "Tiltakstyper": ["nybygg"]
    }
  ]
}
```

Send en ikke-tom liste `Tilknytninger`. Ftbid angis i URL-en og må finnes i `ftbid`. Referansemetadata opprettes eller oppdateres fra `Typebeskrivelse` (maksimalt 500 tegn, kan være null) og `Tiltakstyper` (kan være tom, men ikke null eller inneholde blanke verdier). Hele listen valideres og lagres atomisk. Tilknytninger som ikke er med i listen beholdes. Ved gjentatt `ReferanseId` i listen gjelder siste oppføring. Gjentatt tilknytning av samme referanse til samme ftbid er idempotent. Referanser utenfor bærekraftsregisterets prefiks flyttes ved tilknytning til en annen ftbid. Full ftbid og de siste åtte sifrene kan brukes til oppslag og tilknytning. Kortformen utvides med konfigurert GS1-prefiks og tre nuller.

`ReferanseId` er påkrevd og må være en syntaktisk gyldig URN etter [RFC 8141](https://www.rfc-editor.org/rfc/rfc8141.html), med maksimalt 80 tegn etter trimming. URN-en må ha prefikset `urn:`, et navnerom med 2–32 ASCII-bokstaver/sifre/bindestrek (bokstav eller siffer først og sist), og en ikke-tom navneromsspesifikk referanse. Mellomrom og uescaped Unicode er ikke tillatt; prosentkoding må ha to heksadesimale sifre. Valgfrie r-, q- og fragmentkomponenter støttes. Det gjøres ikke oppslag i navneromsregistre. Ugyldig URN gir HTTP 400 med ProblemDetails, en norsk feilmelding som nevner `ReferanseId` og feilkode `V0073`. Manglende verdi gir `V0042`, og for lang verdi gir `V0047`.

Oppslag og søk returnerer for eksempel:

```json
{
  "Tilknytninger": [
    {
      "ReferanseId": "urn:dibk:bygg:innsending-id:65465411-34184-13213",
      "Typebeskrivelse": "Skjema for søknad om rammetillatelse",
      "Tiltakstyper": ["nybygg"]
    },
    {
      "ReferanseId": "urn:dibk:bygg:rapport-id:65465411-34184-13213",
      "Typebeskrivelse": "Rapport bygningsavfall",
      "Tiltakstyper": ["nybygg"]
    }
  ]
}
```

Dette er en kontraktsendring: klienter må erstatte `TilknyttedeSkjemaer`, `Arkivreferanse` og `Skjematype` med de nye API-feltnavnene. `Arkivreferanse` mappes til `ReferanseId` og `Skjematype` til `Typebeskrivelse`. Metadata for rapporter og andre ressurser registreres på samme måte som skjemametadata. Tilknytninger fra MAKS-importen returneres med URN og `Opprettet`. Andre eldre tilknytninger kan fortsatt ha en referanse uten URN-format og mangle typebeskrivelse eller tidspunkt. URN-kravet gjelder nye tilknytningsforespørsler.

#### Bærekraftsrapporter

Bruk `urn:dibk:bygg:baerekraft:<rapporttype>:<rapport-id>`, for eksempel `urn:dibk:bygg:baerekraft:klimagass:1234`. Avtal korte, stabile typekoder med DiBK før integrasjonen tas i bruk. Typekoder bruker små ASCII-bokstaver og sifre med eventuell bindestrek mellom ord. Rapport-ID kan inneholde ASCII-bokstaver, sifre, punktum, bindestrek, understrek og tilde. Grensen på 80 tegn gjelder hele referansen. Ugyldig rapportformat gir `400/V0074`. Oppslag og søk returnerer typekoden i `Rapporttype` slik at konsumenter kan filtrere på den. Feltet er `null` for andre tilknytninger. Bruk `Typebeskrivelse` til visning.

En slik rapport kan knyttes til flere ftbid-er. Metadata er felles for rapportreferansen på tvers av alle koblinger. Send `DELETE /api/ftbid/{ftbid}/tilknytninger?referanseId=...` med URL-kodet referanse for å fjerne koblingen til akkurat den ftbid-en. Svaret er `204` også ved gjentakelse. Ved erstatning kan registeret knytte til den nye rapporten og deretter fjerne den gamle med et eget kall.

POST med minst én referanse under det reserverte prefikset, og DELETE, krever både vanlig endrescope og `Maskinporten:RapportEndreScope` (standard `dibk:bygg/ftbid.rapport.endre`). Gi rapportscopet til registerets integrasjon i Maskinporten. Rapporter kan endres i Test eller Production med full tokenvalidering aktivert. Eksisterende referanser beholder ID-ene sine ved databasemigrering.

Rull ut databasen og API-et samordnet. Stans tilknytningsskriving fra gamle API-instanser før migrasjonen `TillatRapporttilknytningTilFlereFtbider`, og start skriving igjen med den nye versjonen. Nedmigrering krever at eventuelle rapporter med flere koblinger først er avklart.

| Operasjon | Resultat når gyldig FtBID er ukjent eller søket er tomt |
| --- | --- |
| Direkte oppslag `GET /api/ftbid/{ftbid}` | `200` med `[]` |
| Søk med filtre `GET /api/ftbid?...` | `404/V0072` |
| Tilknytning og fjerning | `400/V0054` |


### Endre eiendommer

Alle endringer krever endrescope og støtter full ftbid eller kortformen. De lagres atomisk med samme transaksjonslås som oppretting.

- `POST /api/ftbid/{ftbid}/eiendom` legger til et `Eiendomsdata`-objekt, som et element i eksempelets liste. Hent prosjektet for å få den nye eiendommens `Id`.
- `PUT /api/ftbid/{ftbid}/eiendom/{eiendomId}` erstatter hele eiendommen og dens adresseliste med samme struktur. ID og ftbid bevares. Utelatte valgfrie felt tømmes.
- `DELETE /api/ftbid/{ftbid}/eiendom/{eiendomId}` sletter eiendommen og dens adresser. Også den siste eiendommen kan slettes; gjentatt sletting gir 204.

Vellykkede endringer gir 204. Ukjent ftbid gir `V0054`, og erstatning av en eiendom som ikke tilhører denne ftbid-en gir `V0071`. Sletting av en ID på en annen ftbid endrer ingen eiendom. Tillegg eller endring som kolliderer med et annet prosjekts normaliserte navn og fullstendige eiendomsidentifikasjon avvises med `V0062`. De gamle `/adresser`- og `/matrikkelopplysninger`-rutene er fjernet.

### Søk

`GET /api/ftbid` uten ikke-tomme søkefiltre returnerer en paginert liste (se ovenfor). Med søkefiltre returneres en vanlig resultatliste som tidligere, og `side` brukes ikke til å paginere søket. Alle oppgitte filtre kombineres med **OG**. Tekst trimmes og sammenlignes uten hensyn til store og små bokstaver.

| Kriterium | Søkeparameter | Treffregel |
| --- | --- | --- |
| FtID (eksisterende Ftbid) | `ftid` | Eksakt full identifikator eller de siste åtte sifrene, utvidet med konfigurert GS1-prefiks |
| Prosjektnavn/tiltaksnavn | `prosjektnavn`, `tiltaksnavn` | Deltreff i samme prosjektnavn; begge filtre må treffe hvis begge oppgis |
| Tiltakstype | `tiltakstype` | En av prosjektets tiltakstyper eller tiltakstype fra en tilknyttet referanse |
| Ekstern prosjektreferanse | `eksternprosjektreferanse` | Eksakt; bruker eldre `Prosjektnr` som reserve når ekstern referanse mangler |
| Kommunalt saksnummer | `kommunaltsaksnummer` | Eksakt |
| Organisasjonsnummer til ansvarlig søker | `ansvarligsokerorganisasjonsnummer` | Eksakt, ni sifre; separat fra `Organisasjonsnummer` for tiltakshaver |
| Bygningsnummer | `bygningsnummer` | Eksakt |
| Bolignummer | `bolignummer` | Eksakt på eiendommen |
| Adresse | `adresse` | Deltreff i strukturerte adressefelter på eiendommen |
| Kommune og matrikkel | `kommunenummer`, `gaardsnummer`, `bruksnummer`, `festenummer`, `seksjonsnummer` | Eksakte verdier på **samme** eiendom |

Matrikkelnummer må være ikke-negative. Utelatt feste- eller seksjonsnummer avgrenser ikke søket; `0` søker uttrykkelig etter null. Kommunenummer alene er tillatt, må ha fire sifre og kontrolleres ikke mot dagens kommuneregister, slik at historiske data kan søkes. Ugyldige identifikatorer, organisasjonsnummer og tall gir 400 med ProblemDetails.

Oppretting og oppslag inkluderer `AnsvarligSokerOrganisasjonsnummer` (ni sifre); `Bolignummer` ligger under `Eiendom`. Verdiene må registreres ved oppretting for å kunne gi treff; det eksisterende organisasjonsnummeret kopieres ikke til ansvarlig søker. Migrationen `FjernFtIdType` fjerner den tidligere identifikatortypen fra databasen. Prosjekter har ikke et eget statusfelt; status i helsesvar og ProblemDetails beskriver tjenesten og HTTP-svaret.

```text
GET /api/ftbid?kommunenummer=0301&gaardsnummer=10
GET /api/ftbid?adresse=storgata&prosjektnavn=utvidelse
GET /api/ftbid?ftid=707338700000000014
GET /api/ftbid?ansvarligsokerorganisasjonsnummer=123456789&bolignummer=H0101
GET /api/ftbid?kommunenummer=0301&gaardsnummer=10&bruksnummer=1&festenummer=0&seksjonsnummer=2
```

Dubletter gir 409 med eksisterende ftbid i ProblemDetails, uten Location-header. Søk uten treff gir 404 med kode `V0072`. Valideringsfeil gir 400 med standard ProblemDetails og norsk feilmelding. Uventede interne feil gir 500 med ProblemDetails, en generell norsk feilmelding og sporingsidentifikator. Dette forbedrer adapterens oppførsel, som også returnerte 400 for interne feil. Manglende eller ugyldig token gir 401; utilstrekkelige scopes gir 403. Oppretting begrenses til 200 forespørsler per minutt per konsument og API-instans, med 429 ved overskridelse.

## Regelkoder og ProblemDetails

Feilstrukturen følger mønsteret i `NIREG.Domain.Errors`, med norske navn under `Domain/Errors`:

- `Feilkode` er enumen med stabile regelkoder.
- `FeilType` inneholder `Feil = 0` og `Advarsel = 1`, som i NIREG.
- `FtbidException` er abstrakt og inneholder `Kode`, `FeilType`, melding og eventuell opprinnelig årsak.
- `ValidationException` er abstrakt og samler forventede inndata- og forretningsfeil.
- `Exceptions/` inneholder én konkret klasse per forventet feil, med relevant kontekst som kommunenummer eller ftbid.

Regler med samme betydning gjenbruker NIREGs kode. Ftbids egne regler har koder fra `V0047`; eksisterende NIREG-koder gis ikke en ny betydning.

| Kode | Unntak |
| --- | --- |
| V003 | ImportFileMissingOrEmptyException |
| V0026 | GyldigFraEtterGyldigTilException |
| V0034 | UgyldigKommunenummerException |
| V0038 | DeserializationFailedException |
| V0042 | RequiredValueMissingException |
| V0047 | TextTooLongException |
| V0048 | TooManyValuesException |
| V0049 | UgyldigeMatrikkelopplysningerException |
| V0050 | SøkeparameterManglerException |
| V0051 | UgyldigSøkenummerException |
| V0052 | UgyldigFtbidException |
| V0053 | ArkivreferanseIkkeFunnetException (referansen finnes ikke i metadata) |
| V0073 | UgyldigUrnException |
| V0074 | UgyldigRapportreferanseException |
| V0054 | FtbidIkkeFunnetException |
| V0055 | UgyldigeReferansedataException |
| V0056 | UgyldigeSkjemametadataException |
| V0057 | UgyldigGs1PrefiksException |
| V0058 | SekvensnummerUtenforOmrådetException |
| V0059 | MissingConfigurationException |
| V0060 | InvalidMaskinportenConfigurationException |
| V0062 | ProsjektidentitetAlleredeIBrukException |
| V0067 | FtbidDublettException (dublett) |
| V0068 | Utgått (tidligere sannsynlig dublett) |
| V0070 | UgyldigOrganisasjonsnummerException |
| V0071 | EiendomIkkeFunnetException |
| V0072 | SøkeresultatIkkeFunnetException |

HTTP-feilhåndteringen bruker ASP.NET Core `IExceptionHandler`, `UseExceptionHandler`, `AddProblemDetails`, `IProblemDetailsService` og `ProblemDetailsFactory`. `UseStatusCodePages` gir samme standardformat for tomme feilsvar, blant annet 401, 403, 404 og 429. Ugyldig JSON og modellbinding får også et problemobjekt med regelkode. Ingen egen håndskrevet HTTP-mellomvare brukes.

Svarene har innholdstype `application/problem+json`. Standardfeltene `type`, `title`, `status`, `detail` og `instance` følger ProblemDetails-standarden. Norske regelopplysninger legges i utvidelsen `ftbidFeil`, med samme feltstruktur som NIREGs feilkontrakt:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Ugyldig forespørsel",
  "status": 400,
  "detail": "Ugyldig kommunenummer (9999).",
  "instance": "/api/ftbid",
  "ftbidFeil": {
    "Kode": "V0034",
    "Beskrivelse": "Ugyldig kommunenummer (9999).",
    "Type": 0
  },
  "sporingsidentifikator": "forespørselens sporingsidentifikator"
}
```

Forventede valideringsfeil gir 400, inkludert ukjent ftbid eller ReferanseId ved tilknytning. En ukjent ftbid ved ordinært oppslag gir fortsatt 200 med tom liste. Konfigurasjons- og sekvensfeil er andre `FtbidException`-typer; de er ikke klientfeil og gir 500 dersom de oppstår under en HTTP-forespørsel. Oppstartsfeil stopper prosessen. Uventede feil logges, men interne detaljer og databaseopplysninger sendes ikke til klienten. De har ingen oppdiktet regelkode.

## Maskinporten

`Maskinporten:Aktivert` er satt til `true` i alle fem innstillingsfiler: felles `appsettings.json` samt `Local`, `Development`, `Test` og `Production`. Flagget kan fortsatt overstyres med `Maskinporten__Aktivert`. En endring krever omstart. Når flagget er av, er ordinære ftbid-operasjoner åpne uten token og Swagger viser ingen autentiseringskrav. Endringer av bærekraftsrapporter krever aktivert full tokenvalidering.

I **Local og Development** kreves kun en ikke-tom `Authorization: Bearer <token>`-header. Tokenets JWT-format, signatur, utsteder, levetid, konsument og scopes valideres ikke. Metadata og signeringsnøkler hentes ikke. Ingen claims fra det uvaliderte tokenet brukes som identitet eller organisasjonsnummer; lokale opprettinger deler derfor rategrensen. Helseendepunktene er fortsatt offentlige.

I **Test og Production** brukes full JWT- og scopevalidering som beskrevet nedenfor. Forenklingen velges av miljønavnet `Local` eller `Development`, ikke av et eget flagg for tokenvalidering.

`launchSettings.json` bruker `Local`, slik at `dotnet run --project src/Ftpb.Ftbid.Api` starter lokalt. For andre miljøer må oppstartsprofilen utelates:

```sh
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/Ftpb.Ftbid.Api --no-launch-profile
```

[ftbid_endepunkter_local.http](ftbid_endepunkter_local.http) inneholder eksempler på alle API-endepunkter, helse, OpenAPI og Swagger. Eksempeltokenet er en syntetisk JWT med ugyldig signatur og utløpt levetid, som fungerer i Local og Development. Lim eventuelt inn et ekte Maskinporten-token i `token`-variabelen. Kjør opprettingsforespørselen først i Riders HTTP-klient; svaret lagres til senere oppslag og tilknytning. `AR123456789` forutsetter import av eksempelfilen for referansedata.

I Test og Production sendes token i `Authorization: Bearer <tilgangstoken>`. Servicen bruker JWT Bearer og henter metadata fra utstederens `.well-known/oauth-authorization-server`. Biblioteket håndterer henting og mellomlagring av signeringsnøkler. Signatur, RSA-algoritme, utsteder og levetid kontrolleres; tidsavviket er 30 sekunder. Scopes kontrolleres som hele verdier. `consumer.ID` må inneholde et norsk organisasjonsnummer på formen `0192:123456789`.

NIREGs særskilte SKO-rollekontroll videreføres ikke, siden denne servicen autoriserer med ftbid-scopes. Publikumskontroll er som i NIREG avskrudd når `Maskinporten:Publikum` er tom; sett verdien hvis API-et bruker publikumsbegrensede token. Når Maskinporten er aktivert, har Swagger en Authorize-knapp for innliming av token.

Scopene er konfigurerbare. Tilganger må være registrert i Maskinporten for konsumentene; denne løsningen oppretter ikke scopes eller klientregistreringer hos Digdir. Se [Digdirs dokumentasjon om token og validering](https://docs.digdir.no/docs/Maskinporten/maskinporten_protocol_token.html).

### Hent et tilgangstoken fra Maskinportens testmiljø

API-et validerer tilgangstoken med de offentlige signeringsnøklene fra Maskinporten. Den private RSA-nøkkelen brukes av den lokale klienten til å signere tokenforespørselen. Legg for eksempel filen i `~/.config/ftbid/maskinporten-test.pem`. Filnavnet er valgfritt. Bruk nøkkelens registrerte `kid` fra klientintegrasjonen i Maskinporten. [Digdirs dokumentasjon om JWT-grant](https://docs.digdir.no/docs/Maskinporten/maskinporten_protocol_jwtgrant.html)

I Rider åpner du [maskinporten_test.http](maskinporten_test.http) og velger `maskinporten-test` i **Run with**. Legg miljøet inn i `http-client.private.env.json` sammen med eventuelle eksisterende miljøer:

```json
{
  "maskinporten-test": {
    "maskinporten_pem_path": "~/.config/ftbid/maskinporten-test.pem",
    "maskinporten_kid": "<registrert kid>",
    "maskinporten_project_path": "/absolutt/sti/til/ftpb-ftbid-api"
  }
}
```

Kjør **Hent Maskinporten access token for test**. Rider signerer med Python 3 og OpenSSL og viser `access_token` i svaret. Tokenet kan også brukes i andre Rider-kall med `Authorization: Bearer {{maskinporten_test_access_token}}`. Sett `@maskinporten_scope` til `les`, `endre` eller `begge` for ønsket tilgang. [Riders dokumentasjon om lokale kommandoer](https://www.jetbrains.com/help/rider/JavaScript_API_supported_by_HTTP_Client.html#execute-shell-commands)

Kjør fra rotmappen med Python 3 og OpenSSL tilgjengelig:

```sh
export MASKINPORTEN_PEM_PATH="$HOME/.config/ftbid/maskinporten-test.pem"
export MASKINPORTEN_KEY_ID='<registrert kid>'
token=$(python3 scripts/hent_maskinporten_token.py --scope les)
```

Skriptet bruker Client ID `e7b675e9-acf0-4602-8fb6-d32cf4331e74` og `https://test.maskinporten.no/`. Velg `--scope endre` for skrivetilgang eller `--scope begge` for begge scopene. Bruk tilgangstokenet som Bearer-token mot test-API-et eller i Swagger. Dev kan fortsatt kalles med `Authorization: Bearer lokalt-token`.

## Migrering til eiendomsmodellen

Migrationen `InnforEiendomsmodell` oppretter `eiendom` og `eiendomsadresse`. Den bevarer EAN, prosjektdata og skjematilknytninger, og konverterer eksisterende data slik:

- Én eiendom per tidligere matrikkelenhet, med samme rekkefølge.
- Alle gamle adresser legges på første eiendom som `Adresselinje1`; adresser kopieres ikke til andre eiendommer.
- Prosjektets tidligere bygningsnummer og bruksenhetsnummer legges på første eiendom som `Bygningsnummer` og `Bolignummer`.
- Det fylles ikke inn oppdiktede postnummer, kommunenavn eller andre strukturerte adressefelt.

Migrationen kopierer de gamle verdiene til midlertidige tabeller før gamle tabeller og kolonner fjernes. Den nye modellen tillater null eiendommer. Automatisk `Down` støttes ikke, fordi den gamle modellen ikke kan representere eiendomsløse prosjekter eller alle de strukturerte adressefeltene; bruk en sikkerhetskopi ved tilbakeføring. Migrationen er ikke automatisk anvendt av kodeendringen, men Local kjører som før migrasjoner ved neste oppstart.

HTTP-endepunktene gjør ingen oppslag mot Kartverkets Matrikkel. Lokal kommune- og formatvalidering beholdes. Bakgrunnsjobben nedenfor kan etterfylle adresser separat. Regelkodene V0061, V0063–V0066 og V0069 er utgått og gjenbrukes ikke.

## Adresseberikelse fra Matrikkel

En valgfri background worker henter adresser for eksisterende eiendomsrader fra Kartverkets Matrikkel SOAP-API, på samme måte som Niregs Matrikkel-integrasjon. Jobben er **deaktivert som standard** og gjør da ingen database- eller Matrikkel-oppslag. API-endepunktene venter ikke på Matrikkel.

`appsettings.Local.json`, `appsettings.Development.json` og `appsettings.Test.json` aktiverer
jobben med `Adresseberikelse:Aktivert=true`. Matrikkel-brukernavn og passord må være konfigurert
i kjøremiljøet. Produksjon beholder standardverdien (deaktivert).
Local, dev og test bruker batchstørrelse 500, pause 500 ms mellom eiendomsoppslag og 60 minutter
etter en full gjennomgang.
Det er ingen egen pause mellom batcher eller automatisk ny behandling etter 30 dager.

Kjør migrasjonen `LeggTilAdresseberikelse` før aktivering. Den legger bare til den nullable statuskolonnen `eiendom.matrikkel_adresser_hentet`; eksisterende adresser endres ikke av migrasjonen. Local bruker fortsatt automatisk migrering ved oppstart. I andre miljøer brukes prosjektets vanlige `--migrer`-kommando som et eget utrullingssteg.

Konfigurer følgende miljøvariabler og start API-et på nytt:

```text
Adresseberikelse__Aktivert=true
Matrikkel__BasisUrl=https://nd.matrikkel.no/matrikkelapi/wsapi/v1
Matrikkel__Brukernavn=<Matrikkel-bruker>
Matrikkel__Passord=<hemmelighet>
```

Brukeren må ha lesetilgang til MatrikkelenhetService, BygningService, AdresseService og StoreService. Legitimasjon lagres i kjøremiljøets hemmelighetshåndtering. Ingen reelle Matrikkel-hemmeligheter følger med prosjektet. `BasisUrl` kan overstyres for et annet SOAP-miljø og må bruke HTTPS. `Matrikkel:TidsavbruddSekunder` er 60 som standard (1–600).

Jobben behandler eiendomsrader i ID-rekkefølge med `Adresseberikelse:Batchstorrelse=50` (1–1000), og venter `PauseMellomOppslagMs=250` (0–60000) mellom eiendomsoppslag. Samme matrikkelnummer gjenbruker oppslaget innenfor én batch. Hele identifikasjonen sendes eksplisitt: kommune, gård, bruk, feste og seksjon, også nullverdier for feste og seksjon. Kommunenummer endres ikke automatisk; historiske eller ugyldige identifikasjoner kan derfor gi null treff eller feil.

Adresseoppslaget forener direkte adresser (`findAdresserForMatrikkelenhet`) med adresser via eiendommens bygg og bruksenheter (`findByggForMatrikkelenhet` og `findAdresserForByggList`). Dette inkluderer adresser der adresseobjektets direkte matrikkeltilknytning peker på en annen eiendom. Adresse-ID-er dedupliseres før objektene hentes. For eksempel har `4602/203/17` én direkte adresse (Kinnvegen 1A), mens byggoppslaget også gir Livius Smittgate 20. Alle returnerte adresser hentes, uten API-inndataenes grense på 100 adresser. StoreService-kall deles i grupper på 100 objekter. Både vegadresser og matrikkeladresser bevares. Matrikkeladresser formateres med adressens egen matrikkelidentifikasjon, også når de finnes via bygg. Vegnavn, husnummer, bokstav, adressetilleggsnavn og postnummer/poststed fylles der opplysningene finnes. Postnummer beholder ledende nuller. Det fylles ikke inn bygningsnummer eller bolignummer fra adresseoppslaget.

Eksisterende adresser beholdes, og nye legges etter siste adresseposisjon. Adresser med samme normaliserte innhold i alle adressefeltene legges ikke inn flere ganger. Lagringen bruker samme PostgreSQL-transaksjonslås som API-ets eiendomsendringer. Eiendommen leses på nytt etter SOAP-oppslaget; resultatet forkastes hvis eiendommen er slettet, har fått nytt matrikkelnummer eller allerede er behandlet av en annen instans.

Status og adresser lagres atomisk per eiendom. Et vellykket oppslag med null adresser merkes også fullført. Ved feil lagres ingen delvise adresser eller fullført-status, og jobben fortsetter med neste eiendom. Etter gjennomgangen kontrolleres nye og feilede rader igjen etter `IntervallMinutter=60` (minst 1). Fullførte rader hoppes over ved omstart. Hvis eldre utgave av jobben allerede har fullført kun direkte oppslag, må statusen for de berørte eiendomsradene nullstilles (`matrikkel_adresser_hentet = NULL`) for at adresser via bygg skal etterfylles; eksisterende adresser beholdes. Dette er etterfylling, ikke løpende synkronisering av senere adresseendringer i Matrikkelen. PUT av en eiendom nullstiller dens status, slik at også de nye opplysningene kan berikes.

Sett `Adresseberikelse:Aktivert=false` for å deaktivere jobben. Ved endring i appsettings med konfigurasjonsreload oppdages flagget løpende; et pågående SOAP-oppslag får avslutte, og flagget sjekkes igjen før lagring. Endringer i miljøvariabler krever omstart. Deaktivering sletter ikke adresser eller fremdrift. Logger viser eiendoms-ID, antall treff og nye adresser, samt feil som må følges opp.

SOAP-proxyen i `Infrastructure/Matrikkel/Generated/Matrikkel.g.cs` er gjenbrukt fra Niregs genererte `Integrations/Matrikkel.cs` (lokal referanse ved commit `fcc28b2`). XML-kontraktene er beholdt; C#-navnerommet er flyttet inn under ftbid og nullable-analyse er slått av i den genererte filen. Integrasjonen bruker WCF-klientbiblioteket `System.ServiceModel.Http`. Se [Kartverkets MatrikkelAPI-dokumentasjon](https://kartverket.github.io/api-dokumentasjon/docs/eiendom/matrikkel/matrikkelen/matrikkelapi/).

## Referansedata

Det gamle søket hentet skjematype fra `FormMetadata` og tiltakstyper fra søkeindeksen. Den nye servicen lagrer disse opplysningene i `skjemametadata`. Kommuneregisteret lagres i `kommune`. Dette holder servicen uavhengig av adapterens database og søkeindeks.

`data/referansedata.eksempel.json` viser importformatet. Tidspunkter er ISO 8601 med UTC (`Z` eller `+00:00`). Importen validerer filen og oppdaterer eksisterende kommuner/skjemaer atomisk etter nøkkel. Utelatte oppføringer slettes ikke. Tilknytninger i `identifikasjonsmetadata` bevares ved oppdatering av skjemametadata.

```sh
dotnet run --project src/Ftpb.Ftbid.Api -- --importer /sti/til/referansedata.json
```

Importkommandoen kjører migrasjoner og avslutter uten å starte HTTP-tjeneren. Eksport fra adapteren og automatisk synkronisering er ikke satt opp. V1-uttrekkene er importert til lokal utviklingsdatabase, som beskrevet nedenfor; ingen produksjonsdatabase er endret. Ved bruk av eksisterende ftbider må EAN-verdier bevares, tidsstempler konverteres til UTC, eiendommer og adresselister fylles, og `ftbid_sekvens` flyttes forbi høyeste importerte sekvensnummer før nye identifikatorer utstedes.

## Import av v1-uttrekk

De lokale CSV-filene uten overskriftsrad er importert med `scripts/importer_v1.py`. Kolonnerekkefølgen er:

```text
Identifikatoruttrekk: EAN, System, Distributed, Kommunenummer, Gaardsnummer, Bruksnummer, Prosjektnummer, Prosjektnavn, Festenummer, Seksjonsnummer, Adresse
Koblingsuttrekk: ArchiveReference, FtbId
```

Dette er navnene i kildedatabasen. Målmodellen bruker norske navn. Importen bevarer 13 131 identifikatorer og alle 30 944 tilknytninger. Hver ftbid får en eiendom i `eiendom`. Uttrekket har ingen adresser. `Distributed` tolkes som norsk lokal tid (`Europe/Oslo`) og konverteres til UTC.

På 30 tilfeldig utvalgte ftbid-er er det lagt til to syntetiske adresser og to ekstra matrikkelenheter per prosjekt: 60 adresser og 60 ekstra matrikkelenheter totalt. Tilfeldighetsfrøet er `20261008`, slik at samme utvalg kan gjenskapes. Adressene begynner med `[SYNTETISKE TESTDATA]`. Matrikkelenhetene bruker kunstige gårdsnummer over 9 000 000 og er også listet i rapporten. Opprinnelig eiendomsidentifikasjon bevares. De syntetiske matrikkelenhetene er ikke reelle eiendommer.

Alle arkivreferansene registreres i `skjemametadata` for å støtte fremmednøkkelen. Skjematype settes til null og tiltakstyper til en tom liste, fordi disse opplysningene ikke finnes i CSV-uttrekkene. Eksisterende skjemametadata overskrives ikke. Historiske kommunenummer importeres som del av prosjektdata; importen gjør dem ikke automatisk gyldige i dagens kommuneregister.

Høyeste importerte sekvensnummer er 13 132. Sekvensen flyttes minst til dette nummeret, slik at neste nye identifikator bruker 13 133 eller høyere. GS1-prefikset i lokal utvikling er satt til `7073387`, som i uttrekket.

Importen validerer kolonner, feltgrenser, EAN-kontrollsifre, duplikater og koblinger. Skrivingen er samlet i én transaksjon og bruker samme PostgreSQL-lås som API-ets oppretting. Like rader kan importeres på nytt uten duplikater. Ved konflikter med eksisterende verdier avbrytes importen uten overskriving. En sekvens kan bare flyttes fremover. Før skriving tas en sikkerhetskopi med `pg_dump`.

```sh
# Valider og lag importfil og rapport uten databaseskriving:
python3 scripts/importer_v1.py --ftbider /sti/til/FtbIds.csv --koblinger /sti/til/FormWorkflowLogs.csv
# Importer til prosjektets lokale Compose-database:
python3 scripts/importer_v1.py --ftbider /sti/til/FtbIds.csv --koblinger /sti/til/FormWorkflowLogs.csv --utfor
```

Sikkerhetskopier, SQL-import og rapport med alle syntetiske verdier finnes lokalt i `data/import-v1/`. Mappen er ignorert av Git. Ikke bruk syntetiske verdier i produksjon. En import uten syntetiske tillegg kan genereres med `--testprosjekter 0`.

### Import av MAKS-metadata lokalt

`scripts/importer_maks.py` leser MAKS-uttrekket med kolonnene `archiveReference`, `formType`, `tiltakstyper` og `archiveTimestamp`. Importen finner ftbid via en eksisterende tilknytning og bruker `urn:dibk:bygg:innsending-id:<archiveReference>` som `ReferanseId`. Rader uten en eksisterende tilknytning rapporteres i opptellingen. Importen avbrytes hvis den gamle referansen og URN-en tilhører ulike ftbid-er.

```sh
python3 scripts/importer_maks.py /sti/til/maks_export.csv
dotnet ef database update --project src/Ftpb.Ftbid.Infrastructure --startup-project src/Ftpb.Ftbid.Api
python3 scripts/importer_maks.py /sti/til/maks_export.csv --utfor
```

Kjør første kommando for å kontrollere treff og ta en sikkerhetskopi før skriving. Importen skriver `Typebeskrivelse`, `Tiltakstyper` og `Opprettet` i én transaksjon og kan kjøres på nytt. Oppslag og søk returnerer `Opprettet` som et UTC-tidsstempel eller `null`.

## Database og miljøer

### Engangsimport av lokal database ved dev- og test-deploy

Dev- og test-imaget inneholder `data/dev-seed/lokal.sql.gz`, et datadump fra lokal Compose-PostgreSQL.
Dumpet inneholder også de syntetiske testdataene i den lokale databasen. Det inneholder
ikke DDL, databasebrukere, passord eller EF-migrasjonshistorikk. Oppdater snapshotet ved behov:

```sh
python3 scripts/eksporter_devdata.py
```

Snapshotet må sjekkes inn sammen med kodeendringene for å være tilgjengelig i GitHub Actions.
Byggworkflowen inkluderer det i det ferdige imaget bare for dev og test. Deploy setter
`ASPNETCORE_ENVIRONMENT=Development` i dev og `ASPNETCORE_ENVIRONMENT=Test` i test,
samt `Database__ImporterDevdata=true` og `Ftbid__Gs1Prefiks=7073387` i begge miljøer.
Test-deploy setter også `Maskinporten__Aktivert=true`: Test bruker full JWT-validering
mot `https://test.maskinporten.no/`, med signatur, utløpstid, utsteder, konsument og scopes.
Importen endrer ikke autentiseringsreglene. API-et bruker sin eksisterende databaseforbindelse og
Entra-identitet; GitHub-runneren trenger ingen direkte databasetilgang.

Ved oppstart kjøres migrasjoner før dataimporten. Adresseberikelsen starter etter at importen
er fullført, og krever Matrikkel-legitimasjon i det aktuelle miljøet. Alle seks datatabeller må være tomme;
eksisterende data blir aldri slettet eller overskrevet. Import og markering i
`public.__devdata_import` gjøres i én transaksjon under samme lås som API-ets skriving.
Dumpet bevarer ID-er, relasjoner og sekvensverdier. Ved feil rulles radene tilbake;
PostgreSQL-sekvenser kan likevel være flyttet frem. Neste oppstart kan prøve igjen.
Senere oppstarter og deploys hopper over importen når markeringen finnes, også hvis
snapshotet senere endres. Et nytt snapshot er derfor ikke en synkroniseringsmekanisme.

### Engangsimport av MAKS-metadata ved dev- og test-deploy

Dev- og test-imaget inkluderer også `data/dev-seed/maks.sql.gz`. Når `Database__ImporterDevdata=true`, kjøres MAKS-importen etter EF-migrasjonene og eventuell snapshotimport. Den bruker tilknytningene i miljøets egen database for å finne ftbid. Rader uten treff hoppes over. Hvis en eldre referanse og dens URN er knyttet til ulike ftbid-er, rulles MAKS-importen tilbake.

Hvert miljø registrerer `maks-metadata-v1` i `public.__devdata_import` i samme transaksjon som oppdateringene. Dette gjør at databaser med det gamle snapshotet får MAKS-oppdateringen ved neste deploy, og at senere deploys lar endringer gjort etter importen stå. Produksjonsimaget inneholder ikke MAKS-filen.

Etter MAKS-importen lagres de unike tiltakstypene fra alle tilknytninger på hver berørt ftbid. Eksisterende prosjekttyper erstattes der tilknytningene har tiltakstyper, og prosjekter uten slike typer beholder sine verdier. Oppdateringen og dubletthashen lagres sammen med markeringen `tiltakstyper-fra-tilknytninger-v1` i én transaksjon. For å kjøre engangsoppdateringen på den lokale Compose-databasen:

```sh
docker compose build api
docker compose run --rm --no-deps api --oppdater-tiltakstyper
```

For å gjenskape den versjonerte importfilen fra det samme uttrekket:

```sh
python3 scripts/importer_maks.py /sti/til/maks_export.csv --bygg-deploydata data/dev-seed/maks.sql.gz
```

### Øvrig oppstart i dev og test

I `Development` og `Test` legger API-et til manglende kommunenumre fra SSBs kommuneinndeling
ved hver oppstart, etter migrering og eventuell dataimport. EF Core bruker samme
tabellmapping som resten av API-et.

Hvis dev eller test allerede har data uten importmarkering, avbrytes oppstarten med en tydelig feil.
Da må eksisterende data avklares før førstegangsimport; løsningen tømmer ikke databasen.
Markeringen lagres separat i hver database, slik at import i dev ikke hindrer import i test.
Importflagget avvises utenfor `Development` og `Test`, og prod-imager inneholder ikke dumpet.

`ftbid` bevarer opplysningene fra `Ftbids`, inkludert EAN, prosjektinformasjon, system og utstedelsestidspunkt. `identifikasjonsmetadata` bevarer relasjonen fra `FormWorkflowLogs`: arkivreferanse og ftbid. `eiendom` inneholder identifikasjon, bygningsnummer, bolignummer og kommunenavn per eiendom; `eiendomsadresse` inneholder de strukturerte adressene. En ftbid kan ha null eiendommer. `skjemametadata` og `kommune` inneholder nødvendige referansedata.

| ASPNETCORE_ENVIRONMENT | Maskinporten | PostgreSQL | Migrering ved oppstart | Swagger |
| --- | --- | --- | --- | --- |
| Local | Kun tokenets tilstedeværelse | Lokal standardtilkobling | Ja | Ja |
| Development | Kun tokenets tilstedeværelse | Miljøvariabel | Nei | Ja |
| Test | test.maskinporten.no, full validering | Miljøvariabel | Nei | Ja |
| Production | maskinporten.no, full validering | Miljøvariabel | Nei | Nei |

Development, Test og Production krever `ConnectionStrings__Postgres`. Ingen passord for disse miljøene ligger i konfigurasjonsfilene. Eksempel på miljøvariabler i driftsplattformen:

```text
ASPNETCORE_ENVIRONMENT=Test
ConnectionStrings__Postgres=Host=<vert>;Port=5432;Database=<database>;Username=<bruker>;Password=<hemmelighet>;SSL Mode=VerifyFull
Maskinporten__LesScope=dibk:bygg/ftbid.les
Maskinporten__EndreScope=dibk:bygg/ftbid.endre
```

API-et forutsetter HTTPS ved eksponering utenfor lokal maskin, for eksempel via en TLS-terminerende reverse proxy. Docker-imaget kjører som en bruker uten administratorrettigheter på port 8080.

Kjør migrasjoner som et eget utrullingssteg i test og produksjon, med nødvendige databaserettigheter:

```sh
dotnet run --project src/Ftpb.Ftbid.Api --no-launch-profile -- --migrer
# For publisert utgave:
dotnet Ftpb.Ftbid.Api.dll --migrer
```

### Azure PostgreSQL med Entra ID

Passordløs databaseautentisering støttes med [Microsoft.Azure.PostgreSQL.Auth](https://learn.microsoft.com/en-us/dotnet/api/overview/azure/microsoft.azure.postgresql.auth-readme?view=azure-dotnet) og `DefaultAzureCredential`. Sett følgende i kjøremiljøet:

```text
Database__BrukEntraId=true
ConnectionStrings__Postgres=Host=<server>.postgres.database.azure.com;Port=5432;Database=<database>;SSL Mode=VerifyFull
```

Tilkoblingen skal ikke inneholde `Password` eller `Passfile`. Biblioteket bestemmer brukernavn fra identitetens token og leverer nye token ved tilkobling. `SSL Mode=VerifyFull` anbefales; `Require` og `VerifyCA` godtas også. Npgsql forvalter en delt datakilde og tilkoblingspool, slik at autentiseringen ikke konfigureres på nytt for hver HTTP-forespørsel.

I Azure kan applikasjonen bruke systemtildelt managed identity. For en brukertildelt managed identity settes også `AZURE_CLIENT_ID` til identitetens klient-ID. Workload identity eller service principal kan brukes gjennom Azure Identitys standardmiljøvariabler. Se [Azure Identity](https://learn.microsoft.com/en-us/dotnet/api/overview/azure/identity-readme) for de ulike legitimasjonstypene.

PostgreSQL-serveren må ha Entra ID-autentisering og en Entra-administrator konfigurert. Applikasjonens identitet må være opprettet som databasebruker med nødvendige rettigheter. Migrasjonsidentiteten trenger dessuten rettigheter til å endre databaseskjemaet. Azure-ressurser, databasebrukere og tillatelser opprettes ikke av dette prosjektet.

Ved direkte lokal kjøring mot Azure kan utvikleren logge inn med `az login` før `dotnet run`. Rider bruker miljøvariablene i kjørekonfigurasjonen. En lokal Docker-container arver ikke vertsmaskinens Azure CLI-innlogging; den må få en tilgjengelig legitimasjon i sitt eget miljø. Prosjektets vanlige Compose-oppsett fortsetter å bruke lokal PostgreSQL med passord og `Database:BrukEntraId=false` som standard.

API-et, `--migrer` og `--importer` bruker samme oppsett. Også `dotnet ef` støtter Entra ID gjennom miljøvariablene `Database__BrukEntraId` og `ConnectionStrings__Postgres`; design-time-fabrikken leser ikke API-ets appsettings-filer. Eksempel i et miljø der legitimasjon er tilgjengelig:

```sh
export Database__BrukEntraId=true
export ConnectionStrings__Postgres='Host=<server>.postgres.database.azure.com;Database=<database>;SSL Mode=VerifyFull'
dotnet ef database update --project src/Ftpb.Ftbid.Infrastructure --startup-project src/Ftpb.Ftbid.Api
```

Ingen migrasjon av databaseskjemaet er nødvendig for å bytte autentiseringsmetode. Enhetstestene bruker syntetiske token og kontrollerer konfigurasjonen uten Azure-tilgang; et ekte Entra ID-databaseinnloggingsforsøk må verifiseres i Azure-miljøet.

Opprett nye migrasjoner med det lokale EF-verktøyet:

```sh
dotnet tool restore
dotnet ef migrations add <MigrationName> --project src/Ftpb.Ftbid.Infrastructure --startup-project src/Ftpb.Ftbid.Api --output-dir Migrations
```

Se [Npgsqls dokumentasjon for EF Core 10](https://www.npgsql.org/efcore/release-notes/10.0.html) og [ASP.NET Cores dokumentasjon for ratebegrensning](https://learn.microsoft.com/en-us/aspnet/core/performance/rate-limit?view=aspnetcore-10.0).

## Tester

Kjør bare enhetstester, uten Docker eller database:

```sh
dotnet test ftpb-ftbid-api.sln --filter 'FullyQualifiedName~Ftpb.Ftbid.Tests.Unit'
```

Hele testsuiten inkluderer HTTP-integrasjonstester med PostgreSQL:

```sh
docker compose up -d --wait postgres
dotnet test ftpb-ftbid-api.sln
```

Integrasjonstestene lager en egen `ftbid_test_<tilfeldig verdi>`-database, kjører migrasjoner og fjerner kun denne databasen etterpå. De bruker ikke den vanlige utviklingsdatabasen. Testbrukeren må kunne opprette og slette testdatabaser. Sett `FTBID_TEST_POSTGRES` for å bruke en annen lokal PostgreSQL-instans; standarden er Compose-instansen.

Testene dekker EAN-kontrollsiffer, oppretting, oppslag, tilknytning og eiendomsendringer, JSON-kontrakt, kort ftbid, flere adresser og matrikler, eksakte kombinerte matrikkelfiltre, samtidige opprettinger, prosjektnummer, tilknytning/flytting, validering, kommunegyldighet, ratebegrensning, helse, OpenAPI, autentisering og ProblemDetails med stabile regelkoder. RSA-signerte testtoken går gjennom samme JWT-validering som produksjon; feil signatur, utsteder, levetid, scopes og konsument kontrolleres. Nøkler og metadata er lokale i testene, slik at de ikke avhenger av tilgang til Digdir.

### Testdekning

Kjør fra prosjektroten for å måle dekningen med enhetstestene:

```sh
sh scripts/test-coverage.sh
```

For å inkludere integrasjonstestene, start PostgreSQL som beskrevet over og kjør `sh scripts/test-coverage.sh all`.

Hver kjøring får sin egen mappe under `artifacts/coverage/`. Åpne `html/index.html` der for å se linje- og grendekning per prosjekt og klasse. Cobertura-filen (`coverage.cobertura.xml`) ligger under `results/` i samme mappe.

Dekningen utelater den genererte Matrikkel-klienten og de genererte EF Core-filene for migrasjonsmetadata og modellsnapshot.

GitHub Actions kjører hele testsuiten med PostgreSQL ved hver pull request. Åpne **Tests and Coverage**-kjøringen og last ned `test-coverage-<forsøksnummer>` under **Artifacts** etter en vellykket kjøring. Pakk ut ZIP-filen og åpne `all.*/html/index.html`. Cobertura-filen ligger under `all.*/results/`.

## Lokal navneendring

Løsningen og prosjektmappen heter `Ftpb.Ftbid` og `ftpb-ftbid-api`. API-rutene ligger under `/api/ftbid`, JSON-feltet heter `Ftbid`, og problemutvidelsen heter `ftbidFeil`. Maskinporten-konfigurasjonen bruker `dibk:bygg/ftbid.les` og `dibk:bygg/ftbid.endre`; disse verdiene må samsvare med scopene registrert hos Digdir.

Lokal PostgreSQL bruker databasen og brukeren `ftbid`, med eget Compose-volum. Alle importerte identifikatorer, koblinger, testverdier og sekvensnummer er bevart. Tabeller, kolonner, indekser og migrasjonshistorikk er oppdatert til navnene i den nye løsningen.

En oppdatert sikkerhetskopi finnes i `data/import-v1/sikkerhetskopi-ftbid.dump`. Originale kilder og sikkerhetskopier fra tidligere import er historiske arkiver og beholder opprinnelige navn internt. De inngår ikke i aktiv kode eller konfigurasjon. Den tidligere lokale databasecontaineren er stoppet og beholdt som en ekstra kopi.

## Flytting til ftpb-ftbid-api

Alle servicefiler, lokale data og importarkiver ligger nå i denne repositoryen. Løsningsfilen heter `ftpb-ftbid-api.sln`, og .NET-prosjektene heter `Ftpb.Ftbid.Api`, `Ftpb.Ftbid.Domain`, `Ftpb.Ftbid.Application`, `Ftpb.Ftbid.Infrastructure` og `Ftpb.Ftbid.Tests`.

Målrepositoryens `develop`-gren og GitHub-remote er beholdt. Den tidligere lokale Git-historikken er bevart på grenen `historikk/ftbid-provider-service`. Flyttingen er ikke automatisk committet eller pushet.

Compose-prosjektet og API-imaget heter `ftpb-ftbid-api`. PostgreSQL-dataene er kopiert fra den stoppede databasen til volumet `ftpb-ftbid-api_ftbid-postgres`. Det opprinnelige volumet er beholdt som sikkerhetskopi. Identifikatorer, tilknytninger, adresser, matrikkelopplysninger og sekvensnummer er bevart.
