# Changelog

All notable changes to SBRAssuranceV2. The history of the .NET Framework version (1.x) is in the [SBRAssurance](https://github.com/OpenSBR/SBRAssurance/blob/master/CHANGELOG.md) repository.

## 2.1 (2026-12-11)

### Documentation
- New: [architecture](docs/architecture.md), [using the library](docs/library.md), [SBR Assurance signatures explained](docs/sbr-signatures.md), [CONTRIBUTING](CONTRIBUTING.md), [SECURITY](SECURITY.md) and this changelog.
- XML documentation comments for the public API of the library.
- Corrected the comment on `XadesSignature.XadesReferenceType`: the value is the one ETSI TS 101 903 v1.3.2 mandates, not a deviation from the standard.
- The library build writes its XML documentation file (`OpenSBR.Xades.xml`), so the comments show up in IntelliSense.

### Fixed
- Issue #3: documents with the "Remove DocumentAdoption and e-mail (subtract, remove whitespace)" transform set are canonicalized in linear instead of quadratic time. A generated 20 MB XBRL instance is signed in 4 s and checked in 3 s (before: hours); 150 MB in 22 s and 27 s. Signatures and digests are unchanged. When the filtered node-set keeps the parent of every node, `XmlDsigFilterTransform` returns a pruned copy of the document instead of the node-set; tests compare both paths octet for octet.

### Changed
- `XmlDsigFilterTransform(string[], XmlDSigFilterType[], …)` throws `ArgumentException` instead of `Exception` when the arrays differ in length.
- `XmlDsigFilterTransform.GetOutput()` can return an `XmlDocument` (see above); `GetOutput(typeof(XmlNodeList))` still returns the node-set, and `OutputTypes` lists both.

### Known issues
- The "Remove DocumentAdoption and e-mail (intersect)" transform set is still slow for very large documents: its node-set leaves out the root element, which a pruned copy can't express.

## 2.0 (2026-12-11)

First version on .NET 10, as a new repository. Contains all fixes of SBRAssurance 1.3.

### Added
- `sbrassurance-cli verify`: checks a signed folder, zip file or signature file without the user interface, with text or JSON output and exit codes for scripts.
- `SBRAssurance.Core`: settings, pinned policies, signed packages, certificate validation and `SignatureVerifier`, shared by the desktop tool and the command line tool.

### Changed
- Library, Core and command line tool target .NET 10; the desktop tool targets .NET 10 on Windows.
- The signing time is written in UTC with a `Z` (`2026-12-10T12:00:00Z`). Version 1.x writes local time without a timezone. Acceptance of the `Z` format by KVK and Digipoort has not been confirmed yet.
- Transforms are created through `XmlDsigTransforms.Create`, because `CryptoConfig` on .NET 10 doesn't create the C14N transforms.
- The solution file is `SBRAssurance.slnx`.

### Fixed (also in SBRAssurance 1.2 to 1.3)
- Security and robustness fixes B01 to B10, described in [tests/KNOWN-BUGS.md](tests/KNOWN-BUGS.md): signer certificate binding, revocation checking, no file or URL access without a resolver, pinned policies, culture-independent signing time, safe output names, DTDs rejected, thread-safe digests.
- Issue #2: signatures written with indentation or line breaks verify.

### Known issues
- B11: the namespace context of a filter XPath is taken only from the `XPath` element itself.
- Issue #3: filter transform sets are slow for very large documents.
