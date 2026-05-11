namespace CourtWizard.Quest;

public partial class QuestGeneratorPage : ContentPage
{
    public QuestGeneratorPage(QuestGeneratorPageViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}