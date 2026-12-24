sealed partial class Workspace
{

    void OpenAdvancedSettings(TableLayoutPanel table)
    {
        var debugDisplay = CreateV3SectionContent();
        AddV3Section(table, "Debug display", debugDisplay);
        OpenGraphics(debugDisplay);

        var compatibility = CreateV3SectionContent();
        AddV3Section(table, "4 GB executable patch", compatibility);
        OpenCompatibility(compatibility);

    }
}
