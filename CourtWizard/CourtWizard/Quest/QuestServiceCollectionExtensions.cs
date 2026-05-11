namespace CourtWizard.Quest;

public static class QuestServiceCollectionExtensions
{
    public static IServiceCollection AddQuest(this IServiceCollection services)
    {
        services.AddHttpClient<QuestGeneratorService>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(60);
        });

        services.AddTransient<QuestGeneratorPageViewModel>();

        return services;
    }
}
