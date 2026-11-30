"""Hent et tilgangstoken fra Maskinportens testmiljø med en lokal RSA-nøkkel."""

import argparse
import base64
import json
import os
from pathlib import Path
import subprocess
import time
from urllib.error import HTTPError, URLError
from urllib.parse import urlencode
from urllib.request import Request, urlopen
from uuid import uuid4


ISSUER = "https://test.maskinporten.no/"
CLIENT_ID = "e7b675e9-acf0-4602-8fb6-d32cf4331e74"
SCOPES = {
    "les": "dibk:bygg/ftbid.les",
    "endre": "dibk:bygg/ftbid.endre",
}


def base64url(value):
    return base64.urlsafe_b64encode(value).rstrip(b"=")


def sign_grant(key_path, key_id, scope):
    issued_at = int(time.time())
    header = {"alg": "RS256", "kid": key_id}
    claims = {
        "iss": CLIENT_ID,
        "aud": ISSUER,
        "iat": issued_at,
        "exp": issued_at + 120,
        "jti": str(uuid4()),
        "scope": scope,
    }
    signing_input = b".".join(
        base64url(json.dumps(part, separators=(",", ":")).encode())
        for part in (header, claims)
    )
    signature = subprocess.run(
        ["openssl", "dgst", "-sha256", "-sign", str(key_path), "-sigopt", "rsa_padding_mode:pkcs1"],
        input=signing_input,
        stdout=subprocess.PIPE,
        check=True,
    ).stdout
    return b".".join((signing_input, base64url(signature))).decode("ascii")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--scope", choices=("les", "endre", "begge"), default="les")
    parser.add_argument("--pem-path", default=os.environ.get("MASKINPORTEN_PEM_PATH", ""))
    parser.add_argument("--kid", default=os.environ.get("MASKINPORTEN_KEY_ID", ""))
    parser.add_argument("--assertion-only", action="store_true", help="Signer lokalt uten å kontakte Maskinporten.")
    args = parser.parse_args()

    key_file = args.pem_path.strip()
    key_id = args.kid.strip()
    if not key_file or not key_id:
        parser.error("Oppgi PEM-sti og registrert kid med --pem-path og --kid eller miljøvariablene.")
    key_path = Path(key_file).expanduser().resolve()
    if not key_path.is_file():
        parser.error("MASKINPORTEN_PEM_PATH må peke på en eksisterende PEM-fil.")

    scope = " ".join(SCOPES.values()) if args.scope == "begge" else SCOPES[args.scope]
    try:
        assertion = sign_grant(key_path, key_id, scope)
    except FileNotFoundError:
        parser.exit(1, "OpenSSL må være tilgjengelig på PATH.\n")
    except subprocess.CalledProcessError:
        parser.exit(1, "Kunne ikke signere med den lokale RSA-nøkkelen.\n")

    if args.assertion_only:
        print(assertion)
        return

    form = urlencode({
        "grant_type": "urn:ietf:params:oauth:grant-type:jwt-bearer",
        "assertion": assertion,
    })
    request = Request(ISSUER + "token", data=form.encode("ascii"))
    try:
        with urlopen(request, timeout=20) as response:
            access_token = json.load(response)["access_token"]
        if not isinstance(access_token, str) or not access_token:
            raise ValueError("Tomt eller ugyldig tilgangstoken")
    except HTTPError as error:
        parser.exit(1, f"Maskinporten svarte med HTTP {error.code}. Kontroller kid, nøkkel og scope.\n")
    except (URLError, TimeoutError):
        parser.exit(1, "Kunne ikke koble til Maskinportens testmiljø.\n")
    except (KeyError, TypeError, ValueError):
        parser.exit(1, "Maskinporten svarte uten et gyldig tilgangstoken.\n")

    print(access_token)


if __name__ == "__main__":
    main()
