using CommunityToolkit.Mvvm.ComponentModel;

namespace CourtWizard.Advisor;

public partial class AdvisorEntry : ObservableObject
{
    [ObservableProperty]
    private string _message = string.Empty;

    public bool IsUserSent { get; init; }
}