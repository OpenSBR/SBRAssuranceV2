Current version: 2.0 (.NET 10). The .NET Framework version is [SBRAssurance](https://github.com/OpenSBR/SBRAssurance).

# Versions
- **This repository (SBRAssuranceV2):** the library, the desktop tool and a command line tool on .NET 10. New development (PKIoverheid G4, XAdES B-LTA) happens here.
- **[SBRAssurance](https://github.com/OpenSBR/SBRAssurance):** the .NET Framework 4.8 version of the library and the desktop tool, which receives security and compatibility fixes.

Version 2.0 contains the fixes of SBRAssurance 1.3; [tests/KNOWN-BUGS.md](tests/KNOWN-BUGS.md) describes them. One difference matters for filings: the signing time is written in UTC with a "Z" (for example `2026-12-10T12:00:00Z`), where the .NET Framework version writes local time without a timezone, as filed signatures carry it. Acceptance of the "Z" format by the receiving parties (KVK, Digipoort) has not been confirmed yet; until it is, use the .NET Framework version for filings.

# Introduction
Standard Business Reporting is a Dutch program, which applies technical and semantical standards to reduce the administrative burden for businesses.
Key components of SBR are the reporting standard XBRL, system-to-system filing and a public-private partnership.

To be able to provide assurance on annual reports, the standard SBR Assurance was created. SBR Assurance specifies a detached signature, based on C14N and XAdES to be able to verify the origin and authenticity of annual reports and assurance reports.

This GIT contains a library for the creation and verification of detached signature with a digital PKI certificate.

# Getting Started
This .NET solution contains the following projects:
1. A library for the creation and verification of detached signatures
2. A simple user interface for the creation and verification of detached signatures.
3. A command line tool for the verification of signed packages (`sbrassurance-cli`).

# Build and Test
The library can be used as a standard .NET project.

The user interface can be built and run as a desktop tool.

Only certificates issued by a valid trusted root can be selected to create a signature. Test signing is still possible by creating a self-signed certificate chain. Since this involves adding a certificate to the trusted root certificate store, extensive knowledge on the subject is advised.
The requirements for these test certificates are:
- A self-signed root certificate, placed in the "Trusted Root Certification Authorities" store of the current user
- A document signing certificate, created with the aforementioned root certificate, placed in the "Personal" store with:
  - "Non-Repudiation" included in key usage
  - RSA-SHA256 signature algorithm

The Microsoft utility CertReq can be used to create both certificates.

# Command line verification
`sbrassurance-cli` verifies a signed package without the user interface, e.g. in a script or a build pipeline:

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
The user interface should be considered a proof of concept and has minimal error handling. It has been made to support v1.0 of the Dutch SBR signature policy specifically and some assumptions have been made based on this.

This project has a number of limitations and architecture choices:
- .NET 10 (the user interface requires Windows)
- .NET limitations:
  - The XMLDSig filter transform implemented in the library is built on default .NET components and therefore limited to XPath 1.0
  - Certain XPath filters result in incorrect output due to a bug in the .NET framework; a workaround is included in the library
  - Documents signed with an XPath filter transform set are canonicalized in quadratic time by .NET, so very large documents (tens of megabytes and more) are slow with those sets; the "Generic XML" set (the default) is not affected

Limitations and assumptions specific to the user interface:
- Fixed signature algorithm of RSA-SHA256
- Fixed hash algorithm of SHA256

# Contribute
OpenSBR encourages coders, enthousiasts and software vendors to contribute to the OpenSBR project. We appreciate improvements to code, extensions, new projects and functionality and other contributions.
Check [http://opensbr.org/](http://opensbr.org/) for more information on how to contribute.
