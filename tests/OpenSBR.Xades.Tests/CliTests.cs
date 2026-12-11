using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Text.Json;
using OpenSBR.Xades.Tests.Infrastructure;
using SBRAssurance.Cli;
using SBRAssurance.Verification;
using Xunit;

namespace OpenSBR.Xades.Tests;

/// <summary>
/// sbrassurance-cli, run in-process, and SignedPackage (folder, zip, signature file; names from the signature stay inside).
/// The test root is passed with --trust-root; it is never installed.
/// </summary>
public sealed class CliTests : IDisposable
{
    private readonly string _tempDirectory = Path.Combine(Path.GetTempPath(), "OpenSBR.Xades.Tests", Guid.NewGuid().ToString("N"));

    public CliTests()
    {
        Directory.CreateDirectory(_tempDirectory);
    }

    public void Dispose()
    {
        Directory.Delete(_tempDirectory, recursive: true);
    }

    [Fact]
    public void Verify_ValidFolder_TrustedTestRoot_NoRevocation_IsValid()
    {
        string package = CreatePackage();

        CliResult result = Run("verify", package, "--no-revocation", "--trust-root", RootCa, "--extra-cert", IssuingCa);

        Assert.Equal(ExitCodes.Valid, result.ExitCode);
        Assert.Contains("Result:    VALID (exit code 0)", result.Output);
        Assert.Contains("CN=Test Signer A", result.Output);
        Assert.Equal(string.Empty, result.Error);
    }

    [Fact]
    public void Verify_SignatureFilePath_IsValid()
    {
        string package = CreatePackage();

        CliResult result = Run("verify", Path.Combine(package, "signature.xml"), "--no-revocation", "--trust-root", RootCa, "--extra-cert", IssuingCa);

        Assert.Equal(ExitCodes.Valid, result.ExitCode);
    }

    [Fact]
    public void Verify_Zip_IsValid()
    {
        string package = CreatePackage();
        string zip = Path.Combine(_tempDirectory, "package.zip");
        ZipFile.CreateFromDirectory(package, zip);

        CliResult result = Run("verify", zip, "--no-revocation", "--trust-root", RootCa, "--extra-cert", IssuingCa);

        Assert.Equal(ExitCodes.Valid, result.ExitCode);
    }

    [Fact]
    public void Verify_Json_HasDocumentsAndCertificate()
    {
        string package = CreatePackage();

        CliResult result = Run("verify", package, "--json", "--no-revocation", "--trust-root", RootCa, "--extra-cert", IssuingCa);

        Assert.Equal(ExitCodes.Valid, result.ExitCode);
        using (JsonDocument json = JsonDocument.Parse(result.Output))
        {
            JsonElement root = json.RootElement;
            Assert.True(root.GetProperty("valid").GetBoolean());
            Assert.Equal("signature.xml", root.GetProperty("signatureFile").GetString());
            Assert.Equal("2026-12-10T12:00:00Z", root.GetProperty("signature").GetProperty("signingTime").GetString());
            Assert.Equal(Baseline.PolicyIdV2, root.GetProperty("policy").GetProperty("id").GetString());
            Assert.Equal(new[] { "instance.xbrl", "plain.xml" }, root.GetProperty("documents").EnumerateArray().Select(x => x.GetProperty("name").GetString()));
            Assert.Equal("valid", root.GetProperty("certificate").GetProperty("status").GetString());
            Assert.Equal("none", root.GetProperty("certificate").GetProperty("revocationMode").GetString());
        }
    }

    [Fact]
    public void Verify_ChangedDocument_IsInvalid()
    {
        string package = CreatePackage();
        string instance = Path.Combine(package, "instance.xbrl");
        File.WriteAllText(instance, File.ReadAllText(instance).Replace(">1250000<", ">1250001<"));

        CliResult result = Run("verify", package, "--no-revocation", "--trust-root", RootCa, "--extra-cert", IssuingCa);

        Assert.Equal(ExitCodes.Invalid, result.ExitCode);
        Assert.Contains("INVALID: DOCUMENT CHANGED OR MISSING", result.Output);
        Assert.Contains("INVALID  instance.xbrl", result.Output);
    }

