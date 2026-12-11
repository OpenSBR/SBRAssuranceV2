Current version: 2.1 (.NET 10). The .NET Framework version is [SBRAssurance](https://github.com/OpenSBR/SBRAssurance).

# SBR Assurance

Standard Business Reporting (SBR) is a Dutch program that applies technical and semantic standards to reduce the administrative burden for businesses. Its key components are the reporting standard XBRL, system-to-system filing and a public-private partnership.

SBR Assurance specifies a detached signature, based on C14N and XAdES, with which an auditor or accountant signs an annual report and the auditor's report. Anyone receiving them can verify their origin and integrity.

This repository contains:

1. **OpenSBR.Xades**: a library that creates and checks detached XAdES signatures with a PKI certificate.
2. **SBRAssurance**: a desktop tool (Windows) for signing and checking.
3. **sbrassurance-cli**: a command line tool that checks signed packages, for scripts and pipelines.

# Versions

- **This repository (SBRAssuranceV2):** the library, the desktop tool and the command line tool on .NET 10. New development (PKIoverheid G4, XAdES B-LTA) happens here.
- **[SBRAssurance](https://github.com/OpenSBR/SBRAssurance):** the .NET Framework 4.8 version of the library and the desktop tool, which receives security and compatibility fixes.

Version 2.1 contains the fixes of SBRAssurance 1.4 ([CHANGELOG](CHANGELOG.md)). One difference matters for filings: the signing time is written in UTC with a "Z" (for example `2026-12-10T12:00:00Z`), where the .NET Framework version writes local time without a timezone, as filed signatures carry it. Acceptance of the "Z" format by the receiving parties (KVK, Digipoort) has not been confirmed yet; until it is, use the .NET Framework version for filings.

# Documentation

| Document | For |
|---|---|
| [SBR Assurance signatures explained](docs/sbr-signatures.md) | Accountants, auditors and reporting staff: the policy, commitment types, transform sets, and what a check does and doesn't verify. |
| [Using the library](docs/library.md) | Developers who sign or check from their own code. |
| [Architecture](docs/architecture.md) | Maintainers: how signing and checking work, and the .NET defects the library works around. |
| [CONTRIBUTING](CONTRIBUTING.md) | Building, testing, golden files and releases. |
| [SECURITY](SECURITY.md) | Reporting a vulnerability. |
| [Known bugs](tests/KNOWN-BUGS.md) | Bugs found in the 2026 code review, fixed and open. |

# Getting started

Requires the .NET 10 SDK; the desktop tool requires Windows.

```
dotnet build SBRAssurance.slnx
dotnet test SBRAssurance.slnx
dotnet run --project SBRAssurance
```

The desktop tool signs with a certificate from the Windows certificate store (CurrentUser\My) that has the non-repudiation key usage and chains to a trusted root, such as a PKIoverheid certificate. For trying it out without a real certificate, see the test certificates in [tests/TestCertificates](tests/TestCertificates/README.md); use a dedicated test machine for that, because it involves trusting a test root.

## Command line verification

`sbrassurance-cli` verifies a signed package without the user interface:

```
dotnet build SBRAssurance.Cli -c Release
sbrassurance-cli verify "C:\Filings\2025 annual report"     # folder with the documents and the signature
sbrassurance-cli verify package.zip --json                   # zip file, JSON output
sbrassurance-cli verify signature.xml --trust-root root.cer --no-revocation
```

The package is a folder or zip file with the documents and exactly one signature file, or the signature file itself. Only files inside the package are read; a document name in the signature that points outside it (`../x.xml`, an absolute path) is reported as invalid. Files in the package that the signature does not cover are listed.

Signature policies are pinned in `Settings.xml` (policy file and digest); the policy is never downloaded. By default the certificate chain is validated against the Windows trust store with an online revocation check. `--trust-root` replaces the trust store with the given root certificates, for example a private root.

Exit codes: `0` valid, `1` signature, document or policy invalid, `2` certificate invalid or revoked, `3` revocation status unknown, `4` input error, `64` invalid command line. Run `sbrassurance-cli --help` for all options.

The certificate is validated at the current time: without a trusted timestamp, the signing time in the signature is only the signer's claim.

# Limitations

- The desktop tool is a reference implementation with basic error handling. It supports version 2.0 of the Dutch SBR signature policy, signs with RSA-SHA256 and uses SHA-256 for document digests.
- The XPath Filter 2.0 transform in the library is built on .NET components and therefore limited to XPath 1.0 expressions.
- .NET canonicalizes documents signed with the "Remove DocumentAdoption and e-mail (intersect)" transform set in quadratic time, so very large documents (tens of megabytes and more) are slow with that set. The "Generic XML" set (the default) and the subtract set are not affected.
- The library works around several defects in .NET's XML signature implementation and uses reflection on its internals; see [docs/architecture.md](docs/architecture.md).
- The tool does not check that the signer certificate is a PKIoverheid certificate for document signing, or that the signer is a registered auditor; see [what a check does not verify](docs/sbr-signatures.md#what-a-check-does-not-verify).

# Contribute

OpenSBR encourages coders, enthusiasts and software vendors to contribute: improvements to code, extensions, new functionality and documentation. See [CONTRIBUTING.md](CONTRIBUTING.md) and [http://opensbr.org/](http://opensbr.org/).

# License

See [LICENSE](LICENSE).
