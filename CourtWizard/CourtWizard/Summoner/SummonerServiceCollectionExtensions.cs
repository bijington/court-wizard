using CommunityToolkit.Maui.Media;

namespace CourtWizard.Summoner;

public static class SummonerServiceCollectionExtensions
{
    public static IServiceCollection AddSummoner(this IServiceCollection services)
    {
        // Voice command services
        // Use online SpeechToText for better accuracy (uses Apple's cloud services like Notes app)
        services.AddSingleton<ISpeechToText>(SpeechToText.Default);
        services.AddSingleton<ISpeechRecognitionService, SpeechRecognitionService>();
        services.AddSingleton<INavigationRegistry, NavigationRegistry>();
        services.AddScoped<IVoiceCommandService, VoiceCommandService>();

        return services;
    }
}
