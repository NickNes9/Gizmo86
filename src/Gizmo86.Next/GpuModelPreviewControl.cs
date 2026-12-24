using System.Numerics;
using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;

using OpenTK.Graphics.OpenGL4;

/// <summary>Hardware-backed OpenGL viewport for static asset meshes; callers retain a CPU fallback.</summary>
sealed class GpuModelPreviewControl : Control
{
    const int FloatsPerVertex = 12;
    const string VertexSource = """
        #version 330 core
        layout(location = 0) in vec3 aPosition;
        layout(location = 1) in vec3 aNormal;
        layout(location = 2) in vec2 aUv;
        layout(location = 3) in vec4 aColor;
        out vec3 vNormal;
        out vec2 vUv;
        out vec4 vColor;
        uniform vec3 uCenter;
        uniform vec3 uRight;
        uniform vec3 uUp;
        uniform vec3 uForward;
        uniform vec3 uScale;
        uniform vec2 uPan;
        uniform vec3 uObjectX;
        uniform vec3 uObjectY;
        uniform vec3 uObjectZ;
        uniform vec3 uObjectOffset;
        void main() {
            vec3 p = aPosition.x*uObjectX + aPosition.y*uObjectY + aPosition.z*uObjectZ + uObjectOffset - uCenter;
            mat3 objectBasis = mat3(uObjectX,uObjectY,uObjectZ);
            vec3 normal = transpose(inverse(objectBasis)) * aNormal;
            vec3 view = vec3(dot(p, uRight), dot(p, uUp), dot(p, uForward));
            gl_Position = vec4((view.xy + uPan) * uScale.xy, view.z * uScale.z, 1.0);
            vNormal = vec3(dot(normal, uRight), dot(normal, uUp), dot(normal, uForward));
            vUv = aUv;
            vColor = aColor;
        }
        """;
    const string FragmentSource = """
        #version 330 core
        in vec3 vNormal;
        in vec2 vUv;
        in vec4 vColor;
        uniform sampler2D uTexture;
        uniform int uHasTexture;
        uniform int uHasVertexColors;
        uniform int uUniformAlpha;
        uniform int uMode;
        uniform int uLighting;
        uniform int uWireOverlay;
        out vec4 outColor;
        void main() {
            vec4 base = uMode == 1 ? vec4(0.70, 0.72, 0.75, 1.0) : vec4(0.68, 0.70, 0.73, 1.0);
            if (uWireOverlay == 3) base = vec4(1.0, 72.0/255.0, 56.0/255.0, 1.0);
            else if (uWireOverlay == 2) base = vec4(1.0, 0.52, 0.10, 1.0);
            else if (uWireOverlay != 0) base = vec4(0.035, 0.045, 0.055, 1.0);
            else if ((uMode == 0 || uMode == 3) && uHasTexture != 0) {
                base = texture(uTexture, vUv);
                if (uUniformAlpha == 0 && base.a < 0.5) discard;
            }
            if (uWireOverlay == 0 && uHasVertexColors != 0) base.rgb *= clamp(vColor.rgb, 0.0, 1.0);
            float shade = 1.0;
            if (uWireOverlay == 0 && uLighting != 0) {
                vec3 normal = normalize(vNormal);
                if (!gl_FrontFacing) normal = -normal;
                float key = max(0.0, dot(normal, normalize(vec3(-0.55, 0.72, 0.62))));
                if (uHasVertexColors != 0) {
                    float fill = max(0.0, dot(normal, normalize(vec3(0.62, 0.22, 0.75))));
                    float upperFill = max(0.0, dot(normal, normalize(vec3(-0.12, 0.95, 0.3))));
                    shade = 0.35 + 1.05 * key + 0.65 * fill + 0.45 * upperFill;
                } else shade = 0.3 + 0.7 * key;
            }
            outColor = vec4(base.rgb * shade, base.a);
        }
        """;

    const string OverlayVertex = """
        #version 330 core
        layout(location = 0) in vec2 aPosition;
        layout(location = 1) in vec2 aUv;
        out vec2 vUv;
        void main() { gl_Position = vec4(aPosition, 0.0, 1.0); vUv = aUv; }
        """;
    const string OverlayFragment = """
        #version 330 core
        in vec2 vUv;
        uniform sampler2D uOverlay;
        out vec4 outColor;
        void main() { outColor = texture(uOverlay, vUv); }
        """;
    int overlayProgram, overlayArray, overlayBuffer, overlayTexture;
    Bitmap? overlayBitmap;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    [System.ComponentModel.Browsable(false)]
    public Action<Graphics>? SceneOverlay { get; set; }

