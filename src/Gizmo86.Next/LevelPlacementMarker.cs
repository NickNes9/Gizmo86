using System.Numerics;

enum LevelSceneTool { Select, Move, Rotate, Scale }

/// <summary>Small projected placement handle over either the GPU or software canvas.</summary>
sealed class LevelPlacementMarker : Control
{
    Matrix4x4 camera = Matrix4x4.Identity;
    Quaternion orientation = Quaternion.Identity;
    public Vector2 DragTangent { get; private set; }
    LevelSceneTool tool;
    bool uniformScale;
    bool editable = true;
    public LevelPlacementMarker()
    {
        AccessibleName = "Selected placement gizmo";
        TabStop = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
    }

    public void SetPose(Matrix4x4 rotation, Quaternion placementOrientation, LevelSceneTool currentTool, bool uniformScaleOnly = false, bool canTransform = true)
    {
        camera = rotation;
        orientation = placementOrientation;
        tool = currentTool;
        uniformScale = uniformScaleOnly;
        editable = canTransform;

    }

    public Vector2 AxisDirection(int axis)
    {
        Vector3 world = axis switch { 0 => Vector3.UnitX, 1 => Vector3.UnitY, _ => Vector3.UnitZ };
        if (tool == LevelSceneTool.Scale) world = Vector3.Transform(world,orientation);
        var v = Vector3.TransformNormal(new Vector3(world.X,world.Z,-world.Y),camera);
        return new Vector2(v.X, -v.Y);
    }

    PointF Center => new(ClientSize.Width / 2f, ClientSize.Height / 2f);
    float Length => Math.Min(ClientSize.Width, ClientSize.Height) * .37f;
    PointF End(int axis)
    {
        var v = AxisDirection(axis);
        return new(Center.X + v.X * Length, Center.Y + v.Y * Length);
    }

    public int HitAxis(Point p)
    {
        DragTangent = Vector2.Zero;
        if (!editable || tool == LevelSceneTool.Select) return -1;
        Vector2 cursor = new(p.X,p.Y);
        if (tool == LevelSceneTool.Scale && uniformScale)
            return Vector2.Distance(cursor,new(Center.X,Center.Y)) <= 18 ? 3 : -1;
        if (tool != LevelSceneTool.Rotate && Vector2.Distance(cursor,new(Center.X,Center.Y)) <= 9) return 3;
        float best = 11f;
        int result = -1;
        for (int axis = 0; axis < 3; axis++)
        {
            var path = tool == LevelSceneTool.Rotate ? Ring(axis) :
                new[] { Center, tool == LevelSceneTool.Scale ? ScaleTip(axis) : End(axis) };
            for (int i = 1; i < path.Length; i++)
            {
                Vector2 a = new(path[i-1].X,path[i-1].Y), b = new(path[i].X,path[i].Y);
                Vector2 direction = b-a;
                float length = direction.LengthSquared();
                if (length < .01f) continue;
                float fraction = Math.Clamp(Vector2.Dot(cursor-a,direction)/length,0f,1f);
                float distance = Vector2.Distance(cursor,a+direction*fraction);
                if (distance >= best) continue;
                best = distance;
                result = axis;
                DragTangent = Vector2.Normalize(direction);
            }
        }
        return result;
    }

    PointF ScaleTip(int axis)
    {
        Vector2 direction = AxisDirection(axis);
        float length = Length;
        return new(Center.X + direction.X * length, Center.Y + direction.Y * length);
    }

    PointF[] Ring(int axis)
    {
        Vector3 normal = axis == 0 ? Vector3.UnitX : axis == 1 ? -Vector3.UnitZ : Vector3.UnitY;
        Vector3 basis = axis == 0 ? Vector3.UnitY : Vector3.UnitX;
        Vector3 other = Vector3.Cross(normal,basis);
        var viewRotation = camera;
        return Enumerable.Range(0,65).Select(step =>
        {
            float theta = MathF.Tau * step / 64;
            Vector3 q = Vector3.TransformNormal(basis*MathF.Cos(theta)+other*MathF.Sin(theta),viewRotation);
            return new PointF(Center.X+q.X*Length,Center.Y-q.Y*Length);
        }).ToArray();
    }

