using System.Collections.Generic;
using System.Windows;

namespace SBRAssurance
{
	/// <summary>
	/// WPF-specific helper, kept in the app when Utils moved to SBRAssurance.Core.
	/// </summary>
	public static class DragDropExtensions
	{
		public static IEnumerable<string> GetFiles(this DragEventArgs e)
		{
			if (e.Data != null)
			{
				string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
				if (files != null)
				{
					foreach (string file in files)
						yield return file;
					yield break;
				}
				string uri = e.Data.GetData(DataFormats.StringFormat) as string;
				if (uri != null)
					yield return uri;
			}
		}
	}
}
