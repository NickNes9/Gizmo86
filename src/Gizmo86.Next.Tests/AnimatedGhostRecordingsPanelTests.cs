using System.Numerics;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using Gizmo86.Core.Gameplay;
using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class AnimatedGhostRecordingsPanelTests
{
    [Fact]
    public void MainPageControlStartsEmptyAndShowsVisitAndScrubAfterFileOpen()
    {
        WithRecording(async path =>
        {
            using var panel = new AnimatedGhostRecordingsPanel();
            panel.CreateControl();
            Assert.True(Find<Button>(panel, "Open recording").Visible);
            Assert.False(Find<Button>(panel, "Practice edits").Visible);
            Assert.False(Find<V3Slider>(panel).Visible);

            await panel.LoadRecordingAsync(path);
            Assert.True(Find<Button>(panel, "Practice edits").Visible);
            Assert.False(Find<Button>(panel, "Open retake").Visible);
            var visit = Find<ComboBox>(panel, accessibleName: "Recorded level visit");
            var scrub = Find<V3Slider>(panel);
            Assert.True(visit.Visible);
            Assert.Equal(2, visit.Items.Count);
            Assert.True(scrub.Visible);
            visit.SelectedIndex = 1;
            scrub.Value = scrub.Maximum;
            Assert.Contains(All(panel).OfType<Label>(), label => label.Text.Contains("Recorded root X 30"));
            visit.SelectedIndex = 0;
            Assert.Equal(0, scrub.Value);
            Assert.Contains(All(panel).OfType<Label>(), label => label.Text.Contains("Recorded root X 10"));

            using var mainForm = new Form();
            mainForm.Controls.Add(panel);
            Assert.Same(mainForm, panel.FindForm());
            Assert.DoesNotContain(All(panel), control => control is Form);
        });
    }

    [Fact]
    public void RetakeEditingStaysInlineAndDoesNotWriteTheRecording()
    {
        WithRecording(async path =>
        {
            using var panel = new AnimatedGhostRecordingsPanel();
            panel.CreateControl();
            byte[] sourceDigest = SHA256.HashData(File.ReadAllBytes(path));
            await panel.LoadRecordingAsync(path);
            Find<Button>(panel, "Practice edits").PerformClick();
            Assert.True(Find<Button>(panel, "Open retake").Visible);
            await panel.LoadRecordingAsync(path, isRetake: true);
            Assert.True(Find<Button>(panel, "Replace selected visit").Visible);
            await panel.EditAsync(append: false);
            Assert.Contains(All(panel).OfType<Label>(), label =>
                label.Text.Contains("Edited practice ghost") && label.Text.Contains("Not exported"));
            Find<Button>(panel, "Open recording").PerformClick();
            Assert.True(Find<Button>(panel, "Keep editing").Visible);
            Assert.True(Find<Button>(panel, "Discard edits and open").Visible);
            Find<Button>(panel, "Keep editing").PerformClick();
            Assert.False(Find<Button>(panel, "Keep editing").Visible);
            Assert.Equal(sourceDigest, SHA256.HashData(File.ReadAllBytes(path)));
        });
    }

    [Fact]
    public void InvalidFileDisplaysInlineErrorWithoutLosingOpenRecording()
    {
        WithRecording(async path =>
        {
            using var panel = new AnimatedGhostRecordingsPanel();
            await panel.LoadRecordingAsync(path);
            string wrong = Path.Combine(Path.GetDirectoryName(path)!, "wrong.json");
            File.WriteAllText(wrong, "{ \"SchemaVersion\": 4 }");
            await panel.LoadRecordingAsync(wrong);
            Assert.Contains(All(panel).OfType<Label>(), label => label.Text.Contains("position-only"));
            Assert.Equal(2, Find<ComboBox>(panel, accessibleName: "Recorded level visit").Items.Count);
            Assert.True(Find<Button>(panel, "Save copy").Enabled);
        });
    }

    private static IEnumerable<Control> All(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (Control grandchild in All(child)) yield return grandchild;
        }
    }

    private static T Find<T>(Control root, string? text = null, string? accessibleName = null) where T : Control =>
        Assert.Single(All(root).OfType<T>(), control =>
            (text is null || control.Text == text) && (accessibleName is null || control.AccessibleName == accessibleName));

    private static void WithRecording(Func<string, Task> action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            string folder = Directory.CreateTempSubdirectory("gizmo-animated-panel-").FullName;
            try
            {
                string path = Path.Combine(folder, "sample.gzg");
                const string build = "1000000000000000000000000000000000000000000000000000000000000000";
                var rig = new AnimatedGhostRig(1, 2, 3, 1);
                AnimatedGhostFrame Frame(long ticks, float x) =>
                    new(ticks, rig, Matrix4x4.CreateTranslation(x, 0, 0), [Matrix4x4.Identity]);
                AnimatedGhostFileWorkflow.ExportNew(path, new(build, false,
                    [new(0xEE8F6900, 1, 0, 20, [Frame(0, 10)]),
                     new(0xDEDA69BC, 2, 30, 20, [Frame(0, 20), Frame(15, 30)])]));
                using var context = new ApplicationContext();
                EventHandler? run = null;
                run = async (_, _) =>
                {
                    Application.Idle -= run;
                    try { await action(path); }
                    catch (Exception error) { failure = error; }
                    finally { context.ExitThread(); }
                };
                Application.Idle += run;
                Application.Run(context);
            }
            catch (Exception error) { failure = error; }
            finally
            {
                foreach (string file in Directory.EnumerateFiles(folder)) File.Delete(file);
                Directory.Delete(folder);
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "The test UI thread did not finish.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
