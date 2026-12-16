using System.Windows.Forms;

namespace DeskSpike;

/// <summary>The harness's own topmost window, used to occlude the target or try to take focus from it (E1/E5).</summary>
internal sealed class CoverWindow : IDisposable
{
    sealed class CoverForm(bool activate) : Form
    {
        protected override bool ShowWithoutActivation => !activate;

        // WS_EX_TOPMOST must be set at creation: Form.TopMost / SetWindowPos(HWND_TOPMOST) after creation
        // returned success but did not stick when this process was not foreground (Win11 26300).
        protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x8; return p; } }
    }

    readonly Thread _thread;
    readonly ManualResetEventSlim _shown = new();
    CoverForm? _form;
    IntPtr _hwnd;

    public IntPtr Handle => _hwnd;
    public bool Activated { get; }

    public CoverWindow(Native.RECT area, bool activate)
    {
        _thread = new Thread(() =>
        {
            _form = new CoverForm(activate)
            {
                FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, Text = "DeskSpike cover",
                StartPosition = FormStartPosition.Manual, BackColor = System.Drawing.Color.MediumPurple,
                Bounds = new System.Drawing.Rectangle(area.Left, area.Top, area.Width, area.Height),
            };
            _form.Shown += (_, _) => { _hwnd = _form.Handle; _shown.Set(); };
            Application.Run(_form);
        });
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.IsBackground = true;
        _thread.Start();
        _shown.Wait(3000);
        if (activate) Activated = Guard.ForceForeground(_hwnd);
        Thread.Sleep(300);
    }

    public void Dispose()
    {
        try { _form?.Invoke(() => _form.Close()); } catch (InvalidOperationException) { }
        _thread.Join(2000);
        Thread.Sleep(200);
    }
}