    [Fact]
    public void Verify_ExtraFileInPackage_IsReportedAsNotCovered()
    {
        string package = CreatePackage();
        File.WriteAllText(Path.Combine(package, "extra.txt"), "not signed");

        CliResult result = Run("verify", package, "--json", "--no-revocation", "--trust-root", RootCa, "--extra-cert", IssuingCa);

        using (JsonDocument json = JsonDocument.Parse(result.Output))
            Assert.Equal(new[] { "extra.txt" }, json.RootElement.GetProperty("unsignedFiles").EnumerateArray().Select(x => x.GetString()));
    }

    /// <summary>Default: online revocation. The test certificates have no CRL/OCSP information.</summary>
    [Fact]
    public void Verify_DefaultRevocation_TestCertificate_IsRevocationUnknown()
    {
        string package = CreatePackage();

        CliResult result = Run("verify", package, "--trust-root", RootCa, "--extra-cert", IssuingCa);

        Assert.Equal(ExitCodes.RevocationUnknown, result.ExitCode);
    }

    /// <summary>Without --trust-root the Windows trust store is used, which doesn't contain the test root.</summary>
    [Fact]
    public void Verify_SystemTrust_TestRoot_IsCertificateInvalid()
    {
        string package = CreatePackage();

        CliResult result = Run("verify", package, "--no-revocation", "--extra-cert", IssuingCa);

        Assert.Equal(ExitCodes.CertificateInvalid, result.ExitCode);
        Assert.Contains("SIGNATURE VALID, CERTIFICATE INVALID", result.Output);
    }

    /// <summary>
    /// A signature that names "../secret.xml": the file exists next to the package with exactly the signed content, so it
    /// would verify if it were opened. The package only opens files inside itself.
    /// </summary>
    [Fact]
    public void Verify_DocumentNameOutsidePackage_IsNotOpened()
    {
        string package = Directory.CreateDirectory(Path.Combine(_tempDirectory, "package")).FullName;
        byte[] content = File.ReadAllBytes(TestPaths.Document("plain.xml"));
        File.WriteAllBytes(Path.Combine(_tempDirectory, "secret.xml"), content);

        InMemoryDocuments documents = new InMemoryDocuments().Set("../secret.xml", content);
        XadesFile file = new XadesFile("../secret.xml", null, SignedXml.XmlDsigSHA256Url) { CommitmentTypeId = Baseline.CommitmentIntegrityOfObject };
        using (X509Certificate2 certificate = TestCertificates.LoadWithPrivateKey(TestCertificates.SignerA))
            File.WriteAllBytes(Path.Combine(package, "signature.xml"), BaselineSigner.Sign(certificate, Baseline.LoadPolicyV2(), new[] { file }, documents.Resolve));

        CliResult result = Run("verify", package, "--json", "--no-revocation", "--trust-root", RootCa, "--extra-cert", IssuingCa);

        Assert.Equal(ExitCodes.Invalid, result.ExitCode);
        using (JsonDocument json = JsonDocument.Parse(result.Output))
        {
            JsonElement document = Assert.Single(json.RootElement.GetProperty("documents").EnumerateArray());
            Assert.Equal("../secret.xml", document.GetProperty("name").GetString());
            Assert.False(document.GetProperty("valid").GetBoolean());
        }
    }

    [Theory]
    [InlineData("../secret.xml")]
    [InlineData("C:\\Windows\\win.ini")]
    [InlineData("\\\\server\\share\\x.xml")]
    [InlineData("/etc/passwd")]
    [InlineData("missing.xml")]
    public void OpenDocument_UnsafeOrMissingName_IsNull(string name)
    {
        string package = CreatePackage();

        using (SignedPackage signedPackage = SignedPackage.Open(package))
            Assert.Null(signedPackage.OpenDocument(name));
    }

