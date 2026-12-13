namespace Scryer;

// Session-only gates and independent chances; dispatch and evidence stay in the shell.
internal sealed class ColorPolicy(Func<int>? roll)
{
    private int validatedScrys;
    private int speculationChance = 5;
    private int apocryphaChance = 5;

    public int SpeculationChance => speculationChance;
    public int ApocryphaChance => apocryphaChance;

    public bool Enter(bool accepted)
    {
        var unlocked = validatedScrys >= 4;
        if (accepted && validatedScrys < 4) validatedScrys++;
        return unlocked;
    }

    public bool CheckSpeculation(bool noMatch, bool? sufficient) =>
        (noMatch || sufficient == false) && Check(ref speculationChance);

    public bool CheckApocrypha(int evidenceCount) =>
        evidenceCount > 4 && Check(ref apocryphaChance);

    public void SpeculationSucceeded() => speculationChance = 5;
    public void ApocryphaSucceeded() => apocryphaChance = 5;
    public void AutomaticOracleInvoked()
    {
        if (validatedScrys >= 4) speculationChance = Math.Min(100, speculationChance + 5);
    }

    private bool Check(ref int chance)
    {
        if ((roll?.Invoke() ?? Random.Shared.Next(100)) < chance) return true;
        chance = Math.Min(100, chance + 5);
        return false;
    }
}
