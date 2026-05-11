namespace CourtWizard.ArcaneLens;

public partial class ArcaneLensPage : ContentPage
{
    public ArcaneLensPage(ArcaneLensPageViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}