namespace OrangeCoach.Client;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // 모니터 실제 pixel 크기로 캡처하려면 DPI 인식이 켜져 있어야 한다.
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetDefaultFont(new Font("Malgun Gothic", 9F));
        Application.Run(new MainForm());
    }
}
