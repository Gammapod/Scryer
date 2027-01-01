using Scryer;

namespace Scryer.Desktop.View;

public static class EditorialFailurePresentation
{
    // Stage reasons are observations, not proof of a root cause. Never show
    // provider exception text or advise retry while capability is unavailable.
    public static string? Message(EditorialTurnView? turn, EditorialCapabilityStatus? capability)
    {
        if (turn is null) return null;
        var failed = turn.Status == EditorialTurnStatus.Failed;
        var partialFailure = turn.Status == EditorialTurnStatus.Partial &&
            turn.Stages.Any(stage => stage.Status == EditorialTurnStageStatus.Failed);
        if (!failed && !partialFailure) return null;
        var prefix = failed ? "Turn failed." : "Turn partially completed; a stage failed.";
        return capability switch
        {
            EditorialCapabilityStatus.RecoveryRequired =>
                $"{prefix} Provider recovery is required; remain offline and seek independent review.",
            EditorialCapabilityStatus.Available =>
                $"{prefix} See State for details; you can try again when ready.",
            _ => $"{prefix} See State for details."
        };
    }
}
