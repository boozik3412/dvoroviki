#nullable enable
using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace Dvoroviki.ActivityDelivery.Client
{
    /// <summary>Only the captured INTERNAL loopback API; no production/auth endpoint.</summary>
    public sealed class LoopbackActivityTransport : IActivityDeliveryTransport
    {
        private const string ProfileHeader = "X-Dvoroviki-Test-Profile";
        private readonly string origin;

        public LoopbackActivityTransport(string capturedOrigin, int expectedPort)
        {
            if (expectedPort <= 0 || expectedPort > 65535 || expectedPort == 18080 ||
                !Uri.TryCreate(capturedOrigin, UriKind.Absolute, out Uri parsed) ||
                parsed.Scheme != Uri.UriSchemeHttp || parsed.Host != "127.0.0.1" ||
                parsed.Port != expectedPort || parsed.AbsolutePath != "/" ||
                parsed.Query.Length != 0 || parsed.Fragment.Length != 0 ||
                parsed.UserInfo.Length != 0)
                throw new ArgumentException("Only the exact captured loopback origin is allowed.");
            origin = parsed.GetLeftPart(UriPartial.Authority);
        }

        public Task<ActivityTransportReply> StartAsync(Guid profileId, byte[] exactRequest) =>
            Post(profileId, "/v1/activity/start", exactRequest);

        public Task<ActivityTransportReply> FinishAsync(Guid profileId, Guid leaseId,
            byte[] exactRequest)
        {
            if (leaseId == Guid.Empty) throw new ArgumentException("Lease ID is required.");
            return Post(profileId, "/v1/activity/" + leaseId.ToString("D") + "/finish",
                exactRequest);
        }

        private async Task<ActivityTransportReply> Post(Guid profileId, string route, byte[] body)
        {
            if (profileId != ActivityDeliveryFixtures.ProfileA &&
                profileId != ActivityDeliveryFixtures.ProfileB)
                throw new ArgumentException("Only synthetic profile scope is allowed.");
            if (body == null || body.Length == 0 || body.Length > 1_048_576)
                throw new ArgumentException("Bounded immutable activity request is required.");
            using (var handler = new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseProxy = false,
                UseCookies = false,
                AutomaticDecompression = DecompressionMethods.None
            })
            using (var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(8) })
            using (var request = new HttpRequestMessage(HttpMethod.Post, origin + route))
            {
                request.Content = new ByteArrayContent((byte[])body.Clone());
                request.Content.Headers.ContentType = new MediaTypeHeaderValue(
                    "application/json") { CharSet = "utf-8" };
                if (!request.Headers.TryAddWithoutValidation(ProfileHeader,
                        profileId.ToString("D")))
                    throw new InvalidOperationException("Synthetic profile header was refused.");
                try
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                    using (HttpResponseMessage response = await client.SendAsync(request,
                        HttpCompletionOption.ResponseHeadersRead,
                        timeout.Token).ConfigureAwait(false))
                    {
                        const int maximumResponseBytes = 65_536;
                        if (response.Content.Headers.ContentLength.HasValue &&
                            response.Content.Headers.ContentLength.Value > maximumResponseBytes)
                            return ActivityTransportReply.Uncertain();
                        using (Stream input = await response.Content.ReadAsStreamAsync()
                            .ConfigureAwait(false))
                        using (var captured = new MemoryStream())
                        {
                            var buffer = new byte[4096];
                            int count;
                            while ((count = await input.ReadAsync(buffer, 0,
                                buffer.Length, timeout.Token).ConfigureAwait(false)) != 0)
                            {
                                if (captured.Length + count > maximumResponseBytes)
                                    return ActivityTransportReply.Uncertain();
                                captured.Write(buffer, 0, count);
                            }
                            int status = (int)response.StatusCode;
                            return status < 100 || status > 599 ?
                                ActivityTransportReply.Uncertain() :
                                new ActivityTransportReply(ActivityTransportOutcome.Http,
                                    status, captured.ToArray());
                        }
                    }
                }
                catch (Exception error) when (!(error is OutOfMemoryException))
                {
                    // A connection error can happen after commit. Never guess that start/finish failed.
                    return ActivityTransportReply.Uncertain();
                }
            }
        }

    }
}
