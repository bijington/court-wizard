using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CourtWizard.Quest;

public partial class QuestGeneratorPageViewModel : ObservableObject
{
    private readonly QuestGeneratorService _questGeneratorService;

    [ObservableProperty] private string _response = string.Empty;

    [ObservableProperty] private string _userPrompt = string.Empty;

    [ObservableProperty] private bool _isProcessingRequest;

    public QuestGeneratorPageViewModel(QuestGeneratorService questGeneratorService)
    {
        _questGeneratorService = questGeneratorService;
    }

    [RelayCommand]
    private async Task OnGenerate()
    {
        IsProcessingRequest = true;

        const string systemPrompt =
            """
            You are a medieval quest giver, make sure to provide a detailed and engaging quest that challenges the player's skills and abilities.
            Consider the player's background, abilities, and the current state of the world when crafting the quest.
            The quest should be suitable for a medieval setting and should involve a mix of combat, exploration, and puzzle-solving.
            Be creative and have fun!";
            """;
        
        try
        {
            await foreach (var chunk in _questGeneratorService.StreamAsync(new AiRequest(UserPrompt, SystemPrompt: systemPrompt)))
            {
                await Task.Delay(Random.Shared.Next(35, 110));
                Response += chunk;
            }
        }
        catch (OperationCanceledException)
        {
            Response += "\n\n[The spell was interrupted.]";
        }
        catch (Exception ex)
        {
            Response += $"\n\n[Error: {ex.Message}]";
        }
        finally
        {
            IsProcessingRequest = false;
        }
    }
}