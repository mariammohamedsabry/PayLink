using Microsoft.Extensions.DependencyInjection;
using PayLink.Application.Payments;

namespace PayLink.Infrastructure.Billers;

public sealed record BillerEndpoints(string ElectroCoBaseUrl, string AquaCoBaseUrl, string TopUpNetBaseUrl, string TopUpNetCallbackUrl);

public static class BillerGatewayRegistration
{
    // Adding a biller means adding one adapter and one line here; no other module changes (hard case 8).
    public static IServiceCollection AddBillerGateways(this IServiceCollection services, BillerEndpoints endpoints)
    {
        services.AddSingleton<IBillerGateway>(_ => new ElectroCoGateway(NewClient(endpoints.ElectroCoBaseUrl)));
        services.AddSingleton<IBillerGateway>(_ => new AquaCoGateway(NewClient(endpoints.AquaCoBaseUrl)));
        services.AddSingleton<IBillerGateway>(_ => new TopUpNetGateway(NewClient(endpoints.TopUpNetBaseUrl), endpoints.TopUpNetCallbackUrl));
        services.AddSingleton<IBillerGatewayFactory, BillerGatewayFactory>();
        return services;
    }

    // The request timeout is handled by PaymentService (10 seconds), so the HttpClient's own timeout is only a safety net.
    private static HttpClient NewClient(string baseUrl) => new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
    {
        BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/"),
        Timeout = TimeSpan.FromSeconds(60)
    };
}
