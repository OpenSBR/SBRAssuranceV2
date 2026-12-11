using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml;
using SBRAssurance.Model;
using SBRAssurance.Verification;

namespace SBRAssurance.Cli
{
	/// <summary>sbrassurance-cli verify: the same checks as the app (SignatureVerifier), for one package</summary>
	public static class VerifyCommand
	{
		public static int Execute(VerifyOptions options, TextWriter output, TextWriter error)
		{
			CertificateValidationOptions certificateOptions;
			List<SignPolicy> policies;
			try
			{
				certificateOptions = CreateCertificateOptions(options);
				policies = LoadPolicies(options.SettingsFile, error);
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is CryptographicException || ex is XmlException)
			{
				error.WriteLine($"error: {ex.Message}");
				return ExitCodes.InputError;
			}

			try
			{
				using (SignedPackage package = SignedPackage.Open(options.Package))
				{
					SignatureVerificationResult result;
					using (Stream signature = package.OpenSignature())
						result = SignatureVerifier.Verify(signature, policies, package.Resolver, certificateOptions);

					VerificationReport report = VerificationReport.Create(package, result, options.RevocationMode);
					if (options.Json)
						report.WriteJson(output);
					else
						report.WriteText(output);
					return report.ExitCode;
				}
			}
			catch (SignedPackageException ex)
			{
				error.WriteLine($"error: {ex.Message}");
				return ExitCodes.InputError;
			}
			catch (Exception ex) when (ex is XmlException || ex is CryptographicException)
			{
				error.WriteLine($"error: not a valid XML signature: {ex.Message}");
				return ExitCodes.InputError;
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
			{
				error.WriteLine($"error: {ex.Message}");
				return ExitCodes.InputError;
			}
		}

		private static CertificateValidationOptions CreateCertificateOptions(VerifyOptions options)
		{
			CertificateValidationOptions certificateOptions = new CertificateValidationOptions { RevocationMode = options.RevocationMode };
			if (options.TrustRoots.Count > 0)
			{
				certificateOptions.TrustedRoots = new X509Certificate2Collection();
				foreach (string file in options.TrustRoots)
					certificateOptions.TrustedRoots.Add(X509CertificateLoader.LoadCertificateFromFile(file));
			}
			foreach (string file in options.ExtraCertificates)
				certificateOptions.ExtraCertificates.Add(X509CertificateLoader.LoadCertificateFromFile(file));
			return certificateOptions;
		}

		/// <summary>Pinned policies from Settings.xml; a policy that can't be used is reported and left out, as in the app</summary>
		private static List<SignPolicy> LoadPolicies(string? settingsFile, TextWriter error)
		{
			Settings settings = settingsFile != null ? Settings.Load(settingsFile) : Settings.Load();
			List<SignPolicy> policies = new List<SignPolicy>();
			foreach (SignPolicyReference reference in settings.SignaturePolicies)
			{
				try
				{
					policies.Add(SignPolicy.Load(reference, settings.PreferredLanguage));
				}
				catch (SignPolicyException ex)
				{
					error.WriteLine($"warning: signature policy not used: {ex.Message}");
				}
			}
			return policies;
		}
	}
}
