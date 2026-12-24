using System.Numerics;
using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class LevelPlacementGizmoTests
{
    [Fact]
    public async Task UniformModelScaleHasASeparateCenterHandle()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                using var marker = new LevelPlacementMarker { Size = new Size(176,176) };
                marker.SetPose(Matrix4x4.Identity,Quaternion.Identity,LevelSceneTool.Scale,uniformScaleOnly:true);
                Assert.Equal(3,marker.HitAxis(new Point(88,88)));
                Assert.Equal(-1,marker.HitAxis(new Point(140,88)));
                using var bitmap = new Bitmap(marker.Width,marker.Height);
                using var graphics = Graphics.FromImage(bitmap);
                marker.DrawOverlay(graphics);
                Assert.Equal(0,bitmap.GetPixel(140,88).A);
                done.SetResult();
            }
            catch(Exception e) { done.SetException(e); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await done.Task.WaitAsync(TimeSpan.FromSeconds(10),TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("Move",false)]
    [InlineData("Rotate",false)]
    [InlineData("Scale",false)]
    [InlineData("Move",true)]
    [InlineData("Rotate",true)]
    [InlineData("Scale",true)]
    public async Task ColoredHandlesOccupyOnlyTheirOwnPixels(string mode,bool topView)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                using var marker = new LevelPlacementMarker { Size = new Size(176,176) };
                marker.SetPose(topView ? Matrix4x4.CreateRotationX(MathF.PI/2) : Matrix4x4.CreateRotationY(.63f)*Matrix4x4.CreateRotationX(.38f),
                    Quaternion.Identity,Enum.Parse<LevelSceneTool>(mode));
                using var bitmap = new Bitmap(marker.Width,marker.Height);
                using (var graphics = Graphics.FromImage(bitmap)) marker.DrawOverlay(graphics);
                Assert.Equal(0,bitmap.GetPixel(10,10).A);
                int painted = 0;
                var axes = new HashSet<int>();
                var colors = new[]{Color.Salmon.ToArgb(),Color.LightGreen.ToArgb(),Color.DeepSkyBlue.ToArgb()};
                for (int y=0;y<marker.Height;y++)
                for (int x=0;x<marker.Width;x++)
                {
                    var pixel = bitmap.GetPixel(x,y);
                    if (pixel.A == 0) continue;
                    painted++;
                    if(colors.Contains(pixel.ToArgb())) axes.Add(pixel.ToArgb());
                }
                Assert.InRange(painted,200,6500);
                Assert.InRange(axes.Count,topView ? 2 : 3,3);
                if(mode!="Rotate")Assert.Equal(3,marker.HitAxis(new Point(88,88)));
                done.SetResult();
            }
            catch(Exception ex){done.SetException(ex);}
        }) { IsBackground=true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await done.Task.WaitAsync(TimeSpan.FromSeconds(10),TestContext.Current.CancellationToken);
    }
}
