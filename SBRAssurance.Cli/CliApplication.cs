using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace SBRAssurance.Cli
{
	/// <summary>Process exit codes; stable, so scripts and pipelines can rely on them</summary>
	public static class ExitCodes
	{
		/// <summary>Signature, documents, policy and certificate are valid</summary>
		public const int Valid = 0;
		/// <summary>The signature, a document or the policy is invalid</summary>
		public const int Invalid = 1;
		/// <summary>Signature valid, but the certificate is invalid (chain, validity period) or revoked</summary>
		public const int CertificateInvalid = 2;
		/// <summary>Signature valid and certificate otherwise valid, but its revocation status could not be checked</summary>
		public const int RevocationUnknown = 3;
		/// <summary>The input can't be verified: not found, no signature, not a valid XML signature, unreadable options files</summary>
		public const int InputError = 4;
		/// <summary>Invalid command line</summary>
		public const int Usage = 64;
	}

	public static class CliApplication
	{
		/// <summary>Run the tool; output and error are parameters so it can be tested in-process</summary>
		public static int Run(string[] args, TextWriter output, TextWriter error)
		{
			if (args.Length == 0)
			{
				WriteUsage(error);
				return ExitCodes.Usage;
			}

			switch (args[0])
			{
				case "verify":
					if (args.Skip(1).Any(x => x == "-h" || x == "--help"))
					{
						WriteUsage(output);
						return ExitCodes.Valid;
					}
					if (!VerifyOptions.TryParse(args.Skip(1).ToArray(), out VerifyOptions? options, out string? message))
					{
						error.WriteLine($"error: {message}");
						error.WriteLine();
						WriteUsage(error);
						return ExitCodes.Usage;
					}
					return VerifyCommand.Execute(options!, output, error);

				case "-h":
				case "--help":
				case "help":
					WriteUsage(output);
					return ExitCodes.Valid;

				case "--version":
					output.WriteLine(typeof(CliApplication).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown");
					return ExitCodes.Valid;

				default:
					error.WriteLine($"error: unknown command '{args[0]}'");
					error.WriteLine();
					WriteUsage(error);
					return ExitCodes.Usage;
			}
		}

		private static void WriteUsage(TextWriter writer)
		{
			writer.WriteLine("Usage: sbrassurance-cli verify <package> [options]");
			writer.WriteLine();
			writer.WriteLine("Verifies an SBR Assurance signature (XAdES, detached) and the documents it covers.");
			writer.WriteLine();
			writer.WriteLine("<package>  A folder or zip file with the documents and one signature file, or the signature file");
			writer.WriteLine("           itself (documents in the same folder).");
			writer.WriteLine();
			writer.WriteLine("Options:");
			writer.WriteLine("  --json                  Write the result as JSON");
			writer.WriteLine("  --revocation <mode>     online (default): check CRL/OCSP; offline: cached revocation data only;");
			writer.WriteLine("                          none: don't check revocation");
			writer.WriteLine("  --no-revocation         Same as --revocation none");
			writer.WriteLine("  --trust-root <file>     Trust only this root certificate (repeatable) instead of the Windows");
			writer.WriteLine("                          trust store, e.g. a private root such as PKIoverheid G4");
			writer.WriteLine("  --extra-cert <file>     Intermediate certificate for chain building (repeatable); never trusted");
			writer.WriteLine("  --settings <file>       Settings file with the pinned signature policies (default: Settings.xml");
			writer.WriteLine("                          next to the tool)");
			writer.WriteLine("  -h, --help              Show this help");
			writer.WriteLine("  --version               Show the version");
			writer.WriteLine();
			writer.WriteLine("Exit codes:");
			writer.WriteLine("  0  valid");
			writer.WriteLine("  1  signature, document or policy invalid");
			writer.WriteLine("  2  signature valid, certificate invalid or revoked");
			writer.WriteLine("  3  signature valid, certificate revocation status unknown");
			writer.WriteLine("  4  input error (not found, no signature, not a valid signature file)");
			writer.WriteLine(" 64  invalid command line");
			writer.WriteLine();
			writer.WriteLine("The certificate is validated at the current time: without a trusted timestamp, the signing time");
			writer.WriteLine("in the signature is only the signer's claim.");
		}
	}
}
