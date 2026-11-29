using System.Text;
using Corral.Models;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Corral.Desktop;

internal sealed class DesktopHost
{
    public HWND Progman { get; private set; }
    public HWND DefView { get; private set; }
    public HWND Worker { get; private set; }

    public bool Attach()
    {
        unsafe
        {
            Progman = PInvoke.FindWindow("Progman", null!);
            if (Progman.IsNull)
            {
                Log.Error("Окно Progman не найдено.");
                return false;
            }

            DefView = FindDefView(Progman);
            Worker = FindWorker(Progman, DefView);
            if (DefView.IsNull || Worker.IsNull)
            {
                nuint result;
                PInvoke.SendMessageTimeout(
                    Progman,
                    0x052C,
                    (WPARAM)(nuint)0xD,
                    (LPARAM)1,
                    SEND_MESSAGE_TIMEOUT_FLAGS.SMTO_NORMAL,
                    1000,
                    &result);
                DefView = FindDefView(Progman);
                Worker = FindWorker(Progman, DefView);
            }
            if (!Worker.IsNull)
            {
                PInvoke.SetWindowPos(
                    Worker,
                    (HWND)new IntPtr(1),
                    0,
                    0,
                    0,
                    0,
                    SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
            }

            Log.Info($"Стол: Progman={(nint)Progman:X}, DefView={(nint)DefView:X}, Worker={(nint)Worker:X}");
            Log.Info(DescribeChildren(Progman));
            return !DefView.IsNull;
        }
    }

    public bool IsAlive() => !Progman.IsNull && PInvoke.IsWindow(Progman).Value != 0 && !DefView.IsNull && PInvoke.IsWindow(DefView).Value != 0;

    public void Place(HWND hwnd, PixelRect screen)
    {
        if (hwnd.IsNull || Progman.IsNull) return;
        var origin = ScreenToParent(screen.X, screen.Y);
        PInvoke.SetWindowPos(
            hwnd,
            DefView.IsNull ? (HWND)new IntPtr(1) : DefView,
            origin.X,
            origin.Y,
            Math.Max(1, screen.Width),
            Math.Max(1, screen.Height),
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW);
    }

    public PixelPoint ScreenToParent(int x, int y)
    {
        var point = new System.Drawing.Point(x, y);
        unsafe
        {
            PInvoke.ScreenToClient(Progman, ref point);
        }

        return new PixelPoint(point.X, point.Y);
    }

    public HWND ListView()
    {
        if (DefView.IsNull) return HWND.Null;
        unsafe
        {
            var list = PInvoke.FindWindowEx(DefView, HWND.Null, "SysListView32", null!);
            return list.IsNull ? DefView : list;
        }
    }

    public PixelPoint ListOrigin()
    {
        var list = ListView();
        if (list.IsNull) return default;
        var point = new System.Drawing.Point(0, 0);
        unsafe
        {
            PInvoke.ClientToScreen(list, ref point);
        }

        return new PixelPoint(point.X, point.Y);
    }

    private static unsafe HWND FindDefView(HWND progman)
    {
        var direct = PInvoke.FindWindowEx(progman, HWND.Null, "SHELLDLL_DefView", null!);
        if (!direct.IsNull) return direct;

        HWND previous = HWND.Null;
        while (true)
        {
            var worker = PInvoke.FindWindowEx(HWND.Null, previous, "WorkerW", null!);
            if (worker.IsNull) break;
            var nested = PInvoke.FindWindowEx(worker, HWND.Null, "SHELLDLL_DefView", null!);
            if (!nested.IsNull) return nested;
            previous = worker;
        }

        return HWND.Null;
    }

    private static unsafe HWND FindWorker(HWND progman, HWND defView)
    {
        HWND previous = HWND.Null;
        HWND found = HWND.Null;
        while (true)
        {
            var worker = PInvoke.FindWindowEx(progman, previous, "WorkerW", null!);
            if (worker.IsNull) break;
            found = worker;
            previous = worker;
        }

        if (!found.IsNull) return found;
        var after = PInvoke.GetWindow(defView, GET_WINDOW_CMD.GW_HWNDNEXT);
        return Windowing.ClassNameOf(after) == "WorkerW" ? after : HWND.Null;
    }

    private static unsafe string DescribeChildren(HWND parent)
    {
        var text = new StringBuilder();
        PInvoke.EnumChildWindows(parent, (child, _) =>
        {
            text.Append(Windowing.ClassNameOf(child)).Append(' ');
            return new BOOL(1);
        }, default);
        return text.Length == 0 ? "дочерних окон нет" : text.ToString();
    }
}
