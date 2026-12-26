using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Sayeth.App.ViewModels;

namespace Sayeth.App;

public partial class MainWindow : Window
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;

    // COLORREF is 0x00BBGGRR: SurfaceBase #0B0E13 and BorderDefault #3A4556
    private const int CaptionColor = 0x00130E0B;
    private const int BorderColor = 0x0056453A;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public MainWindow()
    {
        InitializeComponent();
        Closing += (_, _) =>
        {
            if (DataContext is MainViewModel vm)
            {
                vm.SaveConfig();
                vm.Dispose();
            }
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // The title bar is drawn by Windows, not WPF, so the dark theme has to be requested
        // from DWM. Dark mode needs Windows 10 20H1+, caption/border colours Windows 11;
        // older builds reject the attribute and keep their default frame.
        var hwnd = new WindowInteropHelper(this).Handle;
        var enabled = 1;
        var caption = CaptionColor;
        var border = BorderColor;
        DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref enabled, sizeof(int));
        DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref caption, sizeof(int));
        DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref border, sizeof(int));
    }
}
