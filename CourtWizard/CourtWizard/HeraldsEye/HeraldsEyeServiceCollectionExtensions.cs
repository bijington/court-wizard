namespace CourtWizard.HeraldsEye;

public static class HeraldsEyeServiceCollectionExtensions
{
    public static IServiceCollection AddHeraldsEye(this IServiceCollection services)
    {
        services.AddSingleton<HeraldsEyeService>();
        services.AddTransient<HeraldsEyePageViewModel>();

        return services;
    }
}