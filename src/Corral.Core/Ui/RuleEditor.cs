using System.Drawing;
using System.Windows.Forms;
using Corral.Fences;
using Corral.Models;

namespace Corral.Ui;

internal sealed class RuleEditor : Form
{
    private sealed record Destination(string Id, string Title);

    private readonly DataGridView _grid = new();
    private readonly CheckBox _existing = new();
    private readonly IReadOnlyList<FenceModel> _fences;
    private readonly Func<List<IconRule>, bool, bool> _commit;
    private readonly Button _up;
    private readonly Button _down;
    private readonly Button _remove;

    public RuleEditor(AppState state, Func<List<IconRule>, bool, bool> commit)
    {
        _fences = state.Fences;
        _commit = commit;
        var theme = Chrome.Current;
        Text = Phrases.Get("menu.rules").TrimEnd('…');
        Font = new Font(Phrases.UiFont, 10f);
        BackColor = Chrome.ColorOf(theme.Page);
        ForeColor = Chrome.ColorOf(theme.Ink);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimizeBox = false;
        MinimumSize = new Size(620, 420);
        ClientSize = new Size(800, 490);
        HandleCreated += (_, _) => Chrome.Caption(Handle);

        var layout = new TableLayoutPanel
        {
            ColumnCount = 1, RowCount = 6, Padding = new Padding(16), Dock = DockStyle.Fill
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < layout.RowCount; i++)
            layout.RowStyles.Add(i == 2 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));

        var hint = new Label { Text = Phrases.Get("rules.hint"), AutoSize = true, Dock = DockStyle.Fill };
        var example = new Label
        {
            Text = Phrases.Get("rules.example"), AutoSize = true, ForeColor = Chrome.ColorOf(theme.Muted),
            Margin = new Padding(3, 5, 3, 10)
        };
        layout.Controls.Add(hint, 0, 0);
        layout.Controls.Add(example, 0, 1);
        ConfigureGrid();
        layout.Controls.Add(_grid, 0, 2);

