namespace MangaViewerClient;

static class Program
{
    [STAThread]
    static void Main()
    {
        using var mutex = new Mutex(true, "MangaViewerClient_single", out bool first);
        if (!first) return;   // 二重起動しない
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
