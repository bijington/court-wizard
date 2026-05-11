namespace CourtWizard.ArcaneLens;

public static class ArcaneLensServiceCollectionExtensions
{
    public static IServiceCollection AddArcaneLens(this IServiceCollection services)
    {
        services.AddSingleton<ArcaneLensService>();
        services.AddTransient<ArcaneLensPageViewModel>();

        return services;
    }
}
