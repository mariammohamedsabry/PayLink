using Microsoft.Extensions.DependencyInjection;
using PayLink.Application.Payments;

namespace PayLink.Infrastructure.Billers;

public sealed record BillerEndpoints(
    string ElectroCoBaseUrl,
    string AquaCoBaseUrl,
    string TopUpNetBaseUrl,
    string TopUpNetCallbackUrl,
    int ElectroCoApiVersion = 1,
    string ElectroCoSigningSecret = "");

public static class BillerGatewayRegistration
{
    // Reads the biller settings through a lookup function, so adding or changing a biller never touches Program.cs.
    public static IServiceCollection AddBillerGateways(this IServiceCollection services, Func<string, string?> setting) =>
        services.AddBillerGateways(new BillerEndpoints(
            setting("Billers:ElectroCo:BaseUrl") ?? "http://localhost:5100",
            setting("Billers:AquaCo:BaseUrl") ?? "http://localhost:5100",
            setting("Billers:TopUpNet:BaseUrl") ?? "http://localhost:5100",
            setting("Billers:TopUpNet:CallbackUrl") ?? "http://localhost:8080/api/callbacks/topupnet",
            int.TryParse(setting("Billers:ElectroCo:ApiVersion"), out var version) ? version : 1,
            setting("Billers:ElectroCo:SigningSecret") ?? ""));

    // Adding a biller means adding one adapter and one line here; no other module changes (hard case 8).
    public static IServiceCollection AddBillerGateways(this IServiceCollection services, BillerEndpoints endpoints)
    {
        // ElectroCo announced API v2 (change request): the version is a configuration value, only the adapter differs.
        if (endpoints.ElectroCoApiVersion == 2)
            AddBiller(services, new ElectroCoV2Gateway(NewClient(endpoints.ElectroCoBaseUrl), endpoints.ElectroCoSigningSecret));
        else
            AddBiller(services, new ElectroCoGateway(NewClient(endpoints.ElectroCoBaseUrl)));

        AddBiller(services, new AquaCoGateway(NewClient(endpoints.AquaCoBaseUrl)));
        AddBiller(services, new TopUpNetGateway(NewClient(endpoints.TopUpNetBaseUrl), endpoints.TopUpNetCallbackUrl));

        services.AddSingleton<IBillerGatewayFactory, BillerGatewayFactory>();
        services.AddSingleton<BillerReportingSources>();
        return services;
    }

    private static void AddBiller<T>(IServiceCollection services, T adapter) where T : class, IBillerGateway, IBillerReporting
    {
        services.AddSingleton<IBillerGateway>(adapter);
        services.AddSingleton<IBillerReporting>(adapter);
    }

    // The request timeout is handled by PaymentService (10 seconds), so the HttpClient's own timeout is only a safety net.
    private static HttpClient NewClient(string baseUrl) => new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
    {
        BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/"),
        Timeout = TimeSpan.FromSeconds(60)
    };
}
