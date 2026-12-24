using Gizmo86.Core.Models;

/// <summary>Render-surface seam for compiling the production rig panel in a headless test host.</summary>
sealed class ModelViewport : Panel
{
    public int? RigToolsHeight { get; private set; }
    public void SetModel(ModelSurface? model) { }
    public void SetPose(AnimationPoseSample? pose, bool showSkeleton, int? selectedBone, Action? afterRender = null)
        => afterRender?.Invoke();
    public void RefreshRigHierarchy() { }
    public void SetRigToolsHeight(int height) => RigToolsHeight = Math.Max(0, height);
}
