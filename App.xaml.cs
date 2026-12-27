using System;
using System.IO;
using System.Windows;
using System.Globalization;
using System.Threading;

namespace Keynest;

public partial class App : Application
{
    Mutex? mutex = null;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");
#if SMOKE
        Smoke.Run();
        Shutdown();
        return;
#else
        mutex = new Mutex(true, @"Local\Keynest-Desktop", out var first);
        if (!first) { MessageBox.Show("Keynest is already running."); Shutdown(); return; }
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Keynest"));
            new MainWindow(new Vault(Path.Combine(folder.FullName,"keys.vault"))).Show();
        }
        catch (IOException) { MessageBox.Show("Cannot open the local vault folder."); Shutdown(); }
        catch (UnauthorizedAccessException) { MessageBox.Show("Access to the vault folder was denied."); Shutdown(); }
#endif
    }
    protected override void OnExit(ExitEventArgs e) { mutex?.Dispose(); base.OnExit(e); }
}
