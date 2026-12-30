using Ftpb.Ftbid.Domain.Referansedata;

namespace Ftpb.Ftbid.Domain.Errors.Exceptions;

public sealed class UgyldigRapportreferanseException() : ValidationException(
    $"ReferanseId må ha formen {Rapportreferanse.Prefiks}<rapporttype>:<rapport-id>. Bruk små bokstaver, sifre og eventuelt bindestrek i rapporttypen.",
    Feilkode.V0074);
