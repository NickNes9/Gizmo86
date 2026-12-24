using Gizmo86.Core.Models;
using System.Numerics;
using System.Text.Json;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Mods;
using Gizmo86.Core.Scripts;
using System.Globalization;
using System.Security.Cryptography;

sealed partial class Workspace
{
    sealed record GraphChoice(string Id, string Label)
    {
        public override string ToString() => Label;
    }
    sealed record PlatformChoice(PcCollisionMeshPlacementReader.Placement Placement);
    sealed record ScriptConstantChoice(NativeScriptConstant Value)
    {
        public override string ToString() => $"{Value.Kind} #{Value.Index} ({Value.Value})";
    }

    void OpenLevelEditor()
    {
        pageHost.AutoScroll = true;
        string? data = install?.IsPlausible == true ? Path.Combine(install.GameDirectory, "data") : null;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new(Dips(10)) };
        root.RowStyles.Add(new(SizeType.AutoSize)); root.RowStyles.Add(new(SizeType.Percent, 100)); root.RowStyles.Add(new(SizeType.AutoSize));
        // Wrapped toolbars must leave room for camera input on high-DPI displays.
        root.Dock = DockStyle.Top;
        void FitEditor(object? sender, EventArgs e)
        {
            if (root.IsDisposed) return;
            int height = Math.Max(pageHost.ClientSize.Height, Dips(620));
            if (root.Height != height) root.Height = height;
        }
        pageHost.ClientSizeChanged += FitEditor;
        root.Disposed += (_, _) => pageHost.ClientSizeChanged -= FitEditor;
        FitEditor(null, EventArgs.Empty);
        pageHost.Controls.Add(root);
        var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top };
        root.Controls.Add(bar, 0, 0);
        var import = ButtonFor("Import OBJ", null, Dips(125));
        bar.Controls.Add(import);
        var open = ButtonFor("Open .croc", null, Dips(125));
        var save = ButtonFor("Save .croc", null, Dips(125));
        var fit = ButtonFor("Frame scene", null, Dips(110));
        var undo = ButtonFor("Undo", null, Dips(80));
        var redo = ButtonFor("Redo", null, Dips(80));
        bar.Controls.AddRange([open, save, fit, undo, redo]);
        var split = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = Dips(6), BorderStyle = BorderStyle.None };
        root.Controls.Add(split, 0, 1);
        split.SizeChanged += InitialSplit;
        void InitialSplit(object? sender, EventArgs e)
        {
            if (split.Width < Dips(550)) return;
            split.SizeChanged -= InitialSplit; split.SplitterDistance = Dips(225);
        }
        var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new(Dips(5)) };
        left.RowStyles.Add(new(SizeType.AutoSize)); left.RowStyles.Add(new(SizeType.AutoSize));
        left.RowStyles.Add(new(SizeType.AutoSize)); left.RowStyles.Add(new(SizeType.Percent, 100));
        split.Panel1.Controls.Add(left);
        left.Controls.Add(new Label { Text = "Level", AutoSize = true, ForeColor = Muted }, 0, 0);
        var levels = new V3ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Level" };
        left.Controls.Add(levels, 0, 1);
        left.Controls.Add(new Label { Text = "Editable objects", AutoSize = true, ForeColor = Muted, Margin = new(0,Dips(10),0,0) }, 0, 2);
        var list = new TreeView { ShowNodeToolTips = true, HideSelection = false, Dock = DockStyle.Fill, BackColor = PanelColor, ForeColor = Ink, BorderStyle = BorderStyle.None,
            AccessibleName = "Editable level objects" };
        left.Controls.Add(list, 0, 3);
        var tabs = new TabControl { Dock = DockStyle.Fill };
        split.Panel2.Controls.Add(tabs);
        
        var graphTab = new TabPage("Events") { BackColor = Surface };
        var levelTab = new TabPage("Level") { BackColor = Surface };
        var view = new LevelSceneView { Dock = DockStyle.Fill };
        levelTab.Controls.Add(view);
        tabs.TabPages.AddRange([levelTab, graphTab]);
        var nodes = new Dictionary<uint,TreeNode>();
        var meshNodes = new Dictionary<int,TreeNode>();
        CancellationTokenSource? sceneWork = null;
        var info = new Label { Dock = DockStyle.Top, AutoSize = true, ForeColor = Muted };
        var script = new V3TextBox { Dock = DockStyle.Bottom, Multiline = true, ReadOnly = true,
            ScrollBars = ScrollBars.Both, Height = Dips(145), Visible = false, AccessibleName = "Native script (read only)" };
        var inspect = ButtonFor("View script", null, Dips(110));
        
        var transformInspector = new LevelTransformInspector();
        levelTab.Controls.Add(transformInspector);
        transformInspector.BringToFront();
        var platformInspector = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true,
            WrapContents = true, Visible = false, Padding = new(4), AccessibleName = "Platform scale" };
        levelTab.Controls.Add(platformInspector);
        platformInspector.BringToFront();
        platformInspector.Controls.Add(new Label { Text = "Platform scale · X / Y / Z", AutoSize = true, ForeColor = Muted });
        var platformFields = new[] { "X", "Y", "Z" }.Select(axis => new V3TextBox
            { Width = Dips(85), AccessibleName = "Platform scale " + axis }).ToArray();
        platformInspector.Controls.AddRange(platformFields);
        var platformApply = ButtonFor("Apply scale", null, Dips(100));
        var platformReset = ButtonFor("Reset", null, Dips(75));
        var platformFeedback = new Label { AutoSize = true, ForeColor = Muted };
        platformInspector.Controls.AddRange([platformApply,platformReset,platformFeedback]);
        NumericUpDown Number(string label, FlowLayoutPanel host, decimal min, decimal max, decimal value = 0)
        {
            host.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = Muted, Margin = new(4,8,2,0) });
            var n = new NumericUpDown { DecimalPlaces = 2, Minimum = min, Maximum = max, Value = value,
                Width = Dips(95), Increment = .25m, AccessibleName = label };
            host.Controls.Add(n); return n;
        }
        var graphPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        graphPanel.RowStyles.Add(new(SizeType.AutoSize)); graphPanel.RowStyles.Add(new(SizeType.Percent,100)); graphPanel.RowStyles.Add(new(SizeType.AutoSize));
        var eventSplit = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = Dips(6), Panel2Collapsed = true };
        graphTab.Controls.Add(eventSplit);
        eventSplit.Panel1.Controls.Add(graphPanel);
        var nativeHost = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3 };
        nativeHost.ColumnStyles.Add(new(SizeType.Percent,50)); nativeHost.ColumnStyles.Add(new(SizeType.Percent,50));
        nativeHost.RowStyles.Add(new(SizeType.AutoSize)); nativeHost.RowStyles.Add(new(SizeType.Percent,100)); nativeHost.RowStyles.Add(new(SizeType.AutoSize));
        eventSplit.Panel2.Controls.Add(nativeHost);
        nativeHost.Controls.Add(info,0,0); nativeHost.SetColumnSpan(info,2);
        script.Dock = DockStyle.Fill; script.Visible = true;
        nativeHost.Controls.Add(script,0,1);
        var nativeGraph = new ScriptFlowView { Dock = DockStyle.Fill };
        nativeHost.Controls.Add(nativeGraph,1,1);
        var operandBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
        nativeHost.Controls.Add(operandBar,0,2); nativeHost.SetColumnSpan(operandBar,2);
        var constantPicker = new V3ComboBox { Width = Dips(200), DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Script operands" };
        var branchField = new V3ComboBox { Width = Dips(125), DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = "Branch operand", Visible = false };
        var operand = new V3TextBox { Width = Dips(125), AccessibleName = "Operand value", PlaceholderText = "Value or destination" };
        var applyOperand = ButtonFor("Apply operand", null, Dips(125));
        var revertOperand = ButtonFor("Revert operand", null, Dips(125));
        var operandInfo = new Label { AutoSize = true, ForeColor = Muted };
        operandBar.Controls.AddRange([constantPicker,branchField,operand,applyOperand,revertOperand,operandInfo]);
        var graphBar = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        var newGraph = ButtonFor("New portal", null, Dips(115));
        var connect = ButtonFor("Connect", null, Dips(95)); var disconnect = ButtonFor("Disconnect", null, Dips(110));
        var graphApply = ButtonFor("Apply graph", null, Dips(115));
        var useObject = ButtonFor("Use selected object", null, Dips(155));
        var graphPicker = new V3ComboBox { Width = Dips(170), DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = "Saved trigger graphs" };
        graphBar.Controls.AddRange([graphPicker, newGraph, connect, disconnect, graphApply, inspect]);
        graphPanel.Controls.Add(graphBar, 0, 0);
        var graphCanvas = new TriggerGraphCanvas { Dock = DockStyle.Fill };
        graphPanel.Controls.Add(graphCanvas, 0, 1);
        var inspector = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        graphPanel.Controls.Add(inspector, 0, 2);
        var gx = Number("X", inspector, -100000, 100000); var gy = Number("Y", inspector, -100000, 100000);
        var gz = Number("Z", inspector, -100000, 100000); var radius = Number("Radius", inspector, .01m, 100, 3);
        var route = new V3ComboBox { Width = Dips(240), DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Destination entrance" };
        route.FormattingEnabled = true;
        route.DropDownWidth = Dips(420);
        route.Format += (_,e) =>
        {
            if (e.ListItem is ManualLevelRoute r)
                e.Value = Gizmo86.Desktop.ViewModels.PcLevelNames.Resolve(r.Destination) + " · " + r;
        };
        inspector.Controls.Add(route);
        inspector.Controls.Add(useObject);
        var status = new Label { AutoSize = false, Height = Dips(42), ForeColor = Muted, Dock = DockStyle.Top, AutoEllipsis = true };
        root.Controls.Add(status, 0, 2);
        CrocProject project = new();
        bool updating = false, dirty = false, levelLoaded = false;
        LevelMapNode? current = null;
        IReadOnlyList<PcLevelPlacement> objects = [];
        IReadOnlyDictionary<uint,(string LevelSha256,string ModelSha256)> treasureSources = new Dictionary<uint,(string,string)>();
        IReadOnlyList<PcCollisionMeshPlacementReader.Placement> platforms = [];
        var platformScales = new Dictionary<(int Group, int Row),Vector3>();
        string? platformLevelHash = null;
        Dictionary<uint, IReadOnlySet<int>> placementParts = new();
        var edits = new Dictionary<uint, LevelPlacementTransform>();
        var history = new Stack<(uint Id, LevelPlacementTransform Before, LevelPlacementTransform After)>();
        var future = new Stack<(uint Id, LevelPlacementTransform Before, LevelPlacementTransform After)>();
        LevelTriggerGraph? graph = null;
        string? graphId = null;
        bool graphDirty = false;
        byte[]? nativeOriginal = null;
        string? nativeEntry = null;
        NativeScriptGraph? nativeDecoded = null;
        List<NativeScriptEdit> nativeEdits = [];
        string? operandKind = null;
        int operandIndex = -1;
        void Message(string value) => status.Text = value;
        void RefreshHistory() { undo.Enabled = history.Count > 0; redo.Enabled = future.Count > 0; }
        LevelPlacementTransform Original(PcLevelPlacement obj) => treasureSources.ContainsKey(obj.Id)
            ? new(obj.Position,obj.Rotation,Vector3.One,UniformScaleOnly:true)
            : new(obj.Position,obj.Rotation,obj.Scale);
        LevelPlacementTransform Current(PcLevelPlacement obj) => edits.GetValueOrDefault(obj.Id,Original(obj));
        Dictionary<uint,Vector3> CurrentPositions() => objects.ToDictionary(o=>o.Id,o=>Current(o).Position);
        void RefreshSceneTransforms()
        {
            var transforms = new Dictionary<uint, Matrix4x4>();
            foreach (var obj in objects)
                if (edits.TryGetValue(obj.Id, out var value) && Matrix4x4.Invert(Original(obj).Matrix,out var inverse))
                    transforms[obj.Id] = inverse * value.Matrix;
            view.SetPlacementTransforms(transforms);
        }
        void SelectObject(uint? id)
        {
            updating = true;
            try
            {
                view.SelectParts(null);
                int index = levelLoaded && id.HasValue ? objects.ToList().FindIndex(p => p.Id == id && p.PositionOffset >= 0) : -1;
                if (id is uint key) { list.SelectedNode = nodes.GetValueOrDefault(key); list.SelectedNode?.EnsureVisible(); }
                else if (list.SelectedNode?.Tag is PcLevelPlacement) list.SelectedNode = null;
                eventSplit.Panel2Collapsed = true;
                inspect.Enabled = index >= 0 && objects[index].ScriptCrc != 0;
                info.Text = "Select a placement to inspect its position and script.";
                if (index < 0) view.SelectPlacement(null);
                if (list.SelectedNode?.Tag is int partIndex) view.SelectParts(new HashSet<int> { partIndex });
                bool valid = index >= 0;
                transformInspector.SetSelection(valid ? Current(objects[index]) : null,valid ? Original(objects[index]) : null);
                var platform = list.SelectedNode?.Tag as PlatformChoice;
                platformInspector.Visible = !valid && platform != null;
                if (platform != null)
                {
                    var p = platform.Placement;
                    Vector3 scale = platformScales.GetValueOrDefault((p.GroupOffset,p.RowIndex),p.Scale);
                    for (int axis = 0; axis < 3; axis++)
                        platformFields[axis].Text = (axis == 0 ? scale.X : axis == 1 ? scale.Y : scale.Z).ToString("G9",CultureInfo.InvariantCulture);
                    platformFeedback.Text = "Collision-purpose placement · preview unchanged";
                    info.Text = $"{p.ModelName} · row {p.RowIndex}";
                }
                if (valid)
                {
                    var transform = Current(objects[index]);
                    Vector3 p = transform.Position;
                    view.SelectPlacement(transform,objects[index].Id);
                    view.SelectParts(placementParts.GetValueOrDefault(objects[index].Id));
                    var obj = objects[index];
                    info.Text = $"{obj.Name} · {obj.Id:X8}    XYZ   {p.X:0.##}   {p.Y:0.##}   {p.Z:0.##}" +
                        (obj.ScriptCrc == 0 ? "" : $"    Script {obj.ScriptCrc:X8}");

                }
            }
            finally { updating = false; }
            if (tabs.SelectedTab == graphTab) ShowNativeScript();
        }
        bool SetTransform(uint id, LevelPlacementTransform transform, bool record)
        {
            if (!levelLoaded) return false;
            var item = objects.Single(o => o.Id == id && o.PositionOffset >= 0);
            var original = Original(item);
            var before = Current(item);
            if (transform == original) edits.Remove(id); else edits[id] = transform;
            view.SetPlacements(CurrentPositions());
            RefreshSceneTransforms();
            if (record && transform != before) { history.Push((id,before,transform)); future.Clear(); }
            if (transform != before) dirty = true;
            RefreshHistory(); SelectObject(id);
            return true;
        }
        view.TransformChanged += transform =>
        {
            if (!updating && list.SelectedNode?.Tag is PcLevelPlacement item) SetTransform(item.Id,transform,true);
        };
        void ResetOperands()
        {
            nativeOriginal = null; nativeEntry = null; nativeDecoded = null; nativeEdits = [];
            operandKind = null; operandIndex = -1;
            operandBar.Enabled = false; constantPicker.Items.Clear(); branchField.Visible = false;
            branchField.Items.Clear(); operand.Text = ""; operandInfo.Text = "";
        }
        void ShowNativeScript()
        {
            ResetOperands();
            script.Text = ""; nativeGraph.SetDisassembly("");
            if (data == null || list.SelectedNode?.Tag is not PcLevelPlacement item || item.ScriptCrc == 0)
            { eventSplit.Panel2Collapsed = true; return; }
            eventSplit.Panel2Collapsed = false;
            if (eventSplit.Height > Dips(250)) eventSplit.SplitterDistance = eventSplit.Height / 2;
            try
            {
                using var file = File.OpenRead(Path.Combine(data,"scripts.arc"));
                var reader = new Gizmo86.Core.Archives.ArcArchiveReader(file);
                var matches = reader.Read().Entries.Where(e => e.StoredCrc == item.ScriptCrc).ToArray();
                if (matches is not [var entry] || entry.Size is <= 0 or > 4194304)
                    throw new InvalidDataException("No unique supported script for this reference.");
                using var input = reader.OpenEntry(entry);
                byte[] bytes = new byte[checked((int)entry.Size)];
                input.ReadExactly(bytes);
                script.Text = GameScriptDisassembler.Disassemble(bytes,entry.Name);
                nativeGraph.SetDisassembly(script.Text);
                var prior = project.Manifest?.Contributions.SingleOrDefault(c=>c.Type=="native-script" && c.Target=="scripts.arc/"+entry.Name);
                if (prior != null)
                {
                    if (!string.Equals(prior.OriginalSha256,Convert.ToHexString(SHA256.HashData(bytes)),StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Original script differs from this project.");
                    nativeEdits = project.ReadNativeScriptEdits(prior.Id).ToList();
                }
                byte[] edited = nativeEdits.Count == 0 ? bytes : GameScriptDisassembler.ApplyEdits(bytes,nativeEdits);
                nativeDecoded = GameScriptDisassembler.ReadEditableGraph(edited);
                nativeOriginal = bytes; nativeEntry = entry.Name;
                RenderNativeGraph(edited);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or Gizmo86.Core.Archives.ArcFormatException or CrocModPackageException)
            {
                operandInfo.Text = ex.Message;
                if (string.IsNullOrEmpty(script.Text)) script.Text = ex.Message;
            }
        }
        void RenderNativeGraph(byte[] bytes)
        {
            if (nativeEntry == null) return;
            nativeDecoded = GameScriptDisassembler.ReadEditableGraph(bytes);
            script.Text = GameScriptDisassembler.Disassemble(bytes,nativeEntry);
            nativeGraph.SetGraph(nativeDecoded);
            operandBar.Enabled = true;
            constantPicker.Items.Clear();
            foreach (var constant in nativeDecoded.Constants.Take(2048))
                constantPicker.Items.Add(new ScriptConstantChoice(constant));
            constantPicker.SelectedIndex = -1;
            branchField.Visible = false;
            branchField.Items.Clear();
            operandKind = null; operandIndex = -1;
            applyOperand.Enabled = revertOperand.Enabled = false;
            operand.Text = "";
            operandInfo.Text = "Select a conditional node or initial scalar.";
        }
        void SelectOperand(string kind,int index,string value,string description)
        {
            operandKind = kind; operandIndex = index; operand.Text = value;
            operandInfo.Text = description;
            applyOperand.Enabled = true;
            revertOperand.Enabled = nativeEdits.Any(e=>e.Kind==kind && e.Index==index);
        }
        nativeGraph.InstructionSelected += index =>
        {
            if (nativeDecoded?.Instructions.FirstOrDefault(i=>i.Index==index) is not NativeScriptInstruction node) return;
            constantPicker.SelectedIndex = -1;
            branchField.Items.Clear();
            bool hasBranchFields = node.BranchMode != null || node.ConditionStackSlot.HasValue;
            branchField.Visible = hasBranchFields;
            if (hasBranchFields)
            {
                if (node.CanRetarget) branchField.Items.Add("Destination");
                if (node.BranchMode != null) branchField.Items.Add("Condition");
                if (node.ConditionStackSlot.HasValue) branchField.Items.Add("Stack slot");
                if (branchField.Items.Count > 0) branchField.SelectedIndex = 0;
            }
            else
            {
                operandKind=null; operandIndex=-1; operand.Text="";
                applyOperand.Enabled=revertOperand.Enabled=false; operandInfo.Text="This instruction has no supported editable operand.";
            }
        };
        branchField.SelectedIndexChanged += (_,_) =>
        {
            if (nativeGraph.SelectedInstruction is not int index ||
                nativeDecoded?.Instructions.FirstOrDefault(i=>i.Index==index) is not NativeScriptInstruction node) return;
            if (branchField.SelectedItem as string == "Destination" && node.BranchTarget is int target)
                SelectOperand("branch-target",index,target.ToString(CultureInfo.InvariantCulture),"Destination instruction index");
            else if (branchField.SelectedItem as string == "Condition" && node.BranchMode is string condition)
                SelectOperand("branch-mode",index,condition,"Enter if or if-not");
            else if (branchField.SelectedItem as string == "Stack slot" && node.ConditionStackSlot is int slot)
                SelectOperand("condition-slot",index,slot.ToString(CultureInfo.InvariantCulture),
                    $"One-based stack slot (1–{node.ConditionStackDepth})");
        };
        constantPicker.SelectedIndexChanged += (_,_) =>
        {
            if (constantPicker.SelectedItem is ScriptConstantChoice choice)
            {
                var c=choice.Value;
                branchField.Visible = false;
                branchField.Items.Clear();
                SelectOperand(c.Kind,c.Index,c.Value,$"Initial stack slots {string.Join(", ",c.StackSlots)}");
            }
        };
        void CommitOperand(bool revert)
        {
            if (nativeOriginal == null || nativeEntry == null || operandKind == null || operandIndex<0) return;
            try
            {
                string selectedKind = operandKind;
                int selectedIndex = operandIndex;
                var next = nativeEdits.Where(e=>e.Kind!=operandKind || e.Index!=operandIndex).ToList();
                if (!revert) next.Add(new(operandKind,operandIndex,operand.Text.Trim()));
                byte[] bytes = next.Count == 0 ? nativeOriginal : GameScriptDisassembler.ApplyEdits(nativeOriginal,next);
                if (next.Count == 0)
                {
                    var row=project.Rows.FirstOrDefault(r=>r.Target=="scripts.arc/"+nativeEntry && r.ContributionId!=null &&
                        project.Manifest?.Contributions.Any(c=>c.Id==r.ContributionId && c.Type=="native-script")==true);
                    if (row!=null) project.Remove(row);
                }
                else project.SetNativeScriptEdits(nativeEntry,nativeOriginal,next);
                nativeEdits=next; dirty=true;
                RenderNativeGraph(bytes);
                if (selectedKind is "branch-target" or "branch-mode" or "condition-slot")
                {
                    nativeGraph.SelectInstruction(selectedIndex);
                    if (selectedKind == "branch-mode") branchField.SelectedItem = "Condition";
                    if (selectedKind == "condition-slot") branchField.SelectedItem = "Stack slot";
                }
                Message("Script operand saved to the project.");
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or CrocModPackageException or ArgumentException)
            { operandInfo.Text=ex.Message; }
        }
        applyOperand.Click += (_,_) => CommitOperand(false);
        revertOperand.Click += (_,_) => CommitOperand(true);
        inspect.Click += (_,_) => ShowNativeScript();
        tabs.SelectedIndexChanged += (_,_) => { if (tabs.SelectedTab == graphTab) ShowNativeScript(); };
        view.ScenePicked += (id, material) =>
        {
            if (updating) return;
            if (id.HasValue) SelectObject(id);
            else
            {
                list.SelectedNode = material.HasValue ? meshNodes.GetValueOrDefault(material.Value) : null;
                list.SelectedNode?.EnsureVisible();
                SelectObject(null);
            }
        };
        list.KeyDown += (_, e) => { if (e.KeyCode is Keys.F or Keys.Decimal) { view.FrameSelection(); e.SuppressKeyPress = true; } };
        list.AfterSelect += (_,_) => { if (!updating) SelectObject(list.SelectedNode?.Tag is PcLevelPlacement p ? p.Id : null); };
        transformInspector.TransformChanged += value =>
        {
            if (!updating && list.SelectedNode?.Tag is PcLevelPlacement item) SetTransform(item.Id,value,true);
        };
        void SetPlatformScale(bool reset)
        {
            if (updating || list.SelectedNode?.Tag is not PlatformChoice choice) return;
            var p = choice.Placement;
            try
            {
                float Parse(int axis) => float.TryParse(platformFields[axis].Text,NumberStyles.Float,CultureInfo.InvariantCulture,out float n)
                    ? n : throw new InvalidDataException("Enter three finite scale values.");
                Vector3 value = reset ? p.Scale : new(Parse(0),Parse(1),Parse(2));
                if (!(value.X is >= 0.0001f and <= 100000f && value.Y is >= 0.0001f and <= 100000f && value.Z is >= 0.0001f and <= 100000f))
                    throw new InvalidDataException("Scale must be within 0.0001–100000 on every axis.");
                var key = (p.GroupOffset,p.RowIndex);
                if (value == p.Scale) platformScales.Remove(key);
                else
                {
                    if (!platformScales.ContainsKey(key) && platformScales.Count >= 64)
                        throw new InvalidDataException("A level supports up to 64 platform scale edits.");
                    platformScales[key] = value;
                }
                dirty = true;
                SelectObject(null);
                Message("Platform scale updated.");
            }
            catch (InvalidDataException ex) { platformFeedback.Text = ex.Message; }
        }
        platformApply.Click += (_,_) => SetPlatformScale(false);
        platformReset.Click += (_,_) => SetPlatformScale(true);
        view.ToolChanged += tool =>
        {
            if (tool != LevelSceneTool.Select)
                transformInspector.SelectField(tool == LevelSceneTool.Rotate ? LevelTransformField.Rotation :
                    tool == LevelSceneTool.Scale ? LevelTransformField.Scale : LevelTransformField.Position);
        };
        undo.Click += (_,_) => { if (history.TryPeek(out var h) && SetTransform(h.Id,h.Before,false)) { history.Pop(); future.Push(h); RefreshHistory(); } };
        redo.Click += (_,_) => { if (future.TryPeek(out var h) && SetTransform(h.Id,h.After,false)) { future.Pop(); history.Push(h); RefreshHistory(); } };
        fit.Click += (_,_) => view.FrameScene();
        void Flush()
        {
            if (current == null) return;
            if (levelLoaded)
            {
                string target = "levels.arc/" + current.Id;
                CrocProjectRow? Existing(string type) => project.Rows.FirstOrDefault(r => r.Target == target && r.ContributionId != null &&
                    project.Manifest?.Contributions.Any(c => c.Id == r.ContributionId && c.Type == type) == true);
                var moved = new List<LevelObjectMove>();
                var scaled = new List<TreasureScale>();
                foreach (var (id,value) in edits)
                {
                    var original = Original(objects.Single(o=>o.Id==id));
                    var rotation = value.Rotation is Quaternion q && q != original.Rotation
                        ? new LevelObjectRotation(q.X,q.Y,q.Z,q.W) : null;
                    var nativeScale = !value.UniformScaleOnly && value.Scale is Vector3 n && n != original.Scale
                        ? new LevelObjectScale(n.X,n.Y,n.Z) : null;
                    if (value.Position != original.Position || rotation != null || nativeScale != null)
                        moved.Add(new LevelObjectMove(id.ToString("X8"),value.Position.X,value.Position.Y,value.Position.Z)
                        { Rotation=rotation, Scale=nativeScale });
                    if (value.UniformScaleOnly && value.Scale is Vector3 factor && factor != original.Scale)
                    {
                        if (factor.X != factor.Y || factor.X != factor.Z ||
                            !treasureSources.TryGetValue(id,out var source))
                            throw new InvalidDataException("Treasure scale requires a validated uniform source.");
                        scaled.Add(new(id.ToString("X8"),factor.X,source.ModelSha256));
                    }
                }
                if (moved.Count > 0) project.SetLevelMoves(current.Id,moved);
                else if (Existing("placements") is {} moveRow) project.Remove(moveRow);
                if (scaled.Count > 0)
                {
                    uint first = Convert.ToUInt32(scaled[0].Id,16);
                    project.SetTreasureScales(current.Id,treasureSources[first].LevelSha256,scaled);
                }
                else if (Existing("treasure-scale") is {} scaleRow) project.Remove(scaleRow);
                if (platformScales.Count > 0)
                {
                    if (platformLevelHash == null) throw new InvalidDataException("Platform source hash unavailable.");
                    var values = platforms.Where(p => platformScales.ContainsKey((p.GroupOffset,p.RowIndex)))
                        .Select(p => {
                            var v = platformScales[(p.GroupOffset,p.RowIndex)];
                            return new PlatformScale(p.GroupOffset,p.RowIndex,p.ModelCrc,new(v.X,v.Y,v.Z));
                        }).ToArray();
                    project.SetPlatformScales(current.Id,platformLevelHash,values);
                }
                else if (Existing("platform-scale") is {} platformRow) project.Remove(platformRow);
            }
            if (graphDirty && graph != null) { graphId = project.SetTriggerGraph(graph, graphId); graphDirty = false; }
        }
        void ShowGraph(LevelTriggerGraph? value)
        {
            graph = value; graphCanvas.SetGraph(value);
            inspector.Enabled = value != null; connect.Enabled = disconnect.Enabled = graphApply.Enabled = value != null;
            if (value == null) return;
            var a = value.Nodes.Single(n => n.Kind == "enter-area");
            var b = value.Nodes.Single(n => n.Kind == "change-level");
            updating = true;
            gx.Value = Math.Clamp((decimal)a.X,gx.Minimum,gx.Maximum); gy.Value = Math.Clamp((decimal)a.Y,gy.Minimum,gy.Maximum);
            gz.Value = Math.Clamp((decimal)a.Z,gz.Minimum,gz.Maximum); radius.Value = Math.Clamp((decimal)a.Radius,radius.Minimum,radius.Maximum);
            route.SelectedItem = route.Items.Cast<ManualLevelRoute>().FirstOrDefault(r => r.Destination == b.DestinationLevel && r.Selector == b.EntranceSelector);
            updating = false;
        }
        void RefreshGraphPicker(string? selectId)
        {
            bool prior = updating; updating = true;
            try
            {
                graphPicker.Items.Clear();
                if (current == null) return;
                foreach (var row in project.Rows.Where(r => r.Target == $"levels/{current.Crc:X8}" && r.ContributionId != null))
                {
                    var p = JsonSerializer.Deserialize<LevelPortalDefinition>(project.ReadContribution(row.ContributionId!),
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (p == null) continue;
                    var choice = new GraphChoice(row.ContributionId!, $"Portal · {p.X:0.#}, {p.Y:0.#}, {p.Z:0.#}");
                    graphPicker.Items.Add(choice);
                    if (choice.Id == selectId) graphPicker.SelectedItem = choice;
                }
            }
            finally { updating = prior; }
        }
        void SelectGraph(GraphChoice choice)
        {
            var portal = JsonSerializer.Deserialize<LevelPortalDefinition>(project.ReadContribution(choice.Id),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new InvalidDataException("Invalid portal.");
            graphId = choice.Id; graphDirty = false;
            ShowGraph(portal.Graph ?? LevelTriggerGraph.Portal(portal.SourceLevel, portal.DestinationLevel,
                portal.EntranceSelector, portal.X, portal.Y, portal.Z, portal.Radius));
        }
        async Task LoadScene(LevelMapNode node, TreeNode geometry)
        {
            sceneWork?.Cancel(); sceneWork?.Dispose();
            sceneWork = new();
            var token = sceneWork.Token;
            view.SetScene(null);
            placementParts.Clear();
            try
            {
                var result = await Task.Run(() => LevelSceneLoader.Load(data!, node.Id,token),token);
                if (token.IsCancellationRequested || root.IsDisposed) return;
                placementParts = result.Surface.Parts.Select((part,index)=>(part,index))
                    .Where(p=>p.part.PlacementId.HasValue)
                    .GroupBy(p=>p.part.PlacementId!.Value)
                    .ToDictionary(g=>g.Key,g=>(IReadOnlySet<int>)g.Select(p=>p.index).ToHashSet());
                view.SetScene(result.Surface);
                RefreshSceneTransforms();
                view.SetPlacements(CurrentPositions());
                geometry.ToolTipText = result.Summary;
                geometry.Text = $"Meshes · {result.Surface.Parts.Length} parts";
                for (int partIndex = 0; partIndex < result.Surface.Parts.Length; partIndex++)
                {
                    var part = result.Surface.Parts[partIndex];
                    if (part.PlacementId.HasValue) continue;
                    var label = result.Surface.MaterialNames.GetValueOrDefault(part.MaterialId) ?? $"Material {part.MaterialId:X8}";
                    var meshNode = geometry.Nodes.Add($"{partIndex + 1}. {label} - {part.Triangles.Length / 3:N0} triangles");
                    meshNode.Tag = partIndex;
                    meshNodes[partIndex] = meshNode;
                }
                Message(result.Summary);
                if (list.SelectedNode?.Tag is PcLevelPlacement selected)
                    SelectObject(selected.Id);
            }
            catch (OperationCanceledException) { }
            catch (Exception error) when (error is not OutOfMemoryException)
            { if (!token.IsCancellationRequested && !root.IsDisposed) Message("3D view unavailable · " + error.Message); }
        }
        void LoadLevel()
        {
            if (levels.SelectedItem is not LevelMapNode node || data == null) return;
            current = node; levelLoaded = false; edits.Clear(); history.Clear(); future.Clear(); graphDirty = false; graphId = null; ShowGraph(null);
            objects = [];
            platforms = []; platformScales.Clear(); platformLevelHash = null;
            treasureSources = new Dictionary<uint,(string,string)>();
            try
            {
                objects = ReadLevelPlacements(data,node.Id,CancellationToken.None)
                    .Where(p => p.PositionOffset >= 0).GroupBy(p => p.Id).Where(g => g.Count()==1).Select(g => g.First()).ToArray();
                try
                {
                    byte[] platformLevel = Gizmo86.Core.Archives.ArcEntryEditor.Read(Path.Combine(data,"levels.arc"),node.Id);
                    platforms = PcCollisionMeshPlacementReader.Read(platformLevel);
                    platformLevelHash = Convert.ToHexString(SHA256.HashData(platformLevel));
                    var platformPart = project.Manifest?.Contributions.SingleOrDefault(c=>c.Type=="platform-scale" && c.Target=="levels.arc/"+node.Id);
                    if (platformPart != null)
                    {
                        if (!string.Equals(platformPart.OriginalSha256,platformLevelHash,StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("Saved platform scale no longer matches the original level.");
                        foreach (var edit in project.ReadPlatformScales(platformPart.Id))
                        {
                            if (!platforms.Any(p=>p.GroupOffset==edit.GroupOffset && p.RowIndex==edit.RowIndex && p.ModelCrc==edit.ModelCrc))
                                throw new InvalidDataException("Saved platform row no longer matches the original level.");
                            platformScales[(edit.GroupOffset,edit.RowIndex)] = edit.Scale.ToVector();
                        }
                    }
                }
                catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or Gizmo86.Core.Archives.ArcFormatException)
                {
                    platforms = []; platformScales.Clear(); platformLevelHash = null;
                    Message("Platform editing unavailable: " + e.Message);
                }
                try
                {
                    treasureSources = CrocAuthoring.ReadTreasureScaleSources(Path.Combine(data,"levels.arc"),
                        node.Id,Path.Combine(data,"models.arc"));
                }
                catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or Gizmo86.Core.Archives.ArcFormatException)
                {
                    // Position and orientation remain supported when a model failed native scale validation.
                    Message("Treasure scale unavailable: " + e.Message);
                }
                var row = project.Rows.FirstOrDefault(r => r.Target == "levels.arc/" + node.Id && r.ContributionId != null &&
                    project.Manifest?.Contributions.Any(c => c.Id == r.ContributionId && c.Type == "placements") == true);
                if (row?.ContributionId is string rid)
                {
                    var moves = JsonSerializer.Deserialize<LevelObjectMove[]>(project.ReadContribution(rid),
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
                    foreach (var m in moves)
                    {
                        if (!uint.TryParse(m.Id,NumberStyles.HexNumber,null,out uint id) ||
                            objects.FirstOrDefault(o=>o.Id==id) is not PcLevelPlacement obj)
                            throw new InvalidDataException("A saved placement ID was not found in this level.");
                        if (m.Rotation != null && obj.Rotation == null || m.Scale != null && obj.Scale == null)
                            throw new InvalidDataException("Saved transform is unsupported by this placement.");
                        var baseline=Original(obj);
                        edits[id] = baseline with { Position=new(m.X,m.Y,m.Z),
                            Rotation=m.Rotation?.ToQuaternion() ?? baseline.Rotation, Scale=m.Scale?.ToVector() ?? baseline.Scale };
                    }
                }
                var scalePart = project.Manifest?.Contributions.SingleOrDefault(c=>c.Type=="treasure-scale" && c.Target=="levels.arc/"+node.Id);
                if (scalePart != null)
                {
                    foreach (var item in project.ReadTreasureScales(scalePart.Id))
                    {
                        uint id = Convert.ToUInt32(item.Id,16);
                        if (!treasureSources.TryGetValue(id,out var source) ||
                            !string.Equals(source.LevelSha256,scalePart.OriginalSha256,StringComparison.OrdinalIgnoreCase) ||
                            !string.Equals(source.ModelSha256,item.OriginalModelSha256,StringComparison.OrdinalIgnoreCase) ||
                            objects.FirstOrDefault(o=>o.Id==id) is not PcLevelPlacement obj)
                            throw new InvalidDataException("Saved treasure scale no longer matches the selected original archives.");
                        edits[id] = Current(obj).WithValue(LevelTransformField.Scale,new Vector3(item.Scale));
                    }
                }
                levelLoaded = true;
                Message($"{node.Name} · {objects.Count} editable placements");
            }
            catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or Gizmo86.Core.Archives.ArcFormatException)
            { edits.Clear(); treasureSources = new Dictionary<uint,(string,string)>(); Message("Level placements unavailable: " + e.Message); }
            updating = true;
            list.BeginUpdate();
            list.Nodes.Clear(); nodes.Clear(); meshNodes.Clear();
            var geometry = list.Nodes.Add("Level mesh · " + node.Id);
            if (platforms.Count > 0)
            {
                var parent = list.Nodes.Add($"Collision-purpose platforms ({platforms.Count})");
                foreach (var p in platforms)
                {
                    var child = parent.Nodes.Add($"{p.ModelName} · row {p.RowIndex} · {p.GroupOffset:X}");
                    child.Tag = new PlatformChoice(p);
                    child.ToolTipText = $"Model {p.ModelCrc:X8} · measured scale only";
                }
            }
            foreach (var group in objects.GroupBy(p => p.Kind switch
            {
                PcPlacementKind.Explorer or PcPlacementKind.Shaman => "Characters",
                PcPlacementKind.Effector or PcPlacementKind.WebTorchRequirement => "Effectors",
                PcPlacementKind.Idol or PcPlacementKind.GoldIdol or PcPlacementKind.Artifact => "Collectibles",
                _ => "Other placements"
            }))
            {
                var parent = list.Nodes.Add($"{group.Key} ({group.Count()})");
                foreach (var obj in group)
                {
                    var child = parent.Nodes.Add($"{obj.Name} · {obj.Id:X8}");
                    child.Tag = obj; nodes.Add(obj.Id,child);
                    child.ToolTipText = $"ID {obj.Id:X8}" +
                        (obj.ModelCrc is uint model ? $" · Model {model:X8}" : "") +
                        (obj.ScriptCrc != 0 ? $" · Script {obj.ScriptCrc:X8}" : "");
                }
                if (group.Key == "Collectibles") parent.Expand();
            }
            list.EndUpdate();
            _ = LoadScene(node,geometry);
            updating = false; view.SetPlacements(CurrentPositions()); SelectObject(null); RefreshHistory();
            updating = true; route.Items.Clear();
            foreach (var r in ManualLevelRoute.All.Where(r => r.CanUseFrom(node.Crc)).DistinctBy(r => (r.Destination,r.Selector)))
                route.Items.Add(r);
            updating = false;
            newGraph.Enabled = node.Crc != 0 && route.Items.Count > 0;
            RefreshGraphPicker(null);
            if (graphPicker.Items.Count > 0 && graphPicker.Items[0] is GraphChoice first)
            {
                updating = true; graphPicker.SelectedIndex = 0; updating = false;
                SelectGraph(first);
            }
        }
        levels.SelectedIndexChanged += (_,_) =>
        {
            if (updating) return;
            try { Flush(); LoadLevel(); }
            catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or CrocModPackageException)
            {
                updating = true; levels.SelectedItem = current; updating = false; Message(e.Message);
            }
        };
        graphPicker.SelectedIndexChanged += (_,_) =>
        {
            if (updating || graphPicker.SelectedItem is not GraphChoice choice || choice.Id == graphId) return;
            try
            {
                if (graphDirty && graph != null) graphId = project.SetTriggerGraph(graph,graphId);
                SelectGraph(choice);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or CrocModPackageException or JsonException)
            { RefreshGraphPicker(graphId); Message(e.Message); }
        };
        newGraph.Click += (_,_) =>
        {
            if (current == null || route.Items.Count == 0) return;
            if (graphDirty && graph != null)
            {
                try { graphId = project.SetTriggerGraph(graph,graphId); graphDirty = false; }
                catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or CrocModPackageException)
                { Message(e.Message); return; }
            }
            var r = (ManualLevelRoute)route.Items[0]!;
            RefreshGraphPicker(null);
            graphId = null;
            var origin = list.SelectedNode?.Tag is PcLevelPlacement selected
                ? Current(selected).Position : Vector3.Zero;
            ShowGraph(LevelTriggerGraph.Portal(current.Crc,r.Destination,r.Selector,origin.X,origin.Y,origin.Z));
            graphDirty = dirty = true;
        };
        void UpdateGraph()
        {
            if (updating || graph == null) return;
            graph = graph with { Nodes = graph.Nodes.Select(n => n.Kind == "enter-area"
                ? n with { X=(float)gx.Value,Y=(float)gy.Value,Z=(float)gz.Value,Radius=(float)radius.Value }
                : route.SelectedItem is ManualLevelRoute r ? n with { DestinationLevel=r.Destination, EntranceSelector=r.Selector } : n).ToArray() };
            graphCanvas.SetGraph(graph); graphDirty = dirty = true;
        }
        useObject.Click += (_,_) =>
        {
            if (graph == null || list.SelectedNode?.Tag is not PcLevelPlacement p) return;
            Vector3 pos = Current(p).Position;
            gx.Value = Math.Clamp((decimal)pos.X,gx.Minimum,gx.Maximum);
            gy.Value = Math.Clamp((decimal)pos.Y,gy.Minimum,gy.Maximum);
            gz.Value = Math.Clamp((decimal)pos.Z,gz.Minimum,gz.Maximum);
        };
        foreach (var n in new[]{gx,gy,gz,radius}) n.ValueChanged += (_,_) => UpdateGraph();
        route.SelectedIndexChanged += (_,_) => UpdateGraph();
        graphCanvas.Changed += g => { graph = g; graphDirty = dirty = true; };
        connect.Click += (_,_) => graphCanvas.Connect(); disconnect.Click += (_,_) => graphCanvas.Disconnect();
        graphApply.Click += (_,_) =>
        {
            try { if (graph != null) { graphId = project.SetTriggerGraph(graph,graphId); graphDirty = false; dirty = true;
                RefreshGraphPicker(graphId); Message("Graph added to project."); } }
            catch (Exception e) when (e is InvalidDataException or ArgumentException or CrocModPackageException) { Message(e.Message); }
        };
        import.Click += (_,_) =>
        {
            if (data == null) return;
            using var dialog = new OpenFileDialog { Filter = "Edited model with original entry name|*.obj" };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            var old = project.Rows.FirstOrDefault(r => r.Target == "models.arc/" + Path.GetFileNameWithoutExtension(dialog.FileName) && r.ContributionId != null);
            try { project.Import(dialog.FileName,data,replace:old); }
            catch (Exception error) when (error is InvalidDataException or IOException or CrocModPackageException or UnauthorizedAccessException)
            { Message(error.Message); return; }
            var row = project.Rows.Last();
            if (row.ContributionId == null) { Message(row.Status); project.Remove(row); return; }
            dirty = true; Message($"Model replacement added · {row.Target} · applies wherever this model is used.");
        };
        open.Click += async (_,_) =>
        {
            if (dirty && !await ConfirmInlineAsync("Discard unsaved level edits?", "Discard")) return;
            using var dialog = new OpenFileDialog { Filter = "Gizmo mod|*.croc" };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                var next = CrocProject.Open(dialog.FileName, data);
                if (next.Manifest!.Contributions.Where(c => c.Type is "placements" or "treasure-scale" or "platform-scale").GroupBy(c => (c.Type,c.Target)).Any(g => g.Count() > 1))
                {
                    next.Dispose(); Message("Multiple placement files for one level. Consolidate them before editing."); return;
                }
                project.Dispose(); project = next; dirty = false; current = null;
                var first = levels.Items.Cast<LevelMapNode>().FirstOrDefault(n => project.Rows.Any(r =>
                    r.Target == "levels.arc/" + n.Id || r.Target == $"levels/{n.Crc:X8}"));
                updating = true; if (first != null) levels.SelectedItem = first; updating = false;
                LoadLevel();
                Message("Level project opened.");
            }
            catch (Exception e) when (e is IOException or InvalidDataException or CrocModPackageException or System.Text.Json.JsonException)
            { Message(e.Message); }
        };
        save.Click += async (_,_) =>
        {
            if (data == null) return;
            try
            {
                Flush();
                if (project.Manifest == null) { Message("Move an object or add a portal first."); return; }
                using var dialog = new SaveFileDialog { Filter = "Gizmo mod|*.croc", DefaultExt = "croc", AddExtension = true,
                    FileName = project.PackagePath == null ? "level-edits.croc" : Path.GetFileName(project.PackagePath), OverwritePrompt = false,
                    InitialDirectory = project.PackagePath == null ? DefaultModsDirectory : Path.GetDirectoryName(project.PackagePath) };
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                bool exists = File.Exists(dialog.FileName);
                if (exists && !await ConfirmInlineAsync("Replace this mod project?", "Replace")) return;
                var m = project.Manifest!;
                project.Save(dialog.FileName,data,m.Name,m.Author,m.Description,m.Version,exists);
                dirty = false; Message("Saved " + dialog.FileName);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or CrocModPackageException or ArgumentException or System.Text.Json.JsonException)
            { Message(e.Message); }
        };
        root.Disposed += (_,_) => { sceneWork?.Cancel(); sceneWork?.Dispose(); project.Dispose(); };
        if (data != null)
        {
            foreach (var n in MapData.Read().Nodes.Where(n => n.IsLevel).OrderBy(n => n.Name))
                levels.Items.Add(n);
            levels.DisplayMember = nameof(LevelMapNode.Name);
            if (levels.Items.Count > 0) levels.SelectedIndex = 0;
        }
        else Message("Select a PC installation to edit level placements.");
        RefreshHistory(); SelectObject(null);
    }
}
