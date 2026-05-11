namespace CourtWizard.Advisor;

public class AdvisorResponse
{
    private AdvisorResponse(string text, bool isSuccess)
    {
        Text = text;
        IsSuccess = isSuccess;
    }

    public static AdvisorResponse Ok(string text) => new AdvisorResponse(text, true);
    
    public static AdvisorResponse Error(string text) => new AdvisorResponse(text, false);
    
    public string Text { get; set; }
    public bool IsSuccess { get; set; }
}