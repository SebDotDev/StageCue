using Vortice.MediaFoundation;
namespace StageCue;

public static class Program
{
    public static string Demo => Path.Combine(AppContext.BaseDirectory, "Demo", "show.json");
    [STAThread]
    public static int Main(string[] args)
    {
        bool test = args.Length == 2 && args[0] == "--self-test";
        bool smoke = args.Length == 2 && args[0] == "--ui-test";
        try
        {
            MediaFactory.MFStartup(false).CheckError();
            if (test) { Checks.Run(args[1]); return 0; }
            var app = new Application();
            app.Resources = new ResourceDictionary { Source = new Uri("/StageCue;component/Theme.xaml", UriKind.Relative) };
            string? manifest = args is ["--show" or "--rehearse", var path] ? Path.GetFullPath(path) : null;
            var desk = new Desk(smoke, manifest, args is ["--rehearse", _]);
            if (smoke) desk.Loaded += (_, _) => desk.SmokeTest(args[1]);
            return app.Run(desk);
        }
        catch (Exception e)
        {
            if (test || smoke) File.AppendAllText(args[1], e.ToString());
            else MessageBox.Show(e.Message, "StageCue • Startup error", MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
    }
}