    readonly Dictionary<uint, int> textures = [];
    internal sealed record Mesh(ModelSurface Model, float[] Vertices, Batch[] Batches, BoundBatch[] Bounds,
        Vector3 Center, float Radius, Vector3 CenterWithHelpers, float RadiusWithHelpers);

    internal readonly record struct Batch(int PartIndex, uint Material, int First, int Count, bool HasUvs, bool HasColors, bool IsHelper);
    internal readonly record struct BoundBatch(int PartIndex, int First, bool IsHelper);

    Mesh? mesh;
    Mesh? uploadedMesh;
    int centerLocation, rightLocation, upLocation, forwardLocation, scaleLocation, panLocation;
    int objectXLocation, objectYLocation, objectZLocation, objectOffsetLocation;
    int program, vertexArray, vertexBuffer;
    int modeLocation, lightingLocation, textureLocation, hasTextureLocation, hasColorsLocation,
        uniformAlphaLocation, wireOverlayLocation;
    readonly Dictionary<uint, bool> uniformAlpha = [];

    WindowsOpenGlSurface? surface;
    string renderer = "";
    bool attempted, operational, failureRaised;
    float yaw = .65f, pitch = .2f, zoom = 1, panX, panY;
    PreviewRenderMode mode;
    bool showHelpers, lighting = true, showBounds;
    IReadOnlySet<int>? selectedParts;
    IReadOnlyDictionary<uint, Matrix4x4>? placementTransforms;

    public GpuModelPreviewControl()
    {
        Dock = DockStyle.Fill;
        BackColor = V3UiTheme.Input;
        AccessibleName = "GPU model preview";
        Visible = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.Opaque | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ClassStyle = (parameters.ClassStyle & ~0x0080) | 0x0020; // Private device context.
            parameters.Style |= 0x06000000; // Clip siblings and children.
            return parameters;
        }
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        surface?.Dispose();
        surface = null;
        textures.Clear();
        uniformAlpha.Clear();
        uploadedMesh = null;
        program = vertexArray = vertexBuffer = 0;
        overlayProgram = overlayArray = overlayBuffer = overlayTexture = 0;
        overlayBitmap?.Dispose();
        overlayBitmap = null;
        attempted = operational = failureRaised = false;
        base.OnHandleDestroyed(e);
    }

    public string RendererName => renderer;
    public string FailureReason { get; private set; } = "";
    public event Action? RenderingFailed;
    public event Action? FramePresented;

    public bool TryInitialize()
    {
        if (attempted) return operational;
        if (IsDisposed || !IsHandleCreated || !Visible) return false;
        attempted = true;
        try
        {
            surface = new WindowsOpenGlSurface(Handle);
            renderer = GL.GetString(StringName.Renderer) ?? "Unknown renderer";
            string version = GL.GetString(StringName.Version) ?? "";
            if (IsSoftwareRenderer(renderer))
                throw new NotSupportedException($"OpenGL selected a software renderer ({renderer}); using the CPU preview instead.");
            if (VersionMajor(version) < 3 || VersionMajor(version) == 3 && VersionMinor(version) < 3)
                throw new NotSupportedException($"The graphics driver exposes OpenGL {version}; version 3.3 is required.");

            program = CreateProgram(VertexSource, FragmentSource);
            modeLocation = GL.GetUniformLocation(program, "uMode");
            lightingLocation = GL.GetUniformLocation(program, "uLighting");
            textureLocation = GL.GetUniformLocation(program, "uTexture");
            hasTextureLocation = GL.GetUniformLocation(program, "uHasTexture");
            hasColorsLocation = GL.GetUniformLocation(program, "uHasVertexColors");
            uniformAlphaLocation = GL.GetUniformLocation(program, "uUniformAlpha");
            wireOverlayLocation = GL.GetUniformLocation(program, "uWireOverlay");
            centerLocation = GL.GetUniformLocation(program, "uCenter");
            rightLocation = GL.GetUniformLocation(program, "uRight");
            upLocation = GL.GetUniformLocation(program, "uUp");
            forwardLocation = GL.GetUniformLocation(program, "uForward");
            scaleLocation = GL.GetUniformLocation(program, "uScale");
            panLocation = GL.GetUniformLocation(program, "uPan");
            objectXLocation = GL.GetUniformLocation(program, "uObjectX");
            objectYLocation = GL.GetUniformLocation(program, "uObjectY");
            objectZLocation = GL.GetUniformLocation(program, "uObjectZ");
            objectOffsetLocation = GL.GetUniformLocation(program, "uObjectOffset");
            vertexArray = GL.GenVertexArray();
            vertexBuffer = GL.GenBuffer();
            GL.BindVertexArray(vertexArray);
            GL.BindBuffer(BufferTarget.ArrayBuffer, vertexBuffer);
            int stride = FloatsPerVertex * sizeof(float);
            GL.EnableVertexAttribArray(0);
            GL.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, stride, IntPtr.Zero);
            GL.EnableVertexAttribArray(1);
            GL.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, stride, (IntPtr)(3 * sizeof(float)));
            GL.EnableVertexAttribArray(2);
            GL.VertexAttribPointer(2, 2, VertexAttribPointerType.Float, false, stride, (IntPtr)(6 * sizeof(float)));
            GL.EnableVertexAttribArray(3);
            GL.VertexAttribPointer(3, 4, VertexAttribPointerType.Float, false, stride, (IntPtr)(8 * sizeof(float)));
            GL.BindVertexArray(0);
            GL.Enable(EnableCap.DepthTest);
            GL.DepthFunc(DepthFunction.Lequal);
            GL.Disable(EnableCap.CullFace);
            GL.Enable(EnableCap.Blend);
            GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
            operational = true;
            return true;
        }
        catch (Exception error) when (error is not OutOfMemoryException and not StackOverflowException and not AccessViolationException)
        {
            FailureReason = error.Message;
            operational = false;
            ReleaseResources();
            Visible = false;
            return false;
        }
    }

    public void ClearModel()
    {
        mesh = null;
        if (!operational) attempted = failureRaised = false;
    }

    public void SetFrame(Mesh value, float frameYaw, float framePitch, float framePanX, float framePanY,
        float frameZoom, PreviewRenderMode frameMode, bool frameShowHelpers, bool frameLighting, IReadOnlySet<int>? frameSelectedParts = null, IReadOnlyDictionary<uint, Matrix4x4>? framePlacementTransforms = null, bool frameShowBounds = false)
    {
        mesh = value;
        yaw = frameYaw;
        pitch = framePitch;
        panX = framePanX;
        panY = framePanY;
        zoom = frameZoom;
        mode = frameMode;
        showHelpers = frameShowHelpers;
        lighting = frameLighting;
        showBounds = frameShowBounds;
        selectedParts = frameSelectedParts;
        placementTransforms = framePlacementTransforms;
        Invalidate();
    }


    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (mesh is null || ClientSize.Width < 1 || ClientSize.Height < 1) return;
        try
        {
            if (!TryInitialize()) throw new InvalidOperationException(FailureReason);
            surface!.MakeCurrent();
            GL.Viewport(0, 0, ClientSize.Width, ClientSize.Height);
            GL.ClearColor(35f / 255, 38f / 255, 44f / 255, 1);
            GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
            GL.UseProgram(program);
            GL.Uniform1(modeLocation, (int)mode);
            GL.Uniform1(lightingLocation, mode == PreviewRenderMode.Shaded || lighting ? 1 : 0);
            GL.Uniform1(textureLocation, 0);
            GL.ActiveTexture(TextureUnit.Texture0);
            GL.BindVertexArray(vertexArray);
            GL.BindBuffer(BufferTarget.ArrayBuffer, vertexBuffer);
            bool texturedWireframe = mode == PreviewRenderMode.TexturedWireframe;
            GL.Uniform1(wireOverlayLocation, 0);
            GL.PolygonMode(TriangleFace.FrontAndBack,
                mode == PreviewRenderMode.Wireframe ? PolygonMode.Line : PolygonMode.Fill);
            GL.LineWidth(1f);
            DrawMesh(mesh);
            if (texturedWireframe)
            {
                GL.Uniform1(wireOverlayLocation, 1);
                GL.PolygonMode(TriangleFace.FrontAndBack, PolygonMode.Line);
                DrawMesh(mesh);
                GL.Uniform1(wireOverlayLocation, 0);
            }
            if (selectedParts is { Count: > 0 })
            {
                GL.Uniform1(wireOverlayLocation, 2);
                GL.PolygonMode(TriangleFace.FrontAndBack, PolygonMode.Line);
                GL.Enable(EnableCap.PolygonOffsetLine);
                GL.PolygonOffset(-1f, -1f);
                DrawMesh(mesh, selectedParts);
                GL.Disable(EnableCap.PolygonOffsetLine);
                GL.Uniform1(wireOverlayLocation, 0);
            }
            if (showBounds)
            {
                GL.Uniform1(wireOverlayLocation, 3);
                GL.Disable(EnableCap.DepthTest);
                GL.LineWidth(1f);
                int first = -1, count = 0;
                void FlushBounds()
                {
                    if (count == 0) return;
                    GL.DrawArrays(PrimitiveType.Lines, first, count);
                    count = 0;
                }
                foreach (var bound in mesh.Bounds)
                {
                    if (bound.IsHelper && !showHelpers) continue;
                    if (placementTransforms is { Count: > 0 })
                    {
                        FlushBounds();
                        SetObjectTransform(mesh, bound.PartIndex);
                        GL.DrawArrays(PrimitiveType.Lines, bound.First, 24);
                    }
                    else
                    {
                        if (count > 0 && bound.First != first + count) FlushBounds();
                        if (count == 0) first = bound.First;
                        count += 24;
                    }
                }
                FlushBounds();
                GL.Enable(EnableCap.DepthTest);
                GL.Uniform1(wireOverlayLocation, 0);
            }
            GL.PolygonMode(TriangleFace.FrontAndBack, PolygonMode.Fill);
            GL.BindVertexArray(0);
            GL.UseProgram(0);
            if (SceneOverlay is not null) DrawSceneOverlay();
            surface!.Present();
            FramePresented?.Invoke();
        }
        catch (Exception error) when (error is not OutOfMemoryException and not StackOverflowException and not AccessViolationException)
        {
            FailureReason = error.Message;
            operational = false;
            ReleaseResources();
            Visible = false;
            if (!failureRaised)
            {
                failureRaised = true;
                RenderingFailed?.Invoke();
            }
        }
    }

    // Composite the handles in the same framebuffer as the scene, with depth testing
    // disabled. Separate transparent child windows leave trails over a GL surface.
    void DrawSceneOverlay()
    {
        if (SceneOverlay is null) return;
        int width = ClientSize.Width, height = ClientSize.Height;
        if (overlayBitmap is null || overlayBitmap.Width != width || overlayBitmap.Height != height)
        {
            overlayBitmap?.Dispose();
            overlayBitmap = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        }
        using (var graphics = Graphics.FromImage(overlayBitmap))
        {
            graphics.Clear(Color.Transparent);
            SceneOverlay(graphics);
        }
        if (overlayProgram == 0)
        {
            overlayProgram = CreateProgram(OverlayVertex, OverlayFragment);
            overlayArray = GL.GenVertexArray();
            overlayBuffer = GL.GenBuffer();
            overlayTexture = GL.GenTexture();
            GL.BindVertexArray(overlayArray);
            GL.BindBuffer(BufferTarget.ArrayBuffer, overlayBuffer);
            // Bitmap rows run from the top of the screen down.
            float[] quad = [-1, 1, 0, 0, -1, -1, 0, 1, 1, 1, 1, 0, 1, -1, 1, 1];
            GL.BufferData(BufferTarget.ArrayBuffer, quad.Length * sizeof(float), quad, BufferUsageHint.StaticDraw);
            GL.EnableVertexAttribArray(0);
            GL.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, 4 * sizeof(float), IntPtr.Zero);
            GL.EnableVertexAttribArray(1);
            GL.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, 4 * sizeof(float), (IntPtr)(2 * sizeof(float)));
        }
        GL.ActiveTexture(TextureUnit.Texture0);
        GL.BindTexture(TextureTarget.Texture2D, overlayTexture);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Nearest);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Nearest);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        var data = overlayBitmap.LockBits(new Rectangle(0, 0, width, height),
            System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba, width, height, 0,
                OpenTK.Graphics.OpenGL4.PixelFormat.Bgra, PixelType.UnsignedByte, data.Scan0);
        }
        finally { overlayBitmap.UnlockBits(data); }
        GL.Disable(EnableCap.DepthTest);
        GL.UseProgram(overlayProgram);
        GL.Uniform1(GL.GetUniformLocation(overlayProgram, "uOverlay"), 0);
        GL.BindVertexArray(overlayArray);
        GL.DrawArrays(PrimitiveType.TriangleStrip, 0, 4);
        GL.BindVertexArray(0);
        GL.UseProgram(0);
        GL.Enable(EnableCap.DepthTest);
    }

    public static Mesh PrepareMesh(ModelSurface model, CancellationToken token)
    {
        IReadOnlyList<Matrix4x4>? transforms = model.PoseSkinningMatrices;
        if (transforms is null && model.SourceSkeleton is { } source && model.Skeleton is { } target &&
            ModelSkinning.FindMissingPaletteBone(model.Parts, source) is null)
            transforms = ModelSkinning.BuildReferencePoseTransfer(source, target);
        var posed = new Vector3[model.Parts.Length][];
        for (int i = 0; i < posed.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            posed[i] = ModelSkinning.Apply(model.Parts[i], transforms);
        }

        ModelSurfacePreviewVisibility.TryGetFramingSphere(model, posed, false, false, out Vector3 center, out float radius);
        ModelSurfacePreviewVisibility.TryGetFramingSphere(model, posed, true, false, out Vector3 allCenter, out float allRadius);
        Vector3[][] cornerNormals = PreviewCornerNormals.Build(model, posed, token);
        float[] vertices = new float[checked(model.Parts.Sum(part => part.Triangles.Length) * FloatsPerVertex)];
        var batches = new List<Batch>(model.Parts.Length);
        int written = 0;
        for (int partIndex = 0; partIndex < model.Parts.Length; partIndex++)
        {
            token.ThrowIfCancellationRequested();
            SurfacePart part = model.Parts[partIndex];
            Vector3[] positions = posed[partIndex];
            bool hasUvs = part.Uvs.Length == positions.Length;
            bool hasColors = part.VertexColors?.Length == positions.Length;
            bool useNormals = model.TrustSourceNormalsForPreview && part.Normals?.Length == positions.Length;
            Vector3[] smooth = cornerNormals[partIndex];
            int first = written / FloatsPerVertex;
            for (int tri = 0; tri + 2 < part.Triangles.Length; tri += 3)
            {
                if ((tri & 1023) == 0) token.ThrowIfCancellationRequested();
                int a = part.Triangles[tri], b = part.Triangles[tri + 1], c = part.Triangles[tri + 2];
                if ((uint)a >= (uint)positions.Length || (uint)b >= (uint)positions.Length || (uint)c >= (uint)positions.Length)
                    continue;
                Vector3 face = Vector3.Cross(positions[b] - positions[a], positions[c] - positions[a]);
                float length = face.LengthSquared();
                if (!float.IsFinite(length) || length < 1e-12f) continue;
                face /= MathF.Sqrt(length);
                AddVertex(a, tri);
                AddVertex(b, tri + 1);
                AddVertex(c, tri + 2);

                void AddVertex(int index, int corner)
                {
                    Vector3 p = ConvertAxes(positions[index]);
                    Vector3 n = smooth.Length == 0 ? face : smooth[corner];
                    if (useNormals)
                    {
                        Vector3 candidate = part.Normals![index];
                        float normalLength = candidate.LengthSquared();
                        if (float.IsFinite(normalLength) && normalLength > 1e-12f)
                        {
                            candidate /= MathF.Sqrt(normalLength);
                            n = Vector3.Dot(candidate, face) < 0 ? -candidate : candidate;
                        }
                    }
                    n = ConvertAxes(n);
                    Vector2 uv = hasUvs ? part.Uvs[index] : Vector2.Zero;
                    Vector4 color = hasColors ? part.VertexColors![index] : Vector4.One;
                    vertices[written++] = p.X; vertices[written++] = p.Y; vertices[written++] = p.Z;
                    vertices[written++] = n.X; vertices[written++] = n.Y; vertices[written++] = n.Z;
                    vertices[written++] = uv.X; vertices[written++] = uv.Y;
                    vertices[written++] = color.X; vertices[written++] = color.Y;
                    vertices[written++] = color.Z; vertices[written++] = color.W;
                }
            }
            int count = written / FloatsPerVertex - first;
            if (count != 0)
                batches.Add(new(partIndex, part.MaterialId, first, count, hasUvs, hasColors, model.HiddenMaterialIds.Contains(part.MaterialId)));
        }
        var bounds = new List<BoundBatch>();
        var boundVertices = new List<float>();
        ReadOnlySpan<(int A, int B)> edges =
        [(0,1),(0,2),(1,3),(2,3),(4,5),(4,6),(5,7),(6,7),(0,4),(1,5),(2,6),(3,7)];
        for (int i = 0; i < model.Parts.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var part = model.Parts[i];
            if (!ModelSurfacePreviewVisibility.TryGetPartBounds(part, posed[i], out var min, out var max)) continue;
            bounds.Add(new(i, written / FloatsPerVertex + boundVertices.Count / FloatsPerVertex,
                model.HiddenMaterialIds.Contains(part.MaterialId)));
            foreach (var (a, b) in edges)
            {
                AddCorner(a);
                AddCorner(b);
            }
            void AddCorner(int corner)
            {
                Vector3 p = ConvertAxes(new((corner & 1) == 0 ? min.X : max.X,
                    (corner & 2) == 0 ? min.Y : max.Y, (corner & 4) == 0 ? min.Z : max.Z));
                boundVertices.AddRange([p.X,p.Y,p.Z,0,1,0,0,0,1,1,1,1]);
            }
        }
        Array.Resize(ref vertices, checked(written + boundVertices.Count));
        boundVertices.CopyTo(vertices, written);
        return new(model, vertices, batches.ToArray(), bounds.ToArray(), ConvertAxes(center), radius, ConvertAxes(allCenter), allRadius);
    }

    static Vector3 ConvertAxes(Vector3 value) => new(value.X, value.Z, -value.Y);

    void DrawMesh(Mesh current, IReadOnlySet<int>? onlyParts = null)
    {
        float radius = showHelpers ? current.RadiusWithHelpers : current.Radius;
        if (radius < 1e-6f || current.Batches.Length == 0) return;
        if (!ReferenceEquals(uploadedMesh, current))
        {
            foreach (int texture in textures.Values) GL.DeleteTexture(texture);
            textures.Clear();
            uniformAlpha.Clear();
            GL.BufferData(BufferTarget.ArrayBuffer, (IntPtr)((long)current.Vertices.Length * sizeof(float)),
                current.Vertices, BufferUsageHint.StaticDraw);
            var error = GL.GetError();
            if (error != ErrorCode.NoError)
                throw new InvalidOperationException($"GPU mesh upload failed ({error}).");
            uploadedMesh = current;
        }

        Vector3 center = showHelpers ? current.CenterWithHelpers : current.Center;
        Matrix4x4 rotation = Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateRotationX(pitch);
        int width = ClientSize.Width, height = ClientSize.Height;
        float scale = Math.Max(1, Math.Min(width, height) - 8) / radius * Math.Clamp(zoom, .1f, 150f);
        GL.Uniform3(centerLocation, center.X, center.Y, center.Z);
        GL.Uniform3(rightLocation, rotation.M11, rotation.M21, rotation.M31);
        GL.Uniform3(upLocation, rotation.M12, rotation.M22, rotation.M32);
        GL.Uniform3(forwardLocation, rotation.M13, rotation.M23, rotation.M33);
        GL.Uniform3(scaleLocation, scale / width, scale / height, -1f / radius);
        GL.Uniform2(panLocation, panX, panY);
        foreach (Batch batch in current.Batches)
        {
            if (batch.IsHelper && !showHelpers || onlyParts is not null && !onlyParts.Contains(batch.PartIndex)) continue;
            SetObjectTransform(current, batch.PartIndex);
            SurfaceTexture? texture = (mode is PreviewRenderMode.Textured or PreviewRenderMode.TexturedWireframe) && batch.HasUvs
                ? current.Model.Textures.GetValueOrDefault(batch.Material) : null;
            GL.Uniform1(hasTextureLocation, texture is null ? 0 : 1);
            GL.Uniform1(hasColorsLocation, batch.HasColors ? 1 : 0);
            GL.BindTexture(TextureTarget.Texture2D, texture is null ? 0 : GetTexture(batch.Material, texture));
            GL.Uniform1(uniformAlphaLocation, texture is not null && uniformAlpha[batch.Material] ? 1 : 0);
            GL.DrawArrays(PrimitiveType.Triangles, batch.First, batch.Count);
        }
    }

    void SetObjectTransform(Mesh current, int partIndex)
    {
        var transform = current.Model.Parts[partIndex].PlacementId is uint placement && placementTransforms is not null
            ? placementTransforms.GetValueOrDefault(placement, Matrix4x4.Identity) : Matrix4x4.Identity;
        Vector3 x = ConvertAxes(Vector3.TransformNormal(Vector3.UnitX, transform));
        Vector3 y = ConvertAxes(Vector3.TransformNormal(Vector3.UnitZ, transform));
        Vector3 z = ConvertAxes(Vector3.TransformNormal(-Vector3.UnitY, transform));
        Vector3 offset = ConvertAxes(transform.Translation);
        GL.Uniform3(objectXLocation,x.X,x.Y,x.Z);
        GL.Uniform3(objectYLocation,y.X,y.Y,y.Z);
        GL.Uniform3(objectZLocation,z.X,z.Y,z.Z);
        GL.Uniform3(objectOffsetLocation,offset.X,offset.Y,offset.Z);
    }


    int GetTexture(uint material, SurfaceTexture texture)
    {
        if (textures.TryGetValue(material, out int id)) return id;
        id = GL.GenTexture();
        GL.BindTexture(TextureTarget.Texture2D, id);
        GL.PixelStore(PixelStoreParameter.UnpackAlignment, 1);
        GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba8, texture.Width, texture.Height,
            0, OpenTK.Graphics.OpenGL4.PixelFormat.Rgba, PixelType.UnsignedByte, texture.Rgba);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.Repeat);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.Repeat);
        textures.Add(material, id);
        uniformAlpha.Add(material, ModelSurfaceRasterizer.TryGetUniformIntermediateAlpha(texture, out _));
        return id;
    }

    static int CreateProgram(string vertex, string fragment)
    {
        int vs = 0, fs = 0, result = 0;
        try
        {
            vs = Compile(ShaderType.VertexShader, vertex);
            fs = Compile(ShaderType.FragmentShader, fragment);
            result = GL.CreateProgram();
            GL.AttachShader(result, vs);
            GL.AttachShader(result, fs);
            GL.LinkProgram(result);
            GL.GetProgram(result, GetProgramParameterName.LinkStatus, out int linked);
            if (linked == 0) throw new InvalidOperationException("GPU preview shader could not link: " + GL.GetProgramInfoLog(result));
            return result;
        }
        catch
        {
            if (result != 0) GL.DeleteProgram(result);
            throw;
        }
        finally
        {
            if (vs != 0) GL.DeleteShader(vs);
            if (fs != 0) GL.DeleteShader(fs);
        }
    }

    static int Compile(ShaderType type, string source)
    {
        int shader = GL.CreateShader(type);
        GL.ShaderSource(shader, source);
        GL.CompileShader(shader);
        GL.GetShader(shader, ShaderParameter.CompileStatus, out int compiled);
        if (compiled != 0) return shader;
        string detail = GL.GetShaderInfoLog(shader);
        GL.DeleteShader(shader);
        throw new InvalidOperationException("GPU preview shader could not compile: " + detail);
    }

    static bool IsSoftwareRenderer(string value) => value.Contains("Microsoft Basic Render", StringComparison.OrdinalIgnoreCase) ||
        value.Contains("GDI Generic", StringComparison.OrdinalIgnoreCase) || value.Contains("llvmpipe", StringComparison.OrdinalIgnoreCase) ||
        value.Contains("softpipe", StringComparison.OrdinalIgnoreCase) || value.Contains("swrast", StringComparison.OrdinalIgnoreCase);

    static int VersionMajor(string text)
    {
        string[] parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Select(part => part.Split('.')).Where(part => part.Length >= 2 && int.TryParse(part[0], out _) &&
            int.TryParse(part[1], out _)).Select(part => int.Parse(part[0])).FirstOrDefault();
    }

    static int VersionMinor(string text)
    {
        string[] parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Select(part => part.Split('.')).Where(part => part.Length >= 2 && int.TryParse(part[0], out _) &&
            int.TryParse(part[1], out _)).Select(part => int.Parse(part[1])).FirstOrDefault();
    }

    void ReleaseResources()
    {
        // Deleting the context releases all GPU objects allocated in it.
        surface?.Dispose();
        surface = null;
        textures.Clear();
        uniformAlpha.Clear();
        uploadedMesh = null;
        vertexBuffer = vertexArray = program = 0;
        overlayProgram = overlayArray = overlayBuffer = overlayTexture = 0;
        overlayBitmap?.Dispose();
        overlayBitmap = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ReleaseResources();
        base.Dispose(disposing);
    }
}
