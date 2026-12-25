using System.Net;
using System.Net.Http.Headers;
using AIStoryBuildersV2.Shared.Settings;

namespace AIStoryBuildersV2.Shared.Media;

/// <param name="Error">null on success. Safe to show: provider keys are redacted.</param>
/// <param name="Stops">The whole job should stop, because the next call would fail the same way.</param>
public sealed record MediaReply(byte[] Body, HttpStatusCode? Status, string? Error, bool Refused = false, bool Stops = false)
{
    public bool Ok => Error is null;
}

/// <summary>
/// Sends media requests. Paid calls are never retried, except HTTP 429, which is refused before work starts (SM15).
/// It has its own HttpClient without a timeout: the shared one gives up after 5 minutes on MAUI and 100 seconds in the
/// browser, possibly after the provider has charged.
/// </summary>
public sealed class MediaHttp(HttpClient http, Func<TimeSpan, CancellationToken, Task>? delay = null)
{
    readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;

    public static MediaHttp Create() => new(new HttpClient { Timeout = Timeout.InfiniteTimeSpan });

    /// <param name="create">Builds the request with a path relative to the provider's host. Called again only after a 429.</param>
    public async Task<MediaReply> SendAsync(MediaProvider provider, string key, Func<HttpRequestMessage> create, CancellationToken ct, bool isBrowser = false)
    {
        var host = MediaCatalog.BaseAddress(provider);
        for (var waits = 0; ; waits++)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromMinutes(MediaConstants.RequestTimeoutMinutes));
            try
            {
                using var request = create();
                request.RequestUri = new Uri(host, request.RequestUri!);
                // The key travels only to its own provider's host, and only in a header.
                if (request.RequestUri.Host != host.Host) throw new InvalidOperationException("The provider returned an address on another host.");
                Authorize(request, provider, key);
                using var response = await http.SendAsync(request, timeout.Token);
                var body = await response.Content.ReadAsByteArrayAsync(timeout.Token);
                if (response.IsSuccessStatusCode) return new(body, response.StatusCode, null);

                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    if (waits >= MediaConstants.Max429Waits)
                        return new([], response.StatusCode, "The provider is limiting requests. Wait a little, then run it again.", Stops: true);
                    var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5 * (waits + 1));
                    await _delay(TimeSpan.FromSeconds(Math.Clamp(wait.TotalSeconds, 1, MediaConstants.MaxRetryAfterSeconds)), ct);
                    continue;
                }
                return Failure(response.StatusCode, body);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (OperationCanceledException)
            {
                return new([], null, "The provider took too long. It may still have charged you.");
            }
            catch (HttpRequestException ex)
            {
                return new([], null, AppSettingsService.DescribeError(ex, host.Host, isBrowser));
            }
        }
    }

    /// <summary>Gets a finished file from the address a provider gave. It can be on any host, so no key is sent.</summary>
    public async Task<MediaReply> DownloadAsync(Uri address, CancellationToken ct)
    {
        if (address.Scheme != Uri.UriSchemeHttps) return new([], null, "The provider returned an address that isn't secure.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(MediaConstants.RequestTimeoutMinutes));
        try
        {
            using var response = await http.GetAsync(address, timeout.Token);
            return response.IsSuccessStatusCode ? new(await response.Content.ReadAsByteArrayAsync(timeout.Token), response.StatusCode, null)
                : new([], response.StatusCode, $"The finished file couldn't be downloaded ({(int)response.StatusCode}).");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        // The address holds a signature, so it is never quoted.
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException) { return new([], null, "The finished file couldn't be downloaded."); }
    }

    static MediaReply Failure(HttpStatusCode status, byte[] body)
    {
        var text = System.Text.Encoding.UTF8.GetString(body, 0, Math.Min(body.Length, 4000));
        // The reason tells a wrong key from a right one without permission for this.
        // Google answers 400 to a wrong key.
        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden || (status == HttpStatusCode.BadRequest && text.Contains("API key not valid", StringComparison.OrdinalIgnoreCase)))
            return new([], status, $"The provider rejected the API key ({(int)status}){Reason(text)} Check the key in Settings.", Stops: true);
        if (text.Contains("moderation", StringComparison.OrdinalIgnoreCase) || text.Contains("safety", StringComparison.OrdinalIgnoreCase)
            || text.Contains("content_policy", StringComparison.OrdinalIgnoreCase))
            return new([], status, "The provider declined this request.", Refused: true);
        return new([], status, $"The provider returned an error ({(int)status}){Reason(text)}");
    }

    /// <summary>The provider's own message, redacted and shortened. It can quote a model name, never the prompt's key.</summary>
    static string Reason(string body)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(body);
            var root = doc.RootElement;
            foreach (var name in (string[])["error", "detail"])
            {
                if (root.ValueKind != System.Text.Json.JsonValueKind.Object || !root.TryGetProperty(name, out var e)) continue;
                var message = e.ValueKind == System.Text.Json.JsonValueKind.Object && e.TryGetProperty("message", out var m) ? m.ToString() : e.ToString();
                message = AppSettingsService.Redact(message);
                return ": " + (message.Length > 200 ? message[..200] + "…" : message);
            }
        }
        catch (System.Text.Json.JsonException) { }
        return ".";
    }

    static void Authorize(HttpRequestMessage request, MediaProvider provider, string key)
    {
        switch (provider)
        {
            case MediaProvider.OpenAI: request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key); break;
            case MediaProvider.ElevenLabs: request.Headers.TryAddWithoutValidation("xi-api-key", key); break;
            // No Api-Revision header: Google refuses it from web pages, which blocked every call the browser app made.
            case MediaProvider.GoogleAI: request.Headers.TryAddWithoutValidation("x-goog-api-key", key); break;
        }
    }
}
