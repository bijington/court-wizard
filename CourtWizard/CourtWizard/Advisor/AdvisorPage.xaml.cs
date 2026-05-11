using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace CourtWizard.Advisor;

public partial class AdvisorPage : ContentPage
{
    public AdvisorPage(AdvisorPageViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}