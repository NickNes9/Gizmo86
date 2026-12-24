using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;
using Gizmo86.Core.Scripts;

sealed class ScriptFlowView : ScrollableControl
{
    sealed record Step(int Index, string Text, int? Branch, bool FallsThrough);
    Step[] steps = [];
    const int RowHeight = 56;
    const int MaximumNodes = 512;
    bool selectable;
    public int? SelectedInstruction { get; private set; }
    public event Action<int>? InstructionSelected;

    public ScriptFlowView()
    {
        AutoScroll = true;
        DoubleBuffered = true;
        BackColor = V3UiTheme.Input;
        AccessibleName = "Decoded native instruction flow (read-only)";
        TabStop = true;
    }

    public void SetGraph(NativeScriptGraph graph)
    {
        steps = graph.Instructions.Take(MaximumNodes).Select(i => new Step(i.Index, i.Text,
            i.BranchTarget, FallsThrough(i.Text))).ToArray();
        selectable = true;
        AccessibleName = "Decoded native instruction flow, select an instruction to inspect supported operands";
        RefreshSteps();
    }

    public void SetDisassembly(string text)
    {
        var instruction = new Regex(@"^\s*(\d+)\s+@0x[0-9A-Fa-f]+\s+(.+?)\s+\[raw ", RegexOptions.Multiline);
        var branch = new Regex(@"instruction #(\d+)");
        var matches = instruction.Matches(text).Cast<Match>().Take(MaximumNodes).ToArray();
        int nextBlock = matches.Length > 1 ? Array.FindIndex(matches, 1, m => m.Groups[1].Value == "0000") : -1;
        if (nextBlock > 0) matches = matches[..nextBlock];
        steps = matches.Select(m =>
        {
            string op = m.Groups[2].Value;
            var target = branch.Match(op);
            return new Step(int.Parse(m.Groups[1].Value), op, target.Success ? int.Parse(target.Groups[1].Value) : null,
                FallsThrough(op));
        }).ToArray();
        selectable = false;
        AccessibleName = "Decoded native instruction flow (read-only)";
        RefreshSteps();
    }

    static bool FallsThrough(string op) => !op.StartsWith("exit") && !op.StartsWith("goto ") &&
        !op.StartsWith("unknown opcode");

    void RefreshSteps()
    {
        SelectedInstruction = null;
        AutoScrollMinSize = new Size(260, 40 + steps.Length * RowHeight);
        AutoScrollPosition = Point.Empty;
        Invalidate();
    }

    public void SelectInstruction(int index)
    {
        int row = Array.FindIndex(steps, step => step.Index == index);
        if (!selectable || row < 0) return;
        SelectedInstruction = index;
        int top = 32 + row * RowHeight;
        int scroll = -AutoScrollPosition.Y;
        int viewport = ClientSize.Height;
        if (top < scroll) AutoScrollPosition = new Point(-AutoScrollPosition.X, top);
        else if (top + RowHeight > scroll + viewport)
            AutoScrollPosition = new Point(-AutoScrollPosition.X, Math.Max(0, top + RowHeight - viewport));
        Invalidate();
        InstructionSelected?.Invoke(index);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        int y = e.Y - AutoScrollPosition.Y - 32;
        int row = y / RowHeight;
        if (selectable && e.Button == MouseButtons.Left && y >= 0 && y % RowHeight < 42 && row < steps.Length)
        {
            Focus();
            SelectInstruction(steps[row].Index);
        }
    }

    protected override bool IsInputKey(Keys keyData) => selectable && (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or
        Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!selectable || steps.Length == 0) return;
        int row = Array.FindIndex(steps, step => step.Index == SelectedInstruction);
        int page = Math.Max(1, ClientSize.Height / RowHeight);
        int destination = e.KeyCode switch
        {
            Keys.Up => Math.Max(0, row - 1), Keys.Down => Math.Min(steps.Length - 1, row + 1),
            Keys.Home => 0, Keys.End => steps.Length - 1,
            Keys.PageUp => Math.Max(0, row - page), Keys.PageDown => Math.Min(steps.Length - 1, row + page),
            _ => -1
        };
        if (destination < 0) return;
        e.Handled = true;
        SelectInstruction(steps[destination].Index);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.TranslateTransform(AutoScrollPosition.X, AutoScrollPosition.Y);
        using var link = new Pen(Color.FromArgb(136,150,166), 1.5f) { EndCap = LineCap.ArrowAnchor };
        using var jump = new Pen(V3UiTheme.Accent, 1.5f) { EndCap = LineCap.ArrowAnchor };
        using var box = new SolidBrush(V3UiTheme.Raised);
        using var ink = new SolidBrush(V3UiTheme.Text);
        var widths = Math.Max(140, ClientSize.Width - 80);
        if (steps.Length == 0) { g.DrawString("No decoded instruction flow.", Font, ink, 10, 10); return; }
        g.DrawString(selectable ? "Native instruction flow (up to 512) · select an instruction" :
            "Native instruction flow - first block (up to 512)", Font, ink, 10, 10);
        var rows = steps.Select((s,i) => (s.Index,i)).GroupBy(x=>x.Index).ToDictionary(x=>x.Key,x=>x.First().i);
        for (int i=0;i<steps.Length;i++)
        {
            int y=32+i*RowHeight;
            var r=new RectangleF(10,y,widths,42);
            if (steps[i].FallsThrough && i+1<steps.Length && steps[i+1].Index==steps[i].Index+1)
                g.DrawLine(link,r.Left+20,r.Bottom,r.Left+20,y+RowHeight);
            if (steps[i].Branch is int dest && rows.TryGetValue(dest,out int row))
            {
                float x=r.Right+12;
                g.DrawLines(jump,new PointF[] { new(r.Right,y+20),new(x,y+20),new(x,32+row*RowHeight+20),new(r.Right,32+row*RowHeight+20) });
            }
            g.FillRectangle(box,r);
            g.DrawRectangle(SelectedInstruction == steps[i].Index ? jump : Pens.DimGray,r.X,r.Y,r.Width,r.Height);
            using var format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter };
            g.DrawString($"{steps[i].Index:D4}  {steps[i].Text}",Font,ink,new RectangleF(r.X+5,r.Y+4,r.Width-10,r.Height-8),format);
        }
    }
}
