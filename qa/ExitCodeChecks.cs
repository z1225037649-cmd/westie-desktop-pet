using System;
using System.Windows;
using System.Windows.Threading;
using WestiePet;

// Compile with the production Program.cs and this isolated window fixture only.
// Exercise the real entry-point return value without a tray, settings writes or
// a modal exception dialog. Each scenario requires a separate WPF process.
static class ExitCodeChecks
{
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            string scenario = args.Length == 1 ? args[0] : "";
            if (scenario != "normal" && scenario != "error" && scenario != "failed-check")
                throw new ArgumentException("Expected normal, error or failed-check.");
            PetWindow.RequestedExitCode = scenario == "normal" ? 0 : 7;
            PetWindow.FailCheck = scenario == "failed-check";
            int expected = PetWindow.FailCheck ? 1 : PetWindow.RequestedExitCode;
            int actual = Program.Main(new[] { "--self-test", "--autostart" });
            if (actual != expected) throw new InvalidOperationException("Expected exit " + expected + ", got " + actual + ".");
            Console.WriteLine("PASS: production entry point preserves " + scenario + " exit code " + actual + ".");
            return 0;
        }
        catch (Exception error) { Console.WriteLine("FAIL: " + error); return 1; }
    }
}

namespace WestiePet
{
    public sealed class PetWindow : Window
    {
        internal static int RequestedExitCode;
        internal static bool FailCheck;
        public bool TestFailed { get; private set; }
        public PetWindow(PetSettings settings, bool verify, bool startQuietly)
        {
            if (!verify || !startQuietly) throw new InvalidOperationException("The fixture must use isolated self-test mode.");
            ShowInTaskbar = false; ShowActivated = false; Width = 1; Height = 1;
            Left = SystemParameters.VirtualScreenLeft - 100; Top = SystemParameters.VirtualScreenTop;
            WindowStyle = WindowStyle.None;
            Loaded += delegate {
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate {
                    TestFailed = FailCheck;
                    Application.Current.Shutdown(RequestedExitCode);
                }));
            };
        }
    }
}
