using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Dvoroviki.ReceiptPrototype
{
    public static class PrototypeServer
    {
        public static async Task<RunningPrototypeServer> StartAsync(
            PrototypeServerOptions options,
            CancellationToken cancellationToken = default)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            FixtureData data = FixtureData.Load(options.DataDirectory);
            IReceiptStore? store = null;
            var faultController = new PrototypeFaultController();
            var requestIds = new RequestIdGenerator();
            WebApplication? app = null;
            try
            {
                store = await CreateStoreAsync(options, data, cancellationToken).ConfigureAwait(false);
                WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
                {
                    Args = Array.Empty<string>(),
                    ApplicationName = typeof(PrototypeServer).Assembly.GetName().Name!,
                    ContentRootPath = options.DataDirectory,
                    EnvironmentName = Environments.Production
                });
                builder.Configuration.Sources.Clear();
                builder.Logging.ClearProviders();
                builder.WebHost.ConfigureKestrel(server =>
                    server.Listen(options.ListenerAddress, options.ListenerPort));
                app = builder.Build();
                if (!app.Environment.IsProduction())
                    throw new InvalidOperationException("Prototype server host environment must be Production.");
                if (options.DataSourceFactory != null) MapHealthRoutes(app, store);
                MapRoutes(app, store, faultController, requestIds, options.ProcessFaults);
                await app.StartAsync(cancellationToken);
                IServer server = app.Services.GetRequiredService<IServer>();
                IServerAddressesFeature addresses = server.Features.Get<IServerAddressesFeature>()
                    ?? throw new InvalidOperationException("Kestrel address feature is unavailable.");
                Uri address = ValidateListenerSet(addresses, options.ListenerAddress, options.ListenerPort);
                return new RunningPrototypeServer(app, store, faultController, address);
            }
            catch (Exception error)
            {
                Exception? cleanupError = null;
                if (app != null)
                {
                    try { await StopAndDisposeAsync(app); }
                    catch (Exception appCleanupError) { cleanupError = appCleanupError; }
                }
                if (store != null) try
                {
                    await store.DisposeAsync();
                }
                catch (Exception storeCleanupError)
                {
                    cleanupError = cleanupError == null
                        ? storeCleanupError
                        : new AggregateException(cleanupError, storeCleanupError);
                }
                if (cleanupError != null)
                    throw new AggregateException("Prototype server startup and cleanup both failed.", error, cleanupError);
                throw;
            }
        }

        private static async Task<IReceiptStore> CreateStoreAsync(
            PrototypeServerOptions options,
            FixtureData data,
            CancellationToken cancellationToken)
        {
            if (options.DataSourceFactory == null)
                return new InMemoryReceiptStore(data, options.Clock);
            NpgsqlDataSource dataSource = options.DataSourceFactory();
            try
            {
                await PostgresSchema.ApplyAsync(dataSource, options.SchemaMarker, cancellationToken)
                    .ConfigureAwait(false);
                return new PostgresReceiptStore(
                    dataSource,
                    data,
                    options.Clock,
                    options.SchemaMarker,
                    options.ProcessFaults);
            }
            catch
            {
                await dataSource.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }

        private static Uri ValidateListenerSet(
            IServerAddressesFeature addresses,
            IPAddress expectedAddress,
            int expectedPort)
        {
            string[] values = addresses.Addresses.ToArray();
            if (values.Length != 1 ||
                !Uri.TryCreate(values[0], UriKind.Absolute, out Uri? address) ||
                address.Scheme != Uri.UriSchemeHttp ||
                address.Host != expectedAddress.ToString() ||
                address.Port <= 0 ||
                (expectedPort != 0 && address.Port != expectedPort))
                throw new InvalidOperationException("Prototype server listener does not match the selected process mode.");
            return address;
        }

        internal static async Task StopAndDisposeAsync(WebApplication app)
        {
            Exception? stopError = null;
            try
            {
                await app.StopAsync(CancellationToken.None);
            }
            catch (Exception error)
            {
                stopError = error;
            }

            try
            {
                await app.DisposeAsync();
            }
            catch (Exception disposeError)
            {
                if (stopError != null) throw new AggregateException(stopError, disposeError);
                throw;
            }

            if (stopError != null) throw stopError;
        }

        private static void MapRoutes(
            WebApplication app,
            IReceiptStore store,
            PrototypeFaultController faultController,
            RequestIdGenerator requestIds,
            PrototypeProcessFaultOptions processFaults)
        {
            app.MapPost("/v1/activity/start", context => Execute(context, requestIds, async scope =>
            {
                ActivityStartInput input = await ActivityRequestParsing.ReadStart(context.Request);
                ActivityLeaseRecord lease = await store.CreateActivityLeaseAsync(
                    scope, input, context.RequestAborted);
                context.Response.StatusCode = StatusCodes.Status201Created;
                await context.Response.WriteAsJsonAsync(
                    new ActivityLeaseResponse(lease, lease.IssuedAt), context.RequestAborted);
            }));
            app.MapPost("/v1/activity/{lease}/finish", context => Execute(context, requestIds, async scope =>
            {
                if (!Guid.TryParse(context.Request.RouteValues["lease"]?.ToString(), out Guid leaseId) ||
                    leaseId == Guid.Empty)
                    throw ApiException.BadRequest("schema_invalid");
                ActivityFinishInput input = await ActivityRequestParsing.ReadFinish(
                    context.Request, leaseId);
                ActivityReceiptRecord receipt = await store.FinishActivityAsync(
                    scope, input, context.RequestAborted);
                processFaults.TerminateAfterCommitIfMatched(input.EventId);
                faultController.ThrowAfterCommitIfArmed(input.EventId);
                await context.Response.WriteAsJsonAsync(
                    new ActivityReceiptResponse(receipt), context.RequestAborted);
            }));
            app.MapPost("/v1/tickets", context => Execute(context, requestIds, async scope =>
            {
                TicketInput input = await RequestParsing.ReadTicket(context.Request);
                TicketRecord ticket = await store.CreateTicketAsync(scope, input, context.RequestAborted);
                context.Response.StatusCode = StatusCodes.Status201Created;
                await context.Response.WriteAsJsonAsync(new TicketResponse(ticket), context.RequestAborted);
            }));
            app.MapPost("/v1/completions", context => Execute(context, requestIds, async scope =>
            {
                CompletionInput input = await RequestParsing.ReadCompletion(context.Request);
                ReceiptRecord receipt = await store.CompleteAsync(scope, input, context.RequestAborted);
                processFaults.TerminateAfterCommitIfMatched(input.EventId);
                faultController.ThrowAfterCommitIfArmed(input.EventId);
                await context.Response.WriteAsJsonAsync(new ReceiptResponse(receipt), context.RequestAborted);
            }));
            app.MapGet("/v1/receipts/{id}", context => Execute(context, requestIds, async scope =>
            {
                if (!Guid.TryParse(context.Request.RouteValues["id"]?.ToString(), out Guid receiptId))
                    throw ApiException.NotFound("receipt_not_found");
                ReceiptRecord receipt = await store.GetReceiptAsync(scope, receiptId, context.RequestAborted);
                await context.Response.WriteAsJsonAsync(new ReceiptResponse(receipt), context.RequestAborted);
            }));
            app.MapGet("/v1/profiles/{id}/state", context => Execute(context, requestIds, async scope =>
            {
                if (!Guid.TryParse(context.Request.RouteValues["id"]?.ToString(), out Guid profileId))
                    throw ApiException.Forbidden("forbidden");
                ProfileStateSnapshot state = await store.GetProfileAsync(scope, profileId, context.RequestAborted);
                await context.Response.WriteAsJsonAsync(new ProfileStateResponse(state), context.RequestAborted);
            }));
        }

        private static void MapHealthRoutes(WebApplication app, IReceiptStore store)
        {
            app.MapGet("/health/live", async context =>
            {
                HealthProbeResult result = ContainerHealthProbe.Live();
                context.Response.StatusCode = result.StatusCode;
                await context.Response.WriteAsJsonAsync(result, context.RequestAborted);
            });
            app.MapGet("/health/ready", async context =>
            {
                HealthProbeResult result = await ContainerHealthProbe.ReadyAsync(
                    store.IsReadyAsync, context.RequestAborted);
                context.Response.StatusCode = result.StatusCode;
                await context.Response.WriteAsJsonAsync(result, context.RequestAborted);
            });
        }

        private static async Task Execute(
            HttpContext context,
            RequestIdGenerator requestIds,
            Func<Guid, Task> action)
        {
            try
            {
                await action(ReadRequiredScope(context));
            }
            catch (ApiException error)
            {
                context.Response.StatusCode = error.StatusCode;
                await context.Response.WriteAsJsonAsync(
                    new ApiErrorResponse(error.Code, error.Retryable, requestIds.Next()),
                    context.RequestAborted);
            }
        }

        private static Guid ReadRequiredScope(HttpContext context)
        {
            string value = context.Request.Headers[PrototypeHeaders.TestProfileScope].FirstOrDefault() ?? string.Empty;
            if (!Guid.TryParse(value, out Guid result) || !SyntheticProfiles.Contains(result))
                throw ApiException.Forbidden("test_profile_required");
            return result;
        }
    }

    internal sealed class RequestIdGenerator
    {
        internal string Next() => Guid.NewGuid().ToString("D");
    }

    internal sealed class PrototypeFaultController
    {
        private readonly object gate = new object();
        private readonly HashSet<Guid> afterCommitFaults = new HashSet<Guid>();

        internal void ArmAfterCommitFault(Guid eventId)
        {
            if (eventId == Guid.Empty) throw new ArgumentOutOfRangeException(nameof(eventId));
            lock (gate) afterCommitFaults.Add(eventId);
        }

        internal void ThrowAfterCommitIfArmed(Guid eventId)
        {
            bool armed;
            lock (gate) armed = afterCommitFaults.Remove(eventId);
            if (armed) throw ApiException.Unavailable("after_commit_fault");
        }
    }

    public sealed class RunningPrototypeServer : IAsyncDisposable
    {
        private readonly WebApplication app;
        private readonly IReceiptStore store;
        private int disposed;

        internal RunningPrototypeServer(
            WebApplication app,
            IReceiptStore store,
            PrototypeFaultController faultController,
            Uri baseAddress)
        {
            this.app = app ?? throw new ArgumentNullException(nameof(app));
            this.store = store ?? throw new ArgumentNullException(nameof(store));
            BaseAddress = baseAddress ?? throw new ArgumentNullException(nameof(baseAddress));
            Control = new PrototypeTestControl(store, faultController);
        }

        public Uri BaseAddress { get; }
        public PrototypeTestControl Control { get; }
        public Task WaitForShutdownAsync(CancellationToken cancellationToken = default) =>
            app.WaitForShutdownAsync(cancellationToken);

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            Exception? appError = null;
            try
            {
                await PrototypeServer.StopAndDisposeAsync(app);
            }
            catch (Exception error)
            {
                appError = error;
            }

            try
            {
                await store.DisposeAsync();
            }
            catch (Exception storeError)
            {
                if (appError != null) throw new AggregateException(appError, storeError);
                throw;
            }

            if (appError != null) throw appError;
        }
    }
}
