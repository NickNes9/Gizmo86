using System.Drawing;

internal static class ProfileLaunchPlanPresentation
{
    public static Label CreateLaunchPlanLabel(Color foreColor, int initialMaximumWidth) => new()
    {
        AutoSize = true,
        ForeColor = foreColor,
        MaximumSize = new Size(initialMaximumWidth, 0),
        AccessibleName = "What will apply when Pitfall launches"
    };

    public static int CalculateFieldWidth(int pageWidth, int pagePaddingWidth, int scrollbarWidth,
        int labelColumnAndGapWidth, int minimumWidth, int maximumWidth)
    {
        int available = Math.Max(minimumWidth,
            pageWidth - pagePaddingWidth - scrollbarWidth - labelColumnAndGapWidth);
        return Math.Min(maximumWidth, available);
    }

    public static void SetLabelMaximumWidth(Label label, int width) => label.MaximumSize = new Size(width, 0);

    public static string Describe(
        string? executablePath,
        string savePlan,
        bool applyDisplayDraft,
        bool applyControlDraft,
        int selectedLaunchCheats)
    {
        string display = applyDisplayDraft
            ? "Display: profile settings apply for this launch, then restore on exit."
            : "Display: shared game settings stay unchanged.";
        string controls = applyControlDraft
            ? "Controls: profile bindings apply for this launch, then restore on exit."
            : "Controls: shared bindings stay unchanged.";
        string native = applyDisplayDraft || applyControlDraft
            ? $"{display} {controls}"
            : $"Display + controls: shared settings unchanged. Pitfall's shared settings are left untouched.";

        return string.Join(Environment.NewLine,
            savePlan,
            native,
            selectedLaunchCheats > 0
                ? $"Startup cheats: {Math.Max(0, selectedLaunchCheats)}."
                : "Startup cheats: none.");
    }
}
