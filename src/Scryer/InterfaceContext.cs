namespace Scryer;

// Static presentation only: never include provider status or source evidence here.
public static class InterfaceContext
{
    public const string Greeting = "What would you like to know from the collective unconscious?";
    public const string Description = "Previously displayed interface greeting; conversational context only, not source evidence.";
    public static object GreetingContext => new { description = Description, text = Greeting };
}