    static readonly Color[] AxisColors = [Color.Salmon, Color.LightGreen, Color.DeepSkyBlue];

    IEnumerable<(Color Color, System.Drawing.Drawing2D.GraphicsPath Path)> Shapes()
    {
        for (int i = 0; i < 3; i++)
        {
            if (tool == LevelSceneTool.Select || tool == LevelSceneTool.Scale && uniformScale) break;
            var path = new System.Drawing.Drawing2D.GraphicsPath(System.Drawing.Drawing2D.FillMode.Winding);
            PointF tip = tool == LevelSceneTool.Scale ? ScaleTip(i) : End(i);
            Vector2 direction = new(tip.X-Center.X,tip.Y-Center.Y);
            float span = direction.Length();
            if (tool == LevelSceneTool.Rotate)
            {
                PointF[] ring = Ring(i);
                path.AddLines(ring);
                using var stroke = new Pen(AxisColors[i], 4) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round };
                path.Widen(stroke);
            }
            else if (span > 2f)
            {
                path.AddLine(Center,tip);
                using var stroke = new Pen(AxisColors[i], 4);
                path.Widen(stroke);
                if (tool == LevelSceneTool.Move)
                {
                    Vector2 axis = direction / span;
                    Vector2 side = new(-axis.Y,axis.X);
                    Vector2 end = new(tip.X,tip.Y);
                    Vector2 rear = end-axis*Math.Min(14f,span);
                    path.AddPolygon([tip,new PointF(rear.X+side.X*7,rear.Y+side.Y*7),
                        new PointF(rear.X-side.X*7,rear.Y-side.Y*7)]);
                }
                else path.AddRectangle(new RectangleF(tip.X-5,tip.Y-5,10,10));
                Vector2 labelDirection = direction / span;
                float textSize = Math.Max(10, Font.SizeInPoints * DeviceDpi / 72f);
                PointF label = new(tip.X + labelDirection.X*9 - textSize/2,
                    tip.Y + labelDirection.Y*9 - textSize/2);
                using var letter = new System.Drawing.Drawing2D.GraphicsPath();
                letter.AddString("XYZ"[i].ToString(), FontFamily.GenericSansSerif, (int)FontStyle.Bold,
                    textSize,label,StringFormat.GenericTypographic);
                path.AddPath(letter,false);
            }
            if (path.PointCount == 0) { path.Dispose(); continue; }
            yield return (AxisColors[i],path);
        }

        var center = new System.Drawing.Drawing2D.GraphicsPath(System.Drawing.Drawing2D.FillMode.Alternate);
        if (tool == LevelSceneTool.Scale && uniformScale)
        {
            center.AddRectangle(new RectangleF(Center.X-10,Center.Y-10,20,20));
            center.AddRectangle(new RectangleF(Center.X-6,Center.Y-6,12,12));
        }
        else
        {
            center.AddEllipse(Center.X-5,Center.Y-5,10,10);
            center.AddEllipse(Center.X-2,Center.Y-2,4,4);
        }
        yield return (V3UiTheme.Accent,center);
    }

    // Draw into the viewport framebuffer, after the scene. A transparent child HWND
    // cannot reliably be composited over the OpenGL surface.
    public void DrawOverlay(Graphics graphics)
    {
        var saved = graphics.Save();
        try
        {
            graphics.TranslateTransform(Left, Top);
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            foreach (var (color, path) in Shapes())
            {
                using (path)
                using (var brush = new SolidBrush(editable || tool == LevelSceneTool.Select ? color : Color.FromArgb(155, 165, 178)))
                    graphics.FillPath(brush, path);
            }
        }
        finally { graphics.Restore(saved); }
    }
}
