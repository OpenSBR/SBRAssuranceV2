using System.Collections.Generic;
using System.Security.Cryptography.X509Certificates;

namespace SBRAssurance.Cli
{
	/// <summary>Options of the verify command</summary>
	public sealed class VerifyOptions
	{
		private VerifyOptions(string package)
		{
			Package = package;
		}

		public string Package { get; }
		public bool Json { get; private set; }
		public X509RevocationMode RevocationMode { get; private set; } = X509RevocationMode.Online;
		public List<string> TrustRoots { get; } = new List<string>();
		public List<string> ExtraCertificates { get; } = new List<string>();
		public string? SettingsFile { get; private set; }

		public static bool TryParse(string[] args, out VerifyOptions? options, out string? message)
		{
			options = null;
			message = null;
			string? package = null;
			bool json = false;
			X509RevocationMode revocationMode = X509RevocationMode.Online;
			List<string> trustRoots = new List<string>();
			List<string> extraCertificates = new List<string>();
			string? settingsFile = null;

			for (int i = 0; i < args.Length; i++)
			{
				string arg = args[i];
				switch (arg)
				{
					case "--json":
						json = true;
						break;
					case "--no-revocation":
						revocationMode = X509RevocationMode.NoCheck;
						break;
					case "--revocation":
						if (!TryValue(args, ref i, arg, out string? mode, out message))
							return false;
						switch (mode)
						{
							case "online":
								revocationMode = X509RevocationMode.Online;
								break;
							case "offline":
								revocationMode = X509RevocationMode.Offline;
								break;
							case "none":
								revocationMode = X509RevocationMode.NoCheck;
								break;
							default:
								message = $"--revocation must be online, offline or none, not '{mode}'";
								return false;
						}
						break;
					case "--trust-root":
						if (!TryValue(args, ref i, arg, out string? root, out message))
							return false;
						trustRoots.Add(root!);
						break;
					case "--extra-cert":
						if (!TryValue(args, ref i, arg, out string? extra, out message))
							return false;
						extraCertificates.Add(extra!);
						break;
					case "--settings":
						if (!TryValue(args, ref i, arg, out settingsFile, out message))
							return false;
						break;
					default:
						if (arg.StartsWith("-", System.StringComparison.Ordinal))
						{
							message = $"unknown option '{arg}'";
							return false;
						}
						if (package != null)
						{
							message = $"more than one package given ('{package}', '{arg}')";
							return false;
						}
						package = arg;
						break;
				}
			}

			if (package == null)
			{
				message = "no package given";
				return false;
			}

			options = new VerifyOptions(package) { Json = json, RevocationMode = revocationMode, SettingsFile = settingsFile };
			options.TrustRoots.AddRange(trustRoots);
			options.ExtraCertificates.AddRange(extraCertificates);
			return true;
		}

		private static bool TryValue(string[] args, ref int index, string option, out string? value, out string? message)
		{
			if (index + 1 >= args.Length || args[index + 1].StartsWith("--", System.StringComparison.Ordinal))
			{
				value = null;
				message = $"{option} needs a value";
				return false;
			}
			index++;
			value = args[index];
			message = null;
			return true;
		}
	}
}
