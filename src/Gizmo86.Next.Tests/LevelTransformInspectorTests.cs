using System.Numerics;
using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class LevelTransformInspectorTests
{
    [Theory]
    [InlineData(0,0,0)]
    [InlineData(18,34,-108)]
    [InlineData(-30,89,75)]
    [InlineData(45,90,35)]
    [InlineData(45,-90,35)]
    [InlineData(179,135,-179)]
    public void XyzEulerReadbackPreservesNativeOrientation(float x,float y,float z)
    {
        Quaternion original = LevelPlacementTransform.FromEulerDegrees(new(x,y,z));
        Quaternion roundtrip = LevelPlacementTransform.FromEulerDegrees(LevelPlacementTransform.EulerDegrees(original));
        Assert.True(MathF.Abs(Quaternion.Dot(original,roundtrip)) > .99999f);
    }

    [Fact]
    public async Task InlineEditingUsesSupportedFieldsAndPreservesOtherTransforms()
    {
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                using var panel = new LevelTransformInspector { Width = 680 };
                var original = new LevelPlacementTransform(new(1,2,3),Quaternion.Identity,new(2,3,4));
                panel.SetSelection(original,original);
                var fields = panel.Controls.OfType<V3TextBox>().ToArray();
                var changes = new List<LevelPlacementTransform>();
                panel.TransformChanged += changes.Add;
                panel.SelectField(LevelTransformField.Rotation);
                Assert.True(panel.TryApply());
                Assert.Empty(changes);
                fields[2].Text = "90";
                Assert.True(panel.TryApply());
                var rotated = Assert.Single(changes);
                Assert.Equal(original.Position,rotated.Position);
                Assert.Equal(original.Scale,rotated.Scale);
                Assert.True(MathF.Abs(Quaternion.Dot(rotated.Rotation!.Value,
                    Quaternion.CreateFromAxisAngle(Vector3.UnitZ,MathF.PI/2))) > .99999f);
                panel.SelectField(LevelTransformField.Scale);
                fields[0].Text = "0";
                Assert.False(panel.TryApply());
                Assert.Single(changes);
                fields[0].Text = "1.25";
                Assert.True(panel.TryApply());
                Assert.Equal(new Vector3(1.25f,3,4),changes[^1].Scale);
                Assert.Equal(rotated.Rotation,changes[^1].Rotation);
                panel.ResetSelected();
                Assert.Equal(original.Scale,changes[^1].Scale);
                Assert.Equal(rotated.Rotation,changes[^1].Rotation);
                var treasure = new LevelPlacementTransform(new(4,5,6),Quaternion.Identity,Vector3.One,true);
                panel.SetSelection(treasure,treasure);
                panel.SelectField(LevelTransformField.Scale);
                Assert.Equal("Scale (uniform)",panel.Controls.OfType<V3ComboBox>().Single().SelectedItem!.ToString());
                fields[0].Text = "1.5";
                fields[1].Text = "invalid hidden field";
                Assert.True(panel.TryApply());
                Assert.Equal(new Vector3(1.5f),changes[^1].Scale);
                Assert.True(changes[^1].UniformScaleOnly);
                Assert.Throws<InvalidDataException>(()=>treasure.WithValue(LevelTransformField.Scale,new(2,1,1)));
                panel.ResetSelected();
                Assert.Equal(Vector3.One,changes[^1].Scale);
                panel.SetSelection(new(new(0,0,0),null,null),new(new(0,0,0),null,null));
                Assert.Single(panel.Controls.OfType<V3ComboBox>().Single().Items.Cast<object>());
                completed.SetResult();
            }
            catch(Exception ex){completed.SetException(ex);}
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(10),TestContext.Current.CancellationToken);
    }
}
