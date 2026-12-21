using System.Globalization;
using AIStoryBuildersV2.Shared.Media;

namespace AIStoryBuildersV2;

public partial class MainPage : ContentPage
{
	public MainPage()
	{
		InitializeComponent();
		blazorWebView.WebResourceRequested += OnWebResourceRequested;
	}

	/// <summary>
	/// Serves story media to img, audio, video and fetch from Documents\AIStoryBuildersMedia. DiskMediaStore.Resolve checks every
	/// part of the address; anything it doesn't recognise is a 404 (Docs/Architecture.md, SM §9).
	/// </summary>
	void OnWebResourceRequested(object? sender, WebViewWebResourceRequestedEventArgs e)
	{
		if (!e.Uri.AbsolutePath.StartsWith(MediaConstants.UrlPrefix, StringComparison.Ordinal)) return;
		e.Handled = true;
		var store = Handler?.MauiContext?.Services.GetService<DiskMediaStore>();
		if (e.Method != "GET" || store?.Resolve(e.Uri.AbsolutePath) is not { } found)
		{
			e.SetResponse(404, "Not Found");
			return;
		}
		try
		{
			var stream = new FileStream(found.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			var length = stream.Length;
			var headers = new Dictionary<string, string>
			{
				["Content-Type"] = found.File.ContentType,
				["Accept-Ranges"] = "bytes",
				// A file never changes: a new image is a new file.
				["Cache-Control"] = "private, max-age=31536000, immutable",
				["X-Content-Type-Options"] = "nosniff",
			};
			var range = e.Headers.FirstOrDefault(h => h.Key.Equals("Range", StringComparison.OrdinalIgnoreCase)).Value;
			if (TryRange(range, length, out var from, out var to))
			{
				headers["Content-Range"] = $"bytes {from}-{to}/{length}";
				headers["Content-Length"] = (to - from + 1).ToString(CultureInfo.InvariantCulture);
				e.SetResponse(206, "Partial Content", headers, new SliceStream(stream, from, to - from + 1));
				return;
			}
			headers["Content-Length"] = length.ToString(CultureInfo.InvariantCulture);
			e.SetResponse(200, "OK", headers, stream);
		}
		catch (IOException) { e.SetResponse(404, "Not Found"); }
	}

	/// <summary>"bytes=100-" or "bytes=100-199", which is what media elements send.</summary>
	static bool TryRange(string? header, long length, out long from, out long to)
	{
		(from, to) = (0, length - 1);
		if (header is null || !header.StartsWith("bytes=", StringComparison.Ordinal) || header.Contains(',')) return false;
		var parts = header[6..].Split('-');
		if (parts.Length != 2 || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out from)) return false;
		if (parts[1].Length > 0 && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var end)) to = Math.Min(end, length - 1);
		return from <= to;
	}
}