    [Fact]
    public void Open_SignatureInSubfolderOfZip_ResolvesDocumentsRelativeToIt()
    {
        string package = CreatePackage();
        string zip = Path.Combine(_tempDirectory, "package.zip");
        using (ZipArchive archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            foreach (string file in Directory.GetFiles(package))
                archive.CreateEntryFromFile(file, "set/" + Path.GetFileName(file));

        using (SignedPackage signedPackage = SignedPackage.Open(zip))
        {
            Assert.Equal("set/signature.xml", signedPackage.SignatureName);
            using (Stream stream = signedPackage.OpenDocument("plain.xml")!)
                Assert.NotNull(stream);
        }
    }

    [Fact]
    public void Verify_MissingPath_IsInputError()
    {
        CliResult result = Run("verify", Path.Combine(_tempDirectory, "does-not-exist"));

        Assert.Equal(ExitCodes.InputError, result.ExitCode);
        Assert.StartsWith("error: Not found", result.Error);
    }

    [Fact]
    public void Verify_FolderWithoutSignature_IsInputError()
    {
        File.WriteAllText(Path.Combine(_tempDirectory, "a.xml"), "<a/>");

        CliResult result = Run("verify", _tempDirectory);

        Assert.Equal(ExitCodes.InputError, result.ExitCode);
        Assert.Contains("No XML signature found", result.Error);
    }

    [Fact]
    public void Verify_FolderWithTwoSignatures_IsInputError()
    {
        string package = CreatePackage();
        File.Copy(Path.Combine(package, "signature.xml"), Path.Combine(package, "copy.xml"));

        CliResult result = Run("verify", package);

        Assert.Equal(ExitCodes.InputError, result.ExitCode);
        Assert.Contains("More than one XML signature", result.Error);
    }

    [Fact]
    public void Verify_FileThatIsNotASignature_IsInputError()
    {
        string file = Path.Combine(_tempDirectory, "a.xml");
        File.WriteAllText(file, "<a/>");

        CliResult result = Run("verify", file);

        Assert.Equal(ExitCodes.InputError, result.ExitCode);
    }

    [Fact]
    public void Verify_UnreadableTrustRoot_IsInputError()
    {
        string package = CreatePackage();

        CliResult result = Run("verify", package, "--trust-root", Path.Combine(_tempDirectory, "missing.cer"));

        Assert.Equal(ExitCodes.InputError, result.ExitCode);
    }

    public static TheoryData<string[]> InvalidCommandLines => new TheoryData<string[]>
    {
        Array.Empty<string>(),
        new[] { "unknown" },
        new[] { "verify" },
        new[] { "verify", "a", "b" },
        new[] { "verify", "a", "--unknown" },
        new[] { "verify", "a", "--revocation", "sometimes" },
        new[] { "verify", "a", "--trust-root" },
    };

    [Theory]
    [MemberData(nameof(InvalidCommandLines))]
    public void InvalidCommandLine_IsUsageError(string[] args)
    {
        CliResult result = Run(args);

        Assert.Equal(ExitCodes.Usage, result.ExitCode);
        Assert.Contains("Usage: sbrassurance-cli verify", result.Error);
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("help")]
    public void Help_WritesUsage(string arg)
    {
        CliResult result = Run(arg);

        Assert.Equal(ExitCodes.Valid, result.ExitCode);
        Assert.Contains("Exit codes:", result.Output);
    }

    private static string RootCa => Path.Combine(TestPaths.CertificatesDirectory, TestCertificates.RootCa + ".cer");

    private static string IssuingCa => Path.Combine(TestPaths.CertificatesDirectory, TestCertificates.IssuingCa + ".cer");

    /// <summary>instance.xbrl and plain.xml with signature.xml (Test Signer A), as the app writes a folder</summary>
    private string CreatePackage()
    {
        string package = Directory.CreateDirectory(Path.Combine(_tempDirectory, "package")).FullName;
        foreach (string name in new[] { "instance.xbrl", "plain.xml" })
            File.Copy(TestPaths.Document(name), Path.Combine(package, name));

        InMemoryDocuments documents = InMemoryDocuments.FromTestData("instance.xbrl", "plain.xml");
        XadesFile[] files =
        {
            new XadesFile("instance.xbrl", null, SignedXml.XmlDsigSHA256Url) { CommitmentTypeId = Baseline.CommitmentExpressOpinion },
            new XadesFile("plain.xml", null, SignedXml.XmlDsigSHA256Url) { CommitmentTypeId = Baseline.CommitmentIntegrityOfObject },
        };
        using (X509Certificate2 certificate = TestCertificates.LoadWithPrivateKey(TestCertificates.SignerA))
            File.WriteAllBytes(Path.Combine(package, "signature.xml"), BaselineSigner.Sign(certificate, Baseline.LoadPolicyV2(), files, documents.Resolve));
        return package;
    }

    private static CliResult Run(params string[] args)
    {
        using (StringWriter output = new StringWriter())
        using (StringWriter error = new StringWriter())
        {
            int exitCode = CliApplication.Run(args, output, error);
            return new CliResult(exitCode, output.ToString(), error.ToString());
        }
    }

    private sealed record CliResult(int ExitCode, string Output, string Error);
}
