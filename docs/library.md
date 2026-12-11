# Using the library

For developers who want to create or check SBR Assurance signatures from their own .NET code. [architecture.md](architecture.md) explains how the library works inside.

There are two levels:

- **`OpenSBR.Xades`**: creates and checks the XAdES signature itself. You supply the policy digest, the transforms and a resolver that opens the documents.
- **`SBRAssurance.Core`**: adds what the desktop tool and the command line tool use: settings with transform sets, pinned signature policies, signed packages (folder or zip) and certificate validation. Most integrations want this level for checking.

## Checking a signed package

```csharp
using SBRAssurance;
using SBRAssurance.Model;
using SBRAssurance.Verification;

Settings settings = Settings.Load();     // Settings.xml next to the application
List<SignPolicy> policies = settings.SignaturePolicies
    .Select(reference => SignPolicy.Load(reference, settings.PreferredLanguage))     // throws SignPolicyException if the pinned digest doesn't match
    .ToList();

using SignedPackage package = SignedPackage.Open(@"C:\Filings\2025 annual report");   // folder, zip file or signature file
SignatureVerificationResult result;
using (Stream signature = package.OpenSignature())
    result = SignatureVerifier.Verify(signature, policies, package.Resolver, certificateOptions: null);

bool valid = result.SignatureIsValid
    && result.PolicyIsValid
    && result.CertificateValidation?.Status == CertificateStatus.Valid;

foreach (FileVerificationResult file in result.Files)
    Console.WriteLine($"{file.Name}: {(file.IsValid ? "valid" : "INVALID")} ({file.CommitmentTypeId})");

IReadOnlyList<string> unsigned = package.GetUnsignedFiles(result.Files.Select(x => x.Name));
```

`SignatureVerificationResult` separates the checks, so a caller can report exactly what failed:

| Property | Meaning |
|---|---|
| `SignatureIsValid` | Signature file and every referenced document are valid. |
| `SignatureFileIsValid` | `ValidSignedInfo`, `ValidSigningCertificate` and `ValidSignedProperties` together; documents not included. |
| `Files` | Per document: name as in the signature, commitment type, valid or not. |
| `PolicyIsValid` | The policy is one of the given policies and the signature's policy digest matches it. |
| `CertificateValidation` | `Valid`, `Invalid`, `Revoked` or `RevocationUnknown`, with the chain status flags. Null when no certificate verified the signature. |
| `SigningTime` | The time the signer's computer claimed. Not proven: there is no trusted timestamp. |

`SignedPackage.Resolver` opens only files inside the package. A document name in the signature that points outside it (`../x.xml`, an absolute path, a URL) is reported as invalid.

### Certificate options

`CertificateValidationOptions` defaults to the Windows trust store, an online revocation check (CRL/OCSP) for the signer and intermediate certificates, a 15-second retrieval timeout and validation at the current time.

```csharp
CertificateValidationOptions options = new CertificateValidationOptions
{
    TrustedRoots = new X509Certificate2Collection(X509CertificateLoader.LoadCertificateFromFile("root.cer")),   // replaces the trust store
    RevocationMode = X509RevocationMode.Online,
};
```

Use `TrustedRoots` for a root that isn't in the Windows trust store, such as a test root or a private hierarchy. `ExtraCertificates` adds intermediates for chain building; certificates from the signature's KeyInfo are added automatically. Neither makes a certificate trusted.

The certificate is validated at the current time on purpose: without a trusted timestamp, the signing time is only the signer's claim. Setting `VerificationTime` to the signing time would let a signer backdate a signature made with an expired or revoked certificate.

## Creating a signature

```csharp
using OpenSBR.Xades;
using SBRAssurance;
using SBRAssurance.Model;

Settings settings = Settings.Load();
SignPolicy policy = SignPolicy.Load(settings.SignaturePolicies[0], settings.PreferredLanguage);
TransformSet genericXml = settings.TransformSets.Single(x => x.Name == "Generic XML");

XadesSignature signature = new XadesSignature();
signature.SignatureProperties.PolicyId = policy.Id;
signature.SignatureProperties.PolicyTransformChain = policy.TransformChain;
signature.SignatureProperties.PolicyDigestMethod = policy.PolicyDigest;     // the digest algorithm URI the policy prescribes
signature.SignatureProperties.PolicyDigest = policy.Digest;

XadesFile report = new XadesFile("report.xbrl", genericXml.TransformChain, SignedXml.XmlDsigSHA256Url)
{
    CommitmentTypeId = "urn:sbr:signature-policy:proof-of-integrity-of-the-object-for-which-the-practitioner-expresses-an-opinion",
};
signature.Files.Add(report);

string folder = @"C:\Filings\2025 annual report";
using Stream output = signature.CreateSignature(certificate, uri => File.OpenRead(Path.Combine(folder, uri)));
using FileStream file = File.Create(Path.Combine(folder, "signature.xml"));
output.CopyTo(file);
```

- `certificate` must have an RSA private key. The desktop tool offers certificates from the CurrentUser\My store with the non-repudiation key usage (`Utils.GetCertificates`).
- `SigningTime` defaults to the current time and is written in UTC with a `Z`.
- `CreateSignature` throws `InvalidOperationException` when no policy digest is set: the library never downloads a policy.
- The resolver receives the document name exactly as given to `XadesFile` and must return a readable stream. The library disposes the streams after signing. The resolver above trusts its input; when names come from outside, check them first (`SignedFileSet.ValidateName`).
- Document names are relative URIs. Keep the signature file in the same folder as the documents, as the desktop tool does.

## Checking with the library only

```csharp
using Stream stream = File.OpenRead("signature.xml");
XadesSignature signature = new XadesSignature(stream);
bool valid = signature.CheckSignature(out X509Certificate2 certificate, uri => OpenFromMyPackage(uri));
byte[] policyDigest = signature.SignatureProperties.PolicyDigest;     // compare with your pinned policy digest
```

`CheckSignature` checks cryptography only: `SignedInfo`, the signer certificate binding, the signed properties and each document digest. It doesn't validate the certificate chain or the policy; do that yourself, or use `SignatureVerifier`.

Without a resolver, every document is reported invalid: the library never opens a URI from a signature on its own.

## Thread safety

- A `XadesSignature` instance is not thread-safe; use one instance per thread.
- Transform chains, transform sets and policies can be shared between threads: every digest calculation works on its own copy of the chain.
- `SignatureVerifier.Verify` has no user interface dependencies and can run on a background thread, as long as the resolver can.
- The static constructor of `XadesSignature` registers two transforms with `CryptoConfig` for the whole process (see [architecture.md](architecture.md#transform-registration)).

## Changes for code written against version 1.1.1

| Change | What to do |
|---|---|
| `UpdateHash(string)` and `CheckDigest(string)` (download a policy by URL) are removed. | Pass a stream of a policy you obtained and checked yourself, or set `PolicyDigest`. |
| `CreateSignature` throws when no policy digest is set. | Set `PolicyDigest` or call `UpdateHash(Stream)`. |
| `CheckSignature` without a resolver no longer opens files or URLs named in the signature. | Pass a resolver. |
| A bare `RSAKeyValue` in KeyInfo no longer verifies a signature; the signer certificate must match `SigningCertificate`. | Nothing, unless you created such signatures. |
| `SigningTime` is written in UTC with `Z` (version 2.0). Version 1.x writes local time without a timezone. | See the note in the [README](../README.md) about acceptance by receiving parties. |
| Signature files with a DTD are rejected. | Nothing for signatures this library writes. |
