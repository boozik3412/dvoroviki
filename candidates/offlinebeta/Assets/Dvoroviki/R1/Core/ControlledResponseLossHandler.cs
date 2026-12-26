#nullable enable
using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Dvoroviki.R1.Client
{
    /// <summary>One explicitly induced client loss after a real successful commit reply.
    /// No server mutation, fake receipt, private body/header logging or public-network fault.</summary>
    public sealed class ControlledResponseLossHandler : DelegatingHandler
    {
        private readonly bool allowed;
        private int armed;
        private int injected;
        private int e02Armed, e02Injected, joinArmed, joinInjected;
        public ControlledResponseLossHandler(bool ownedLoopbackFixture, HttpMessageHandler inner)
        { allowed = ownedLoopbackFixture; InnerHandler = inner ?? throw new ArgumentNullException(nameof(inner)); }
        public bool LossInjected => Volatile.Read(ref injected) != 0;
        public bool E02LossInjected => Volatile.Read(ref e02Injected) != 0;
        public bool JoinLossInjected => Volatile.Read(ref joinInjected) != 0;
        public void ArmOneJoinLoss()
        { if (!allowed || Interlocked.CompareExchange(ref joinArmed, 1, 0) != 0 || JoinLossInjected) throw new InvalidOperationException("One explicit join loss per owned transport."); }
        public void ArmOneE02Loss()
        {
            if (!allowed || Interlocked.CompareExchange(ref e02Armed, 1, 0) != 0 || E02LossInjected) throw new InvalidOperationException("One explicit E02 reply-loss proof per owned transport.");
        }
        public void ArmOneCompletionLoss()
        {
            if (!allowed) throw new InvalidOperationException("Controlled loss is restricted to the owned fixture.");
            if (Interlocked.CompareExchange(ref armed, 1, 0) != 0 || LossInjected)
                throw new InvalidOperationException("One response-loss proof per client transport.");
        }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            HttpResponseMessage response = await base.SendAsync(request, token).ConfigureAwait(false);
            if (allowed && response.IsSuccessStatusCode && request.Method == HttpMethod.Post &&
                request.RequestUri?.AbsolutePath == "/v1/completions" && Interlocked.CompareExchange(ref armed, 0, 1) == 1)
            {
                Interlocked.Exchange(ref injected, 1); response.Dispose();
                throw new HttpRequestException("Controlled post-commit reply loss; original encrypted request retained.");
            }
            string path = request.RequestUri?.AbsolutePath ?? "";
            if (allowed && response.IsSuccessStatusCode && request.Method == HttpMethod.Post &&
                (path.StartsWith("/v1/expeditions/nodes/", StringComparison.Ordinal) || path.StartsWith("/v1/expeditions/events/", StringComparison.Ordinal) || path.StartsWith("/v1/decor/", StringComparison.Ordinal) || path.StartsWith("/v1/headquarters/decor/", StringComparison.Ordinal) || path == "/v1/inventory/equip") &&
                Interlocked.CompareExchange(ref e02Armed, 0, 1) == 1)
            { Interlocked.Exchange(ref e02Injected, 1); response.Dispose(); throw new HttpRequestException("Controlled E02 post-commit reply loss; exact protected original retained."); }
            if (allowed && response.IsSuccessStatusCode && request.Method == HttpMethod.Post && path == "/v1/matches" && Interlocked.CompareExchange(ref joinArmed, 0, 1) == 1)
            { Interlocked.Exchange(ref joinInjected, 1); response.Dispose(); throw new HttpRequestException("Controlled join post-commit reply loss; durable original retained."); }
            return response;
        }
    }
}
