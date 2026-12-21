using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace DeliveryBot.Editor
{
    /// <summary>
    /// Fetches an OSM extract from the Overpass API like scripts/fetch_osm.py (generic User-Agent, 300 s per request).
    /// The public servers are often at capacity (HTTP 429/502/503/504), so busy answers, network errors and timeouts are
    /// retried with exponential backoff, rotating through the main server and public mirrors, for up to
    /// <see cref="TotalSeconds"/>. The request runs on the thread pool, so the Editor stays responsive. Only the query is
    /// sent, nothing about the user.
    /// </summary>
    public static class OverpassClient
    {
        public const string Url = "https://overpass-api.de/api/interpreter";
        /// <summary>Tried in turn: the main server, then public mirrors (same Overpass API, independently run).</summary>
        public static readonly string[] Servers =
        {
            Url,
            "https://overpass.private.coffee/api/interpreter",
            "https://overpass.kumi.systems/api/interpreter",
        };
        public const string UserAgent = "delivery-bot-sim-osm-fetch";
        public const int TimeoutSeconds = 300;
        public const int TotalSeconds = 900;
        private static readonly int[] BackoffSeconds = { 5, 10, 20, 40, 60 };

        private static readonly HttpClient Http = CreateClient();
        private static volatile string s_Progress = "";

        /// <summary>What the running fetch is doing (server, attempt, waiting), for the progress bar.</summary>
        public static string Progress => s_Progress;

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
            return client;
        }

        /// <summary>
        /// POSTs <paramref name="query"/> (form field "data") and returns the response body. Faults with an
        /// <see cref="InvalidOperationException"/> for a non-retryable HTTP error or when every attempt failed (the last
        /// error, shortened); cancels with <see cref="OperationCanceledException"/> when <paramref name="cancellation"/> fires.
        /// </summary>
        public static Task<string> FetchAsync(string query, CancellationToken cancellation)
        {
            return Task.Run(() => FetchWithRetry(query, cancellation), cancellation);
        }

        private static async Task<string> FetchWithRetry(string query, CancellationToken cancellation)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(TotalSeconds);
            string lastError = null;
            for (int attempt = 0; ; attempt++)
            {
                string url = Servers[attempt % Servers.Length];
                string host = new Uri(url).Host;
                s_Progress = $"{host}, attempt {attempt + 1}";
                try
                {
                    return await FetchOnce(url, query, cancellation).ConfigureAwait(false);
                }
                catch (RetryableException e)
                {
                    lastError = e.Message;
                }

                int wait = BackoffSeconds[Math.Min(attempt, BackoffSeconds.Length - 1)];
                if (DateTime.UtcNow.AddSeconds(wait) >= deadline)
                    throw new InvalidOperationException(
                        $"Overpass is busy, gave up after {attempt + 1} attempts ({TotalSeconds / 60} min). Last error: {lastError} " +
                        "Try again later.");
                for (int left = wait; left > 0; left--)
                {
                    s_Progress = $"{host} busy ({lastError}); retrying in {left} s (attempt {attempt + 2})";
                    await Task.Delay(1000, cancellation).ConfigureAwait(false);
                }
            }
        }

        private static async Task<string> FetchOnce(string url, string query, CancellationToken cancellation)
        {
            string host = new Uri(url).Host;
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(TimeoutSeconds));
                try
                {
                    using (var content = new FormUrlEncodedContent(new[] { new KeyValuePair<string, string>("data", query) }))
                    using (HttpResponseMessage response = await Http.PostAsync(url, content, timeout.Token).ConfigureAwait(false))
                    {
                        string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (response.IsSuccessStatusCode)
                        {
                            // A server-side runtime error (database missing, out of memory, rate limit) comes as an
                            // HTML page with HTTP 200 instead of JSON: treat it like a busy server.
                            string trimmed = body.TrimStart();
                            if (trimmed.StartsWith("{")) return body;
                            throw new RetryableException($"{host} returned an error page ({ErrorText(body)})");
                        }
                        int code = (int)response.StatusCode;
                        string message = $"HTTP {code} {response.ReasonPhrase} from {host}";
                        if (code == 429 || code == 502 || code == 503 || code == 504)
                            throw new RetryableException(message);
                        throw new InvalidOperationException(message + ": " + Shorten(body));
                    }
                }
                catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
                {
                    throw new RetryableException($"no answer from {host} within {TimeoutSeconds} s");
                }
                catch (HttpRequestException e)
                {
                    throw new RetryableException($"cannot reach {host}: {e.Message}");
                }
            }
        }

        /// <summary>The first non-empty lines of an error body without markdown markers, at most 200 characters.</summary>
        private static string Shorten(string body)
        {
            var parts = new List<string>();
            foreach (string raw in (body ?? "").Split('\n'))
            {
                string line = raw.Trim().TrimStart('#').Trim();
                if (line.Length > 0) parts.Add(line);
                if (parts.Count == 2) break;
            }
            string text = string.Join(" ", parts);
            return text.Length > 200 ? text.Substring(0, 200) + "…" : text;
        }

        /// <summary>The "Error: ..." text of an Overpass HTML error page, or the shortened body.</summary>
        private static string ErrorText(string body)
        {
            int i = body.IndexOf("</strong>:", StringComparison.Ordinal);
            if (i >= 0)
            {
                int end = body.IndexOf("</p>", i, StringComparison.Ordinal);
                string text = body.Substring(i + 10, (end > i ? end : body.Length) - i - 10).Trim();
                return text.Length > 160 ? text.Substring(0, 160) + "…" : text;
            }
            return Shorten(body);
        }

        private sealed class RetryableException : Exception
        {
            public RetryableException(string message) : base(message) { }
        }
    }
}
