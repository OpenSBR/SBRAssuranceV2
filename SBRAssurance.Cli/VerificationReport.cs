using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;
using SBRAssurance.Verification;

namespace SBRAssurance.Cli
{
	public sealed record SignatureReport(bool Valid, bool SignedInfo, bool SigningCertificate, bool SignedProperties, string? SigningTime, bool SigningTimeHasTimezone);

	public sealed record PolicyReport(string? Id, bool Valid);

	public sealed record DocumentReport(string Name, string? CommitmentType, bool Valid);

	public sealed record CertificateReport(
		string Subject,
		string Issuer,
		string SerialNumber,
		DateTime NotBefore,
		DateTime NotAfter,
		string Sha256Thumbprint,
		CertificateStatus Status,
		string RevocationMode,
		string? Error,
		string? CaSubject);

	/// <summary>The verification result as the tool reports it (text or JSON)</summary>
	public sealed record VerificationReport(
		string Package,
		string SignatureFile,
		int ExitCode,
		string Result,
		SignatureReport Signature,
		PolicyReport Policy,
		IReadOnlyList<DocumentReport> Documents,
		IReadOnlyList<string> UnsignedFiles,
		CertificateReport? Certificate)
	{
		private static readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions
		{
			WriteIndented = true,
			PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
			Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
		};

		public bool Valid => ExitCode == ExitCodes.Valid;

		public static VerificationReport Create(SignedPackage package, SignatureVerificationResult result, X509RevocationMode revocationMode)
		{
			int exitCode = DetermineExitCode(result);
			DateTime signingTime = result.SigningTime;

			CertificateReport? certificate = null;
			if (result.Certificate != null && result.CertificateValidation != null)
			{
				X509Certificate2 cert = result.Certificate;
				certificate = new CertificateReport(
					cert.Subject,
					cert.Issuer,
					cert.SerialNumber,
					cert.NotBefore.ToUniversalTime(),
					cert.NotAfter.ToUniversalTime(),
					cert.GetCertHashString(HashAlgorithmName.SHA256),
					result.CertificateValidation.Status,
					DescribeRevocationMode(revocationMode),
					result.CertificateValidation.Error,
					result.CertificateValidation.CaCertificate?.Subject);
			}

			return new VerificationReport(
				package.Source,
				package.SignatureName,
				exitCode,
				DescribeResult(exitCode, result),
				new SignatureReport(
					result.SignatureIsValid,
					result.ValidSignedInfo,
					result.ValidSigningCertificate,
					result.ValidSignedProperties,
					signingTime.Ticks == 0 ? null : XmlConvert.ToString(signingTime, XmlDateTimeSerializationMode.RoundtripKind),
					signingTime.Kind == DateTimeKind.Utc),
				new PolicyReport(result.PolicyId, result.PolicyIsValid),
				result.Files.Select(x => new DocumentReport(x.Name, x.CommitmentTypeId, x.IsValid)).ToList(),
				package.GetUnsignedFiles(result.Files.Select(x => x.Name)),
				certificate);
		}

		private static int DetermineExitCode(SignatureVerificationResult result)
		{
			if (!result.SignatureIsValid || !result.PolicyIsValid || result.CertificateValidation == null)
				return ExitCodes.Invalid;
			switch (result.CertificateValidation.Status)
			{
				case CertificateStatus.Valid:
					return ExitCodes.Valid;
				case CertificateStatus.RevocationUnknown:
					return ExitCodes.RevocationUnknown;
				default:
					return ExitCodes.CertificateInvalid;
			}
		}

		private static string DescribeResult(int exitCode, SignatureVerificationResult result)
		{
			switch (exitCode)
			{
				case ExitCodes.Valid:
					return "VALID";
				case ExitCodes.RevocationUnknown:
					return "SIGNATURE VALID, REVOCATION UNKNOWN";
				case ExitCodes.CertificateInvalid:
					return result.CertificateValidation?.Status == CertificateStatus.Revoked ? "SIGNATURE VALID, CERTIFICATE REVOKED" : "SIGNATURE VALID, CERTIFICATE INVALID";
				default:
					if (!result.SignatureFileIsValid)
						return "INVALID SIGNATURE";
					if (result.Files.Any(x => !x.IsValid))
						return "INVALID: DOCUMENT CHANGED OR MISSING";
					return result.PolicyIsValid ? "INVALID" : "INVALID: UNKNOWN OR CHANGED SIGNATURE POLICY";
			}
		}

		private static string DescribeRevocationMode(X509RevocationMode mode)
		{
			switch (mode)
			{
				case X509RevocationMode.Online:
					return "online";
				case X509RevocationMode.Offline:
					return "offline";
				default:
					return "none";
			}
		}

		public void WriteJson(TextWriter writer)
		{
			writer.WriteLine(JsonSerializer.Serialize(this, _jsonOptions));
		}

		public void WriteText(TextWriter writer)
		{
			writer.WriteLine($"Package:   {Package}");
			writer.WriteLine($"Signature: {SignatureFile}");
			writer.WriteLine($"Result:    {Result} (exit code {ExitCode})");
			writer.WriteLine();

			writer.WriteLine($"Signature              {Mark(Signature.Valid)}");
			writer.WriteLine($"  SignedInfo           {Mark(Signature.SignedInfo)}");
			writer.WriteLine($"  Signing certificate  {Mark(Signature.SigningCertificate)}");
			writer.WriteLine($"  Signed properties    {Mark(Signature.SignedProperties)}");
			if (Signature.SigningTime != null)
				writer.WriteLine($"  Signing time         {Signature.SigningTime}{(Signature.SigningTimeHasTimezone ? "" : " (no timezone)")}, claimed by the signer");
			writer.WriteLine($"Policy                 {Mark(Policy.Valid)}  {Policy.Id ?? "(none)"}");

			writer.WriteLine("Documents");
			foreach (DocumentReport document in Documents)
			{
				writer.WriteLine($"  {Mark(document.Valid),-8} {document.Name}");
				if (document.CommitmentType != null)
					writer.WriteLine($"           {document.CommitmentType}");
			}
			if (UnsignedFiles.Count > 0)
			{
				writer.WriteLine("Not covered by the signature");
				foreach (string file in UnsignedFiles)
					writer.WriteLine($"  {file}");
			}

			if (Certificate == null)
			{
				writer.WriteLine("Certificate            (none: no certificate verifies the signature and matches SigningCertificate)");
				return;
			}
			writer.WriteLine($"Certificate            {DescribeStatus(Certificate.Status)}");
			writer.WriteLine($"  Subject              {Certificate.Subject}");
			writer.WriteLine($"  Issuer               {Certificate.Issuer}");
			writer.WriteLine($"  Serial number        {Certificate.SerialNumber}");
			writer.WriteLine($"  Valid                {Certificate.NotBefore.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} .. {Certificate.NotAfter.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");
			writer.WriteLine($"  SHA-256              {Certificate.Sha256Thumbprint}");
			writer.WriteLine($"  Root CA              {Certificate.CaSubject ?? "(none)"}");
			writer.WriteLine($"  Revocation check     {Certificate.RevocationMode}");
			if (Certificate.Error != null)
				writer.WriteLine($"  Problem              {Certificate.Error}");
		}

		private static string Mark(bool valid)
		{
			return valid ? "valid" : "INVALID";
		}

		private static string DescribeStatus(CertificateStatus status)
		{
			switch (status)
			{
				case CertificateStatus.Valid:
					return "valid";
				case CertificateStatus.Revoked:
					return "REVOKED";
				case CertificateStatus.RevocationUnknown:
					return "revocation unknown";
				default:
					return "INVALID";
			}
		}
	}
}
