using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography.Xml;
using System.Xml;
using OpenSBR.Xades;

namespace SBRAssurance.Verification
{
	/// <summary>
	/// The input is not a package that can be verified: not found, no signature, or more than one.
	/// </summary>
	public sealed class SignedPackageException : Exception
	{
		public SignedPackageException(string message)
			: base(message)
		{ }

		public SignedPackageException(string message, Exception innerException)
			: base(message, innerException)
		{ }
	}

	/// <summary>
	/// A signed set as the app writes it: a folder or zip file with the documents and one signature file, or the signature
	/// file itself (documents in the same folder).
	///
	/// The signature names the documents it covers. Those names are untrusted: <see cref="OpenDocument"/> only opens
	/// files inside the package, so a signature can't make the verifier read "../../secret.txt" or an absolute path.
	/// </summary>
	public sealed class SignedPackage : IDisposable
	{
		private readonly string _directory;
		private readonly ZipArchive _zip;
		private readonly string _signatureDirectory;

		private SignedPackage(string source, string directory, ZipArchive zip, IReadOnlyList<string> fileNames, string signatureName)
		{
			Source = source;
			_directory = directory;
			_zip = zip;
			FileNames = fileNames;
			SignatureName = signatureName;
			int slash = signatureName.LastIndexOf('/');
			_signatureDirectory = slash >= 0 ? signatureName.Substring(0, slash + 1) : string.Empty;
		}

		/// <summary>The path that was opened</summary>
		public string Source { get; }

		/// <summary>All files in the package, relative, with '/' separators</summary>
		public IReadOnlyList<string> FileNames { get; }

		/// <summary>The signature file, relative to the package, with '/' separators</summary>
		public string SignatureName { get; }

		/// <summary>
		/// Open a folder, a zip file or a signature file.
		/// </summary>
		/// <exception cref="SignedPackageException">Not found, no signature, more than one signature, or an unreadable zip</exception>
		public static SignedPackage Open(string path)
		{
			if (string.IsNullOrWhiteSpace(path))
				throw new SignedPackageException("No package given");
			string fullPath = Path.GetFullPath(path);

			if (Directory.Exists(fullPath))
				return OpenDirectory(fullPath, fullPath, signatureName: null);

			if (!File.Exists(fullPath))
				throw new SignedPackageException($"Not found: {path}");

			if (fullPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
				return OpenZip(fullPath);

			// a signature file: the documents are in the same folder
			using (FileStream stream = File.OpenRead(fullPath))
				if (!IsSignature(stream))
					throw new SignedPackageException($"Not an XML signature: {path}");
			return OpenDirectory(fullPath, Path.GetDirectoryName(fullPath), Path.GetFileName(fullPath));
		}

		private static SignedPackage OpenDirectory(string source, string directory, string signatureName)
		{
			List<string> fileNames = Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
				.Select(x => Path.GetRelativePath(directory, x).Replace('\\', '/'))
				.OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
				.ToList();

			if (signatureName == null)
				signatureName = FindSignature(fileNames, name =>
				{
					using (FileStream stream = File.OpenRead(Path.Combine(directory, name)))
						return IsSignature(stream);
				}, source);
			return new SignedPackage(source, directory, null, fileNames.AsReadOnly(), signatureName);
		}

		private static SignedPackage OpenZip(string path)
		{
			ZipArchive zip;
			try
			{
				zip = ZipFile.OpenRead(path);
			}
			catch (InvalidDataException ex)
			{
				throw new SignedPackageException($"Not a valid zip file: {path}", ex);
			}

			bool opened = false;
			try
			{
				List<string> fileNames = zip.Entries
					.Where(x => !x.FullName.EndsWith("/", StringComparison.Ordinal))
					.Select(x => x.FullName)
					.OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
					.ToList();
				string signatureName = FindSignature(fileNames, name =>
				{
					using (Stream stream = zip.GetEntry(name).Open())
						return IsSignature(stream);
				}, path);
				SignedPackage package = new SignedPackage(path, null, zip, fileNames.AsReadOnly(), signatureName);
				opened = true;
				return package;
			}
			finally
			{
				// the package owns the archive once it's created; otherwise close it here
				if (!opened)
					zip.Dispose();
			}
		}

		/// <summary>Exactly one .xml file whose root element is ds:Signature</summary>
		private static string FindSignature(IEnumerable<string> fileNames, Func<string, bool> isSignature, string source)
		{
			List<string> signatures = fileNames.Where(x => x.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).Where(isSignature).ToList();
			if (signatures.Count == 0)
				throw new SignedPackageException($"No XML signature found in {source}");
			if (signatures.Count > 1)
				throw new SignedPackageException($"More than one XML signature in {source} ({string.Join(", ", signatures)}); pass the signature file itself");
			return signatures[0];
		}

		/// <summary>Reads only up to the root element; no DTD, no resolver</summary>
		private static bool IsSignature(Stream stream)
		{
			XmlReaderSettings settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
			try
			{
				using (XmlReader reader = XmlReader.Create(stream, settings))
					return reader.MoveToContent() == XmlNodeType.Element && reader.LocalName == "Signature" && reader.NamespaceURI == SignedXml.XmlDsigNamespaceUrl;
			}
			catch (XmlException)
			{
				return false;
			}
		}

		/// <summary>Open the signature file</summary>
		public Stream OpenSignature()
		{
			return OpenEntry(SignatureName);
		}

		/// <summary>
		/// Open a document named in the signature, relative to the signature file. Null if it isn't in the package or if
		/// the name is not a safe relative path (absolute, drive, "..", ...): such a name is never opened.
		/// </summary>
		public Stream OpenDocument(string name)
		{
			string normalized;
			try
			{
				normalized = SignedFileSet.ValidateName(name);
			}
			catch (InvalidOperationException)
			{
				return null;
			}

			string entryName = _signatureDirectory + normalized;
			if (!FileNames.Contains(entryName, StringComparer.Ordinal))
				return null;
			return OpenEntry(entryName);
		}

		/// <summary>
		/// Files in the package that are neither the signature nor one of the given document names (as named in the
		/// signature, relative to it): present, but not covered by the signature.
		/// </summary>
		public IReadOnlyList<string> GetUnsignedFiles(IEnumerable<string> documentNames)
		{
			HashSet<string> covered = new HashSet<string>(StringComparer.Ordinal) { SignatureName };
			foreach (string name in documentNames)
				covered.Add(_signatureDirectory + name.Replace('\\', '/'));
			return FileNames.Where(x => !covered.Contains(x)).ToList().AsReadOnly();
		}

		/// <summary>Resolver for XadesSignature and SignatureVerifier</summary>
		public XadesSignature.UriResolver Resolver
		{
			get { return OpenDocument; }
		}

		private Stream OpenEntry(string entryName)
		{
			if (_zip == null)
			{
				string file = Path.GetFullPath(Path.Combine(_directory, entryName));
				string root = _directory.EndsWith(Path.DirectorySeparatorChar) ? _directory : _directory + Path.DirectorySeparatorChar;
				if (!file.StartsWith(root, StringComparison.OrdinalIgnoreCase))
					return null;
				return File.OpenRead(file);
			}

			// copied: entry streams of one archive can't be used concurrently or after the archive is closed
			ZipArchiveEntry entry = _zip.GetEntry(entryName);
			if (entry == null)
				return null;
			MemoryStream copy = new MemoryStream();
			using (Stream entryStream = entry.Open())
				entryStream.CopyTo(copy);
			copy.Position = 0;
			return copy;
		}

		public void Dispose()
		{
			_zip?.Dispose();
		}
	}
}
