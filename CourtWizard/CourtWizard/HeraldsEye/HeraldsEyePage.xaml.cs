namespace CourtWizard.HeraldsEye;

public partial class HeraldsEyePage : ContentPage
{
    public HeraldsEyePage(HeraldsEyePageViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}