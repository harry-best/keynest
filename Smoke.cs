#if SMOKE
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Linq;
using System.Text;

namespace Keynest;
static class Smoke
{
    static void Check(bool ok, string step) { if (!ok) throw new Exception(step); }
    static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    static void Snap(MainWindow w, string name)
    {
        w.UpdateLayout();
        var root = (Grid)w.Content;
        var bmp = new RenderTargetBitmap((int)root.ActualWidth,(int)root.ActualHeight,96,96,PixelFormats.Pbgra32);
        bmp.Render(root);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var file = File.Create("obj/"+name+".png");
        enc.Save(file);
    }
    public static void Run()
    {
        var path = Path.GetTempFileName();
        File.Delete(path);
        try
        {
            using var store = new Vault(path);
            var w = new MainWindow(store);
            w.Show();
            Snap(w,"setup");
            w.Pin.Password = "1234";
            w.Confirm.Password = "0014";
            Click(w.Unlock);
            Check(!store.Exists,"mismatch");
            w.Pin.Password = "0014";
            Click(w.Unlock);
            Check(w.Home.IsVisible,"opened");
            Button Find(string name) { w.UpdateLayout(); return FindButtons(w).First(b => b.Content?.ToString()?.Contains(name)==true); }
            Click(Find("Add key"));
            Click(Find("Save key"));
            Check(w.EditError.Text.Length > 0,"required");
            w.Service.Text = "Example";
            w.KeyName.Text = "Development";
            w.Secret.Password = "dummy-secret-value";
            Click(Find("Save key"));
            Check(store.Entries.Single().Expiry == null, "optional");
            Click(Find("Edit"));
            w.Expiry.SelectedDate = DateTime.Today.AddDays(2);
            w.Category.Text = "Tools";
            Snap(w,"editor");
            Click(Find("Save key"));
            Snap(w,"home");
            w.Search.Text = "nothing";
            Check(w.Rows.Children.Count == 0,"search");
            Click(Find("Lock vault"));
            Check(store.Entries.Count == 0,"lock");
            w.Pin.Password = "5555";
            Click(w.Unlock);
            Check(w.Gate.IsVisible,"wrong PIN");
            w.Pin.Password = "0014";
            Click(w.Unlock);
            var entry = store.Entries.Single();
            Check(entry.Key == "dummy-secret-value" && entry.Category=="Tools" && entry.Expiry==DateTime.Today.AddDays(2),"roundtrip");
            Check(!Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains(entry.Key),"plaintext");
            w.Close();
            File.WriteAllText("obj/smoke.txt","PASS");
        }
        catch(Exception ex) { File.WriteAllText("obj/smoke.txt",ex.ToString()); }
        finally { File.Delete(path); }
    }
    static System.Collections.Generic.IEnumerable<Button> FindButtons(DependencyObject parent)
    {
        for (int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++) {
            var child = VisualTreeHelper.GetChild(parent,i);
            if (child is Button b) yield return b;
            foreach(var c in FindButtons(child)) yield return c;
        }
    }
}
#endif
