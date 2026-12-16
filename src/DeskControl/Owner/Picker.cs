using System.Runtime.InteropServices;

namespace DeskControl.Owner;

internal class PassiveForm : Form
{
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000088; // NOACTIVATE | TOOLWINDOW | TOPMOST
            return cp;
        }
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x21) { m.Result = 3; return; } // MA_NOACTIVATE
        base.WndProc(ref m);
    }
}

/// <summary>
/// Banner asking the owner to click the window to control. A low-level mouse hook takes the next physical left
/// click (injected clicks are ignored, so the agent cannot pick for itself) on any other process's window.
/// </summary>
internal sealed class Picker : PassiveForm
{
    readonly TaskCompletionSource<Window?> result;
    readonly Native.LowLevelKeyboardProc proc;
    nint hook;

    public Picker(TaskCompletionSource<Window?> result)
    {
        this.result = result;
        proc = Hook;
        Text = "Desk Control";
        ShowInTaskbar = false;
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new(460, 74);
        var area = Screen.PrimaryScreen!.WorkingArea;
        Location = new(area.X + (area.Width - Width) / 2, area.Y + 12);
        var cancel = new Button { Text = "Cancel", Bounds = new(352, 20, 96, 34) };
        Controls.AddRange([new Label { Bounds = new(12, 10, 334, 56),
            Text = "Click the window Desk Control should use.\nStop any time: Ctrl + Alt + Shift + Scroll Lock." }, cancel]);
        cancel.Click += (_, _) => Close();
        Shown += (_, _) =>
        {
            hook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, proc, Native.GetModuleHandle(null), 0);
            if (hook == 0) Close();
        };
        FormClosed += (_, _) =>
        {
            if (hook != 0) Native.UnhookWindowsHookEx(hook);
            result.TrySetResult(null);
        };
    }

    nint Hook(int code, nint w, nint l)
    {
        if (code >= 0 && w == (nint)Native.WM_LBUTTONDOWN)
        {
            var m = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(l);
            if ((m.flags & Native.LLMHF_INJECTED) == 0) BeginInvoke(() => Choose(m.pt));
        }
        return Native.CallNextHookEx(hook, code, w, l);
    }

    void Choose(Native.POINT p)
    {
        if (result.Task.IsCompleted) return;
        try
        {
            var win = Window.Read(Native.GetAncestor(Native.WindowFromPoint(p), Native.GA_ROOT));
            if (win.Owner.Pid == Environment.ProcessId || string.IsNullOrEmpty(Native.Text(win.Handle))) return;
            result.TrySetResult(win);
            Close();
        }
        catch { } // not a usable window (taskbar, desktop, a closing window): keep waiting
    }
}
