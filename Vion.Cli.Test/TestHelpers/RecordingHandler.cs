using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Vion.Cli.Test.TestHelpers
{
    /// <summary>One request as the tool sent it: what a criterion about the wire asserts on.</summary>
    internal sealed record RecordedRequest(string Method, Uri Uri, IReadOnlyDictionary<string, string> Headers, string? Body, string? ContentType);

    /// <summary>Stands in for the API: answers what the test arranged, records every request, never touches the network.</summary>
    internal sealed class RecordingHandler : HttpMessageHandler
    {
        /// <summary>
        ///     A zip's signature, then bytes that are not UTF-8 — lone continuation bytes, a broken sequence, a NUL, a line end —
        ///     so that an answer read as text comes back changed, not only by a line end.
        /// </summary>
        public static readonly byte[] NotUtf8 = [0x50, 0x4B, 0x03, 0x04, 0x80, 0xFF, 0xC3, 0x28, 0xE2, 0x82, 0x00, 0x0D, 0x0A, 0xFE];

        private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

        public List<RecordedRequest> Requests { get; } = [];

        public RecordingHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
        {
            _respond = respond;
        }

        /// <summary>A handler answering every request with one JSON body, the headers configured on it.</summary>
        public static RecordingHandler Json(int status, string json, Action<HttpResponseMessage>? configure = null)
        {
            return new RecordingHandler(_ =>
                                        {
                                            var response = Response(status, json);
                                            configure?.Invoke(response);
                                            return response;
                                        });
        }

        /// <summary>
        ///     A handler answering every request with one body of bytes in the media type given, as a zip or an image is
        ///     served.
        /// </summary>
        public static RecordingHandler Bytes(int status, byte[] body, string mediaType)
        {
            return new RecordingHandler(_ =>
                                        {
                                            var content = new ByteArrayContent(body);
                                            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(mediaType);
                                            return new HttpResponseMessage((HttpStatusCode)status) { Content = content };
                                        });
        }

        /// <summary>A handler answering with a status and no body at all, as the host does for a route it lacks.</summary>
        public static RecordingHandler Empty(int status)
        {
            return new RecordingHandler(_ => new HttpResponseMessage((HttpStatusCode)status));
        }

        /// <summary>One JSON answer, for a handler that routes by request.</summary>
        public static HttpResponseMessage Response(int status, string json)
        {
            return new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(json, new UTF8Encoding(false), "application/json") };
        }

        /// <summary>
        ///     Marks an answer as a deprecated operation's, with the three headers cloud-api sends: `Deprecation` as `@` and
        ///     Unix seconds, `Sunset` as an HTTP date, `Link` as a relative reference to the changelog.
        /// </summary>
        public static HttpResponseMessage Deprecated(HttpResponseMessage response,
                                                     string sunset = "Mon, 01 Feb 2027 00:00:00 GMT",
                                                     string? link = "</changelog>; rel=\"deprecation\"")
        {
            response.Headers.TryAddWithoutValidation("Deprecation", "@1767225600");
            response.Headers.TryAddWithoutValidation("Sunset", sunset);
            if (link != null)
            {
                response.Headers.TryAddWithoutValidation("Link", link);
            }

            return response;
        }

        /// <summary>The requests sent to a URL containing the text, in order.</summary>
        public IReadOnlyList<RecordedRequest> To(string urlPart)
        {
            return Requests.Where(request => request.Uri.ToString().Contains(urlPart, StringComparison.Ordinal)).ToList();
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var header in request.Headers)
            {
                headers[header.Key] = string.Join(", ", header.Value);
            }

            string? body = null;
            string? contentType = null;
            if (request.Content != null)
            {
                body = await request.Content.ReadAsStringAsync(cancellationToken);
                contentType = request.Content.Headers.ContentType?.ToString();
                foreach (var header in request.Content.Headers)
                {
                    headers[header.Key] = string.Join(", ", header.Value);
                }
            }

            Requests.Add(new RecordedRequest(request.Method.Method, request.RequestUri!, headers, body, contentType));
            return _respond(request);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
        }
    }
}