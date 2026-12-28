# Windows code signing

The Windows workflow supports Authenticode signing when a trusted code-signing certificate is configured. Without the certificate, the build still runs and clearly reports that its executable and installer are unsigned.

## Configure repository secrets

In the GitHub repository, open **Settings → Secrets and variables → Actions → New repository secret** and add:

- `WINDOWS_CODESIGN_CERT_BASE64`: the Base64-encoded bytes of the code-signing certificate in PFX format.
- `WINDOWS_CODESIGN_CERT_PASSWORD`: the PFX password.

Use a certificate issued by a trusted code-signing certificate authority for the publisher identity of Unbinder. A self-signed certificate will not establish public publisher trust and is not a substitute for a trusted certificate.

To create the Base64 value locally from a PFX file in PowerShell:

```powershell
[Convert]::ToBase64String([IO.File]::ReadAllBytes("path\to\certificate.pfx"))
```

Copy the output directly into the GitHub secret. Never commit the PFX file, its password, or the Base64 value to the repository, and do not paste them into issues or chat.

## What the workflow signs and verifies

When both secrets are present, the workflow signs and verifies:

- `Unbinder.exe` before the portable ZIP and installer are created.
- `Unbinder-Setup.exe` after Inno Setup creates it.

Both signatures use SHA-256 file digests and an RFC 3161 timestamp. The workflow then calculates the installer checksum after signing.

## Malware scanning

Before uploading artifacts, the workflow updates Microsoft Defender signatures and runs custom scans over the unpacked application and release output. If Defender is disabled, a scan fails, or a threat is detected, the workflow fails before uploading release artifacts.

A clean scan is one security check, not a guarantee that software is malware-free. SHA-256 checksums establish file integrity; they do not establish safety. Code signing establishes publisher identity and file integrity; it does not certify that software is harmless.
