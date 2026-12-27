using Corral.Models;
using Corral.Ui;

namespace Corral.Fences;

internal sealed class FenceMenu
{
    public event Action? RollupRequested;
    public event Action? CloseRequested;
    public event Action? RenameRequested;
    public event Action? StyleRequested;
    public event Action<SortMode>? SortRequested;
    public event Action? KeepVisibleRequested;
    public event Action? PortalRequested;

    public void Rollup() => RollupRequested?.Invoke();

    public void Show(FenceModel model, PixelPoint cursor)
    {
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Closed += (_, _) => menu.Dispose();
        MenuLook.Prepare(menu);
        menu.Items.Add(Command(Phrases.Get("menu.rename"), () => RenameRequested?.Invoke()));
        menu.Items.Add(Command(Phrases.Get("menu.style"), () => StyleRequested?.Invoke()));
        var sort = new System.Windows.Forms.ToolStripMenuItem(Phrases.Get("menu.sort"));
        MenuLook.Pad(sort);
        AddSort(sort, model.Sort, Phrases.Get("menu.manual"), SortMode.Manual);
        AddSort(sort, model.Sort, Phrases.Get("menu.name"), SortMode.Name);
        AddSort(sort, model.Sort, Phrases.Get("menu.type"), SortMode.Type);
        AddSort(sort, model.Sort, Phrases.Get("menu.date"), SortMode.Date);
        AddSort(sort, model.Sort, Phrases.Get("menu.size"), SortMode.Size);
        MenuLook.Apply(sort.DropDown);
        menu.Items.Add(sort);
        menu.Items.Add(Command(Phrases.Get(model.RolledUp ? "menu.expand" : "menu.collapse"), Rollup));
        var keep = new System.Windows.Forms.ToolStripMenuItem(Phrases.Get("menu.keep")) { Checked = model.KeepVisible };
        MenuLook.Pad(keep);
        keep.Click += (_, _) => KeepVisibleRequested?.Invoke();
        menu.Items.Add(keep);
        menu.Items.Add(Command(Phrases.Get("menu.portal"), () => PortalRequested?.Invoke()));
        menu.Items.Add(Command(Phrases.Get("menu.close"), () => CloseRequested?.Invoke()));
        menu.Show(cursor.X, cursor.Y);
    }

    private static System.Windows.Forms.ToolStripMenuItem Command(string caption, Action action)
    {
        var item = new System.Windows.Forms.ToolStripMenuItem(caption);
        MenuLook.Pad(item);
        item.Click += (_, _) => action();
        return item;
    }

    private void AddSort(System.Windows.Forms.ToolStripMenuItem parent, SortMode selected, string caption, SortMode mode)
    {
        var item = new System.Windows.Forms.ToolStripMenuItem(caption)
        {
            Checked = selected == mode
        };
        MenuLook.Pad(item);
        item.Click += (_, _) => SortRequested?.Invoke(mode);
        parent.DropDownItems.Add(item);
    }
}