        var tools = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
        _up = Command("rules.up", () => MoveRow(-1));
        _down = Command("rules.down", () => MoveRow(1));
        _remove = Command("rules.remove", () => EditRows(remove: true));
        tools.Controls.AddRange([Command("rules.add", () => EditRows(remove: false)), _remove, _up, _down,
            Command("rules.reset", () => Fill(IconRules.Defaults(_fences)))]);
        layout.Controls.Add(tools, 0, 3);
        _existing.AutoSize = true;
        _existing.Text = Phrases.Get("rules.apply");
        _existing.Margin = new Padding(3, 12, 3, 10);
        layout.Controls.Add(_existing, 0, 4);
        var actions = new FlowLayoutPanel
        {
            AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Margin = Padding.Empty
        };
        var done = Command("settings.done", SaveRules, primary: true);
        var cancel = Command("dialog.cancel", () => DialogResult = DialogResult.Cancel);
        cancel.DialogResult = DialogResult.Cancel;
        actions.Controls.AddRange([done, cancel]);
        CancelButton = cancel;
        layout.Controls.Add(actions, 0, 5);
        Controls.Add(layout);
        _grid.CurrentCellChanged += (_, _) => UpdateButtons();
        Fill(state.Rules ?? IconRules.Defaults(_fences));
    }

    private void ConfigureGrid()
    {
        var theme = Chrome.Current;
        _grid.Dock = DockStyle.Fill;
        _grid.AllowUserToAddRows = _grid.AllowUserToDeleteRows = _grid.AllowUserToResizeRows = false;
        _grid.RowHeadersVisible = _grid.MultiSelect = _grid.EnableHeadersVisualStyles = false;
        _grid.EditMode = DataGridViewEditMode.EditOnEnter;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        _grid.RowTemplate.Height = 34;
        _grid.BackgroundColor = Chrome.ColorOf(theme.Card);
        _grid.GridColor = Chrome.ColorOf(theme.Line);
        _grid.BorderStyle = BorderStyle.None;
        _grid.DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = _grid.BackgroundColor, ForeColor = ForeColor,
            SelectionBackColor = Chrome.ColorOf(theme.Hover), SelectionForeColor = ForeColor,
            Padding = new Padding(3)
        };
        _grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle(_grid.DefaultCellStyle)
        {
            BackColor = BackColor, ForeColor = Chrome.ColorOf(theme.Muted), Padding = new Padding(4, 8, 4, 8)
        };
        var targets = new List<Destination> { new("", Phrases.Get("rules.skip")) };
        foreach (var fence in _fences.Where(f => f.Kind == FenceKind.Icons))
            targets.Add(new Destination(fence.Id, $"{targets.Count}. {fence.Title}"));
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = Phrases.Get("rules.enabled"), FillWeight = 35, MinimumWidth = 54 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Phrases.Get("rules.include"), FillWeight = 125 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Phrases.Get("rules.exclude"), FillWeight = 100 });
        _grid.Columns.Add(new DataGridViewComboBoxColumn
        {
            HeaderText = Phrases.Get("rules.area"), DataSource = targets, DisplayMember = nameof(Destination.Title),
            ValueMember = nameof(Destination.Id), FlatStyle = FlatStyle.Flat, FillWeight = 110
        });
        foreach (DataGridViewColumn column in _grid.Columns)
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
    }

    private static Button Command(string key, Action action, bool primary = false)
    {
        var theme = Chrome.Current;
        var button = new Button
        {
            Text = Phrases.Get(key), AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlatStyle = FlatStyle.Flat, Padding = new Padding(9, 3, 9, 3), UseVisualStyleBackColor = false,
            BackColor = Chrome.ColorOf(primary ? theme.Primary : theme.Card),
            ForeColor = Chrome.ColorOf(primary ? theme.OnPrimary : theme.Ink)
        };
        button.FlatAppearance.BorderColor = Chrome.ColorOf(theme.Line);
        button.Click += (_, _) => action();
        return button;
    }

    private void UpdateButtons()
    {
        int row = _grid.CurrentCell?.RowIndex ?? -1;
        _remove.Enabled = row >= 0;
        _up.Enabled = row > 0;
        _down.Enabled = row >= 0 && row + 1 < _grid.Rows.Count;
    }

    private void Fill(List<IconRule> rules, int row = 0)
    {
        _grid.Rows.Clear();
        foreach (var rule in rules)
            _grid.Rows.Add(rule.Enabled, rule.Include, rule.Exclude, rule.TargetId);
        if (rules.Count > 0) _grid.CurrentCell = _grid[1, Math.Clamp(row, 0, rules.Count - 1)];
        UpdateButtons();
    }

    internal List<IconRule> Draft()
    {
        _grid.EndEdit();
        return _grid.Rows.Cast<DataGridViewRow>().Select(row => new IconRule
        {
            Enabled = row.Cells[0].Value is true,
            Include = row.Cells[1].Value?.ToString()?.Trim() ?? "",
            Exclude = row.Cells[2].Value?.ToString()?.Trim() ?? "",
            TargetId = row.Cells[3].Value?.ToString() ?? ""
        }).ToList();
    }

    private void EditRows(bool remove)
    {
        var rules = Draft();
        int row = _grid.CurrentCell?.RowIndex ?? -1;
        if (remove)
        {
            if (row < 0) return;
            rules.RemoveAt(row);
        }
        else
        {
            row = rules.FindIndex(r => r.Enabled && r.Include == "*");
            if (row < 0) row = rules.Count;
            rules.Insert(row, new IconRule());
        }
        Fill(rules, row);
        if (!remove) _grid.Focus();
    }

    private void MoveRow(int direction)
    {
        var rules = Draft();
        int row = _grid.CurrentCell?.RowIndex ?? -1;
        int other = row + direction;
        if (row < 0 || (uint)other >= (uint)rules.Count) return;
        (rules[row], rules[other]) = (rules[other], rules[row]);
        Fill(rules, other);
    }

    private void SaveRules()
    {
        var rules = Draft();
        for (int i = 0; i < rules.Count; i++)
        {
            int column = !IconRules.IsValid(rules[i].Include) ? 1 :
                rules[i].Exclude.Length > 0 && !IconRules.IsValid(rules[i].Exclude) ? 2 : 0;
            if (column == 0) continue;
            _grid.CurrentCell = _grid[column, i];
            MessageBox.Show(this, Phrases.Get("rules.error"), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _grid.Focus();
            return;
        }

        if (_commit(rules, _existing.Checked)) DialogResult = DialogResult.OK;
    }
}
