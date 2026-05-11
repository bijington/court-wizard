namespace CourtWizard.Advisor;

public static class AdvisorServiceCollectionExtensions
{
    public static IServiceCollection AddAdvisor(this IServiceCollection services)
    {
        services.AddHttpClient<AdvisorService>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(60);
        });
        services.AddSingleton<AdvisorService>();

        services.AddTransient<AdvisorPageViewModel>();

        return services;
    }
}