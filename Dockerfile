FROM mcr.microsoft.com/dotnet/sdk:10.0 AS bygg
WORKDIR /kilde

# Gjenbruk pakkene mellom bygg når bare kildekoden er endret.
COPY global.json Directory.Build.props NuGet.Config ./
COPY src/Ftpb.Ftbid.Api/Ftpb.Ftbid.Api.csproj src/Ftpb.Ftbid.Api/
COPY src/Ftpb.Ftbid.Application/Ftpb.Ftbid.Application.csproj src/Ftpb.Ftbid.Application/
COPY src/Ftpb.Ftbid.Domain/Ftpb.Ftbid.Domain.csproj src/Ftpb.Ftbid.Domain/
COPY src/Ftpb.Ftbid.Infrastructure/Ftpb.Ftbid.Infrastructure.csproj src/Ftpb.Ftbid.Infrastructure/
RUN dotnet restore src/Ftpb.Ftbid.Api/Ftpb.Ftbid.Api.csproj
COPY src/ src/
RUN dotnet publish src/Ftpb.Ftbid.Api/Ftpb.Ftbid.Api.csproj --no-restore -c Release -o /utdata

# Bare dev- og test-bygg tar med importdata i det ferdige imaget.
ARG INCLUDE_DEV_DATA=false
COPY data/dev-seed/lokal.sql.gz data/dev-seed/maks.sql.gz /tmp/
RUN mkdir /devdata && if [ "$INCLUDE_DEV_DATA" = "true" ]; then cp /tmp/lokal.sql.gz /tmp/maks.sql.gz /devdata/; fi

FROM ghcr.io/direktoratetforbyggkvalitet/felles-base-images/aspnetcore:10.0

COPY --from=bygg /utdata .
COPY --from=bygg /devdata ./devdata

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "Ftpb.Ftbid.Api.dll"]
