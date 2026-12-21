using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace DeliveryBot.Editor
{
    /// <summary>
    /// Fetches an OSM extract from the Overpass API like scripts/fetch_osm.py (same URL, generic User-Agent, 300 s timeout).
    /// The request runs on the thread pool, so the Editor stays responsive. Only the query is sent, nothing about the user.
    /// </summary>
    public static class OverpassClient
    {
        public const string Url = "https://overpass-api.de/api/interpreter";
        public const string UserAgent = "delivery-bot-sim-osm-fetch";
        public const int TimeoutSeconds = 300;

        private static readonly HttpClient Http = CreateClient();

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
            return client;
        }

        /// <summary>
        /// POSTs <paramref name="query"/> (form field "data") and returns the response body. Faults with an
        /// <see cref="InvalidOperationException"/> for HTTP errors (status and the first 300 characters of the body), network
        /// errors and the timeout; cancels with <see cref="OperationCanceledException"/> when <paramref name="cancellation"/> fires.
        /// </summary>
        public static Task<string> FetchAsync(string query, CancellationToken cancellation)
        {
            return Task.Run(() => FetchCore(query, cancellation), cancellation);
        }

        private static async Task<string> FetchCore(string query, CancellationToken cancellation)
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(TimeoutSeconds));
                try
                {
                    using (var content = new FormUrlEncodedContent(new[] { new KeyValuePair<string, string>("data", query) }))
                    using (HttpResponseMessage response = await Http.PostAsync(Url, content, timeout.Token).ConfigureAwait(false))
                    {
                        string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (!response.IsSuccessStatusCode)
                        {
                            string detail = body.Length > 300 ? body.Substring(0, 300) : body;
                            throw new InvalidOperationException(
                                $"Overpass answered HTTP {(int)response.StatusCode} {response.ReasonPhrase}: {detail}");
                        }
                        return body;
                    }
                }
                catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
                {
                    throw new InvalidOperationException($"Overpass did not answer within {TimeoutSeconds} s ({Url}).");
                }
                catch (HttpRequestException e)
                {
                    throw new InvalidOperationException($"Cannot reach Overpass ({Url}): {e.Message}");
                }
            }
        }
    }
}
