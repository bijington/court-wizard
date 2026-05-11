using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CourtWizard.Advisor;

public partial class AdvisorPageViewModel : ObservableObject
{
    private readonly AdvisorService _advisorService;

    [ObservableProperty]
    private string _userPrompt = string.Empty;
    
    public ObservableCollection<AdvisorEntry> AdvisorEntries { get; } = [];

    public AdvisorPageViewModel(AdvisorService advisorService)
    {
        _advisorService = advisorService;
    }
    
    [RelayCommand]
    private async Task OnSend()
    {
        var userPrompt = UserPrompt;
        AdvisorEntries.Add(new AdvisorEntry { Message = userPrompt, IsUserSent = true });
        UserPrompt = string.Empty;
        
        var responseEntry = new AdvisorEntry { Message = "...", IsUserSent = false };
        AdvisorEntries.Add(responseEntry);
        
        var response = await _advisorService.SendMessage(userPrompt);

        responseEntry.Message = response.Text;
    }
}