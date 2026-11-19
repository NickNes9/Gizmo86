using System.Numerics;
using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;
using OpenTK.GLControl;
using OpenTK.Graphics.OpenGL4;

/// <summary>Hardware-backed OpenGL viewport for static asset meshes; callers retain a CPU fallback.</summary>
sealed class GpuModelPreviewControl : GLControl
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
        void main() { gl_Position = vec4(aPosition, 1.0); vNormal = aNormal; vUv = aUv; vColor = aColor; }
        """;
    const string FragmentSource = """
        #version 330 core
        in vec3 vNormal;
        in vec2 vUv;
        in vec4 vColor;
        uniform sampler2D uTexture;
        uniform int uHasTexture;
        uniform int uHasVertexColors;
        uniform int uMode;
        uniform int uLighting;
        out vec4 outColor;
        void main() {
            vec4 base = uMode == 1 ? vec4(0.70, 0.72, 0.75, 1.0) : vec4(0.68, 0.70, 0.73, 1.0);
            if (uMode == 0 && uHasTexture != 0) {
                base = texture(uTexture, vUv);
                if (base.a < 0.5) discard;
            }
            if (uHasVertexColors != 0) base.rgb *= clamp(vColor.rgb, 0.0, 1.0);
            float shade = 1.0;
            if (uLighting != 0) {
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

    readonly Dictionary<uint, int> textures = [];
    readonly List<Vector3[]> posed = [];
    int program, vertexArray, vertexBuffer;
    int modeLocation, lightingLocation, textureLocation, hasTextureLocation, hasColorsLocation;
    ModelSurface? surface;
    string renderer = "";
    bool attempted, operational, failureRaised;
    float yaw = .65f, pitch = .2f, zoom = 1, panX, panY;
    PreviewRenderMode mode;
    bool showHelpers, lighting = true;

    public GpuModelPreviewControl()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.FromArgb(17, 20, 19);
        AccessibleName = "GPU model preview";
        Visible = false;
    }

    public string RendererName => renderer;
    public string FailureReason { get; private set; } = "";
    public event Action? RenderingFailed;

    public bool TryInitialize()
    {
        if (attempted) return operational;
        if (IsDisposed || FindForm() is not { IsHandleCreated: true, Visible: true }) return false;
        attempted = true;
        try
        {
            Visible = true;
            if (!IsHandleCreated) CreateControl();
            MakeCurrent();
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

    public void SetFrame(ModelSurface value, float frameYaw, float framePitch, float framePanX, float framePanY,
        float frameZoom, PreviewRenderMode frameMode, bool frameShowHelpers, bool frameLighting)
    {
        if (!ReferenceEquals(surface, value))
        {
            if (operational)
            {
                MakeCurrent();
                foreach (int texture in textures.Values) GL.DeleteTexture(texture);
            }
            textures.Clear();
            posed.Clear();
            IReadOnlyList<Matrix4x4>? transforms = value.PoseSkinningMatrices;
            if (transforms is null && value.SourceSkeleton is { } source && value.Skeleton is { } target &&
                ModelSkinning.FindMissingPaletteBone(value.Parts, source) is null)
                transforms = ModelSkinning.BuildReferencePoseTransfer(source, target);
            foreach (SurfacePart part in value.Parts) posed.Add(ModelSkinning.Apply(part, transforms));
            surface = value;
        }
        yaw = frameYaw;
        pitch = framePitch;
        panX = framePanX;
        panY = framePanY;
        zoom = frameZoom;
        mode = frameMode;
        showHelpers = frameShowHelpers;
        lighting = frameLighting;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!TryInitialize() || surface is null || ClientSize.Width < 1 || ClientSize.Height < 1) return;
        try
        {
            MakeCurrent();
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
            GL.PolygonMode(TriangleFace.FrontAndBack, mode == PreviewRenderMode.Wireframe ? PolygonMode.Line : PolygonMode.Fill);
            GL.LineWidth(1f);
            DrawParts(surface);
            GL.PolygonMode(TriangleFace.FrontAndBack, PolygonMode.Fill);
            GL.BindVertexArray(0);
            GL.UseProgram(0);
            SwapBuffers();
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

    void DrawParts(ModelSurface model)
    {
        Vector3 min = new(float.PositiveInfinity), max = new(float.NegativeInfinity);
        for (int partIndex = 0; partIndex < model.Parts.Length; partIndex++)
        {
            SurfacePart part = model.Parts[partIndex];
            if (!ModelSurfacePreviewVisibility.IsPartVisible(model, part.MaterialId, showHelpers, helpersOnly: false)) continue;
            foreach (Vector3 point in posed[partIndex]) { min = Vector3.Min(min, point); max = Vector3.Max(max, point); }
        }
        if (!float.IsFinite(min.X) || !float.IsFinite(max.X)) return;
        Vector3 center = (min + max) * .5f;
        float radius = (max - min).Length() * .5f;
        if (!float.IsFinite(radius) || radius < 1e-6f) return;
        float scale = Math.Min(ClientSize.Width, ClientSize.Height) / (2 * radius) * Math.Clamp(zoom, .1f, 10f);
        Matrix4x4 rotation = Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateRotationX(pitch);
        int width = ClientSize.Width, height = ClientSize.Height;

        for (int partIndex = 0; partIndex < model.Parts.Length; partIndex++)
        {
            SurfacePart part = model.Parts[partIndex];
            if (part.Triangles.Length < 3 || !ModelSurfacePreviewVisibility.IsPartVisible(model, part.MaterialId, showHelpers, helpersOnly: false)) continue;
            SurfaceTexture? texture = model.Textures.GetValueOrDefault(part.MaterialId);
            bool hasTexture = mode == PreviewRenderMode.Textured && texture is not null &&
                part.Uvs.Length == part.Positions.Length;
            int textureId = hasTexture ? GetTexture(part.MaterialId, texture!) : 0;
            bool hasColors = part.VertexColors is { } colors && colors.Length == part.Positions.Length;
            var vertices = new List<float>(checked(part.Triangles.Length * FloatsPerVertex));
            Vector3[] camera = new Vector3[posed[partIndex].Length];
            for (int i = 0; i < camera.Length; i++)
            {
                Vector3 local = posed[partIndex][i] - center;
                camera[i] = Vector3.Transform(new Vector3(local.X, local.Z, -local.Y), rotation);
            }
            for (int tri = 0; tri + 2 < part.Triangles.Length; tri += 3)
            {
                int ia = part.Triangles[tri], ib = part.Triangles[tri + 1], ic = part.Triangles[tri + 2];
                Vector3 face = Vector3.Cross(camera[ib] - camera[ia], camera[ic] - camera[ia]);
                if (face.LengthSquared() < 1e-12f) continue;
                face = Vector3.Normalize(face);
                Vector3 na = face, nb = face, nc = face;
                if (model.TrustSourceNormalsForPreview && part.Normals is { } normals && normals.Length == camera.Length)
                {
                    na = TransformNormal(normals[ia], rotation);
                    nb = TransformNormal(normals[ib], rotation);
                    nc = TransformNormal(normals[ic], rotation);
                    Vector3 average = na + nb + nc;
                    if (average.LengthSquared() > 1e-12f && Math.Abs(average.Z) > 1e-5f && average.Z < 0)
                    { na = -na; nb = -nb; nc = -nc; }
                }
                AddVertex(ia, na); AddVertex(ib, nb); AddVertex(ic, nc);

                void AddVertex(int index, Vector3 normal)
                {
                    Vector3 point = camera[index];
                    vertices.Add((point.X + panX) * scale * 2 / width);
                    vertices.Add((point.Y + panY) * scale * 2 / height);
                    vertices.Add(-point.Z / radius);
                    vertices.Add(normal.X); vertices.Add(normal.Y); vertices.Add(normal.Z);
                    Vector2 uv = hasTexture ? part.Uvs[index] : Vector2.Zero;
                    vertices.Add(uv.X); vertices.Add(uv.Y);
                    Vector4 color = hasColors ? part.VertexColors![index] : Vector4.One;
                    vertices.Add(color.X); vertices.Add(color.Y); vertices.Add(color.Z); vertices.Add(color.W);
                }
            }
            if (vertices.Count == 0) continue;
            float[] payload = vertices.ToArray();
            GL.BufferData(BufferTarget.ArrayBuffer, (IntPtr)(payload.Length * sizeof(float)), payload, BufferUsageHint.StreamDraw);
            GL.Uniform1(hasTextureLocation, hasTexture ? 1 : 0);
            GL.Uniform1(hasColorsLocation, hasColors ? 1 : 0);
            GL.BindTexture(TextureTarget.Texture2D, textureId);
            GL.DrawArrays(PrimitiveType.Triangles, 0, payload.Length / FloatsPerVertex);
        }
    }

    int GetTexture(uint material, SurfaceTexture texture)
    {
        if (textures.TryGetValue(material, out int id)) return id;
        id = GL.GenTexture();
        GL.BindTexture(TextureTarget.Texture2D, id);
        GL.PixelStore(PixelStoreParameter.UnpackAlignment, 1);
        GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba8, texture.Width, texture.Height,
            0, OpenTK.Graphics.OpenGL4.PixelFormat.Rgba, PixelType.UnsignedByte, texture.Rgba);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Nearest);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Nearest);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.Repeat);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.Repeat);
        textures.Add(material, id);
        return id;
    }

    static Vector3 TransformNormal(Vector3 normal, Matrix4x4 rotation)
    {
        Vector3 converted = Vector3.TransformNormal(new Vector3(normal.X, normal.Z, -normal.Y), rotation);
        return converted.LengthSquared() > 1e-12f ? Vector3.Normalize(converted) : Vector3.UnitZ;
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
        if (!IsHandleCreated) return;
        try
        {
            MakeCurrent();
            foreach (int texture in textures.Values) GL.DeleteTexture(texture);
            if (vertexBuffer != 0) GL.DeleteBuffer(vertexBuffer);
            if (vertexArray != 0) GL.DeleteVertexArray(vertexArray);
            if (program != 0) GL.DeleteProgram(program);
        }
        catch (Exception error) when (error is not OutOfMemoryException and not StackOverflowException and not AccessViolationException) { }
        textures.Clear();
        vertexBuffer = vertexArray = program = 0;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ReleaseResources();
        base.Dispose(disposing);
    }
}
