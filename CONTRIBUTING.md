# Contributing

Contributions are welcome: bug reports, fixes, tests and documentation. Report security problems privately, as described in [SECURITY.md](SECURITY.md), not in a public issue.

## Requirements

- .NET 10 SDK
- Windows for the desktop tool (`SBRAssurance`, WPF). The library, `SBRAssurance.Core`, the command line tool and the tests are plain .NET 10 projects; they are developed and tested on Windows.

## Build and test

```
dotnet build SBRAssurance.slnx
dotnet test SBRAssurance.slnx
```

The tests change nothing on the machine: they don't install certificates, and they validate certificate chains against the test root given explicitly. The test certificates have no revocation URLs, so no network access is needed.

## Test layout

| Folder | Contents |
|---|---|
| `tests/OpenSBR.Xades.Tests` | All tests, one project. |
| `tests/OpenSBR.Xades.Tests/Golden` | Golden signatures (`*.signature.xml`) and readable summaries (`*.summary.txt`). |
| `tests/TestData` | Documents and policies the tests sign and check. |
| `tests/TestCertificates` | Test-only certificate hierarchy with private keys; see its [README](tests/TestCertificates/README.md). |
| `tests/KNOWN-BUGS.md` | Bugs found in the code review, with the tests that cover them. |

### Golden files

The golden-file tests sign fixed documents with a fixed test key and a fixed signing time, and compare the result byte for byte with the files in `Golden`. RSA PKCS#1 v1.5 signatures are deterministic, so any difference means the signature format changed.

A change that alters a golden file changes what the library writes, and may break compatibility with receiving parties. If the change is intended, regenerate the files and review the diff:

```
OPENSBR_UPDATE_GOLDEN=1 dotnet test SBRAssurance.slnx      (PowerShell: $env:OPENSBR_UPDATE_GOLDEN=1)
git diff tests/OpenSBR.Xades.Tests/Golden
```

Explain every golden-file change in the pull request.

### Known-bug tests

A test marked `[KnownBugFact("Bnn")]` describes the correct behaviour for an open bug in `tests/KNOWN-BUGS.md`. These tests are skipped by default, so the build stays green. To run them:

```
OPENSBR_RUN_KNOWN_BUGS=1 dotnet test SBRAssurance.slnx
```

When you fix a bug, change its test to a normal `[Fact]` and move the bug to the "Fixed" section of `KNOWN-BUGS.md`.

### Test certificates

Never use the test certificates for anything but tests, and never install the test root in a trusted store on a machine used for real signing: the private keys are public. Never commit a real certificate, a real signed package or a document of a real company.

## Code

- Follow the style of the surrounding code. Use explicit types instead of `var`.
- Catch specific exceptions; no empty `catch` blocks.
- New public members get XML documentation comments.
- Every change to signing or checking needs a test, and a negative test where a check could be bypassed.
- The library must stay free of user interface code, settings and file system access: the caller supplies streams through the resolver.
- Avoid new reflection on `System.Security.Cryptography.Xml` internals. If there is no other way, document it in [docs/architecture.md](docs/architecture.md#reflection) and cover it with a test.

## Pull requests

- One topic per pull request.
- `dotnet build` without warnings and `dotnet test` green.
- Update [CHANGELOG.md](CHANGELOG.md) under "Unreleased", and the documentation in `docs` if behaviour changes.

## Releases

1. Set the version in the `.csproj` files of the library, Core, the desktop tool and the command line tool.
2. Move the "Unreleased" entries in `CHANGELOG.md` to the new version.
3. Check that the golden files are unchanged, or that every change is explained.
4. Tag the release (`v2.1.0`).

The .NET Framework version of the tool lives in [SBRAssurance](https://github.com/OpenSBR/SBRAssurance). A security fix usually applies to both repositories.
