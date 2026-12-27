using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Keynest;

public partial class MainWindow : Window
{
    readonly Vault vault;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    long lastActivity, retryAt, clearAt;
    int failures, editing;
    bool setup;
    string? filter;
    uint copied;
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();

    internal MainWindow(Vault store)
    {
        vault = store;
        InitializeComponent();
        DisableCategoryUndo();
        Language = System.Windows.Markup.XmlLanguage.GetLanguage("en-GB");
        PreviewKeyDown += (_, e) => {
            lastActivity = Environment.TickCount64;
            if (e.Key == System.Windows.Input.Key.Escape && Editor.IsVisible) CloseEditor();
        };
        PreviewMouseDown += (_, _) => lastActivity = Environment.TickCount64;
        PreviewMouseWheel += (_, _) => lastActivity = Environment.TickCount64;
        SystemEvents.SessionSwitch += SessionChanged;
        Closed += (_, _) => {
            SystemEvents.SessionSwitch -= SessionChanged;
            timer.Stop();
            ClearCopy();
            vault.Dispose();
        };
        timer.Tick += (_, _) => {
            var now = Environment.TickCount64;
            if (now >= clearAt) ClearCopy();
            if (Gate.Visibility != Visibility.Visible && now - lastActivity >= 300000) LockVault();
            if (!Unlock.IsEnabled && now >= retryAt) { Unlock.IsEnabled = true; GateError.Text = ""; }
        };
        timer.Start();
        LockVault();
        Loaded += (_, _) => Pin.Focus();
    }

    void DisableCategoryUndo()
    {
        Category.ApplyTemplate();
        if (Category.Template.FindName("PART_EditableTextBox", Category) is TextBox box)
            box.IsUndoEnabled = false;
    }

    void SessionChanged(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock) Dispatcher.InvokeAsync(() => LockVault());
    }

    void LockVault(object? sender = null, RoutedEventArgs? e = null)
    {
        vault.Dispose();
        ClearCopy();
        Home.Visibility = Editor.Visibility = Visibility.Collapsed;
        ClearEditor();
        Search.Clear();
        Rows.Children.Clear();
        Categories.Children.Clear();
        TitleText.Text = Status.Text = GateError.Text = "";
        filter = null;
        setup = !vault.Exists;
        Gate.Visibility = Visibility.Visible;
        Confirmation.Visibility = setup ? Visibility.Visible : Visibility.Collapsed;
        Heading.Text = setup ? "Create your PIN" : "Welcome back";
        Intro.Text = setup ? "Choose a PIN to open your vault. If you forget it, your keys cannot be recovered." : "Enter your PIN to unlock your API keys.";
        Unlock.Content = setup ? "Create vault" : "Unlock vault";
        Pin.Clear();
        Confirm.Clear();
        Pin.Focus();
    }

    void EnterVault(object sender, RoutedEventArgs e)
    {
        var pin = Pin.Password;
        if (pin.Length != 4 || !pin.All(char.IsAsciiDigit)) { GateError.Text = "Enter exactly four digits."; return; }
        if (setup && pin != Confirm.Password) { GateError.Text = "The PINs don’t match."; return; }
        Pin.Clear();
        Confirm.Clear();
        try { vault.Open(pin, setup); }
        catch (Exception)
        {
            GateError.Text = setup ? "Couldn’t create the vault. Check folder access." : "Incorrect PIN or unreadable vault.";
            if (++failures >= 5) {
                retryAt = Environment.TickCount64 + 30000;
                Unlock.IsEnabled = false;
                GateError.Text += " Try again in 30 seconds.";
            }
            Pin.Focus();
            return;
        }
        failures = 0;
        lastActivity = Environment.TickCount64;
        Gate.Visibility = Visibility.Collapsed;
        Home.Visibility = Visibility.Visible;
        Refresh();
    }

    static Brush Paint(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
    static TextBlock Label(string value, int size = 14, string colour = "#163732") =>
        new() { Text = value, FontSize = size, Foreground = Paint(colour), TextTrimming = TextTrimming.CharacterEllipsis };
    static Button ActionButton(string text, Action action)
    {
        var b = new Button { Content = text, Margin = new Thickness(6,3,0,3), VerticalAlignment = VerticalAlignment.Center };
        b.Click += (_, _) => action();
        return b;
    }

    IEnumerable<string> Names => vault.Entries.Select(k => k.Category).Where(s => s.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s, StringComparer.OrdinalIgnoreCase);
    static string CategoryText(string? value) => value switch { null => "All keys", "" => "Uncategorised", _ => value };

    void Refresh()
    {
        Categories.Children.Clear();
        foreach (var name in new string?[] { null }.Concat(Names).Append(""))
        {
            var active = name == filter;
            var button = ActionButton("", () => { filter = name; Search.Clear(); Refresh(); });
            button.Background = active ? Paint("#295F54") : Brushes.Transparent;
            button.Content = Label(CategoryText(name), 14, active ? "#A1F6D4" : "#E4F6EF");
            button.ToolTip = CategoryText(name);
            Categories.Children.Add(button);
        }
        TitleText.Text = CategoryText(filter);
        RenderRows();
    }

    void SearchChanged(object sender, TextChangedEventArgs e) { if (Home.IsVisible) RenderRows(); }

    void RenderRows()
    {
        Rows.Children.Clear();
        var query = Search.Text.Trim();
        foreach (var (item,index) in vault.Entries.Select((k,i) => (k,i)).OrderBy(pair => pair.k.Service))
        {
            if (filter != null && !string.Equals(item.Category, filter, StringComparison.OrdinalIgnoreCase)) continue;
            if (!item.Service.Contains(query,StringComparison.OrdinalIgnoreCase) && !item.Name.Contains(query,StringComparison.OrdinalIgnoreCase)) continue;
            var row = new DockPanel();
            var edit = ActionButton("Edit", () => Edit(index));
            var copy = ActionButton("Copy key", () => Copy(item.Key));
            DockPanel.SetDock(edit,Dock.Right);
            DockPanel.SetDock(copy,Dock.Right);
            row.Children.Add(edit);
            row.Children.Add(copy);
            var info = new StackPanel();
            var title = Label(item.Service + "   /   " + item.Name, 16);
            title.FontWeight = FontWeights.SemiBold;
            title.ToolTip = title.Text;
            info.Children.Add(title);
            var days = (item.Expiry - DateTime.Today)?.Days;
            var expiry = days switch { null => "No expiry", < 0 => "Expired ", 0 => "Expires today", _ => "Expires " };
            if (days is not null and not 0) expiry += item.Expiry!.Value.ToString("dd MMM yyyy");
            var detail = Label(CategoryText(item.Category) + "   ·   " + expiry, 13, days <= 7 ? "#A74A20" : "#57706A");
            detail.ToolTip = detail.Text;
            info.Children.Add(detail);
            row.Children.Add(info);
            Rows.Children.Add(new Border { Child = row, BorderBrush = Paint("#DFEAE6"), BorderThickness = new Thickness(0,0,0,1), Padding = new Thickness(0,14,0,14) });
        }
        int count = Rows.Children.Count;
        Status.Text = count == 0 ? (vault.Entries.Count == 0 ? "Your vault is empty. Select Add key to get started." : "No matching keys.") : count == 1 ? "1 key" : $"{count} keys";
    }

    void Copy(string key)
    {
        try
        {
            var data = new DataObject();
            data.SetText(key);
            data.SetData("ExcludeClipboardContentFromMonitorProcessing", new System.IO.MemoryStream(new byte[4]));
            Clipboard.SetDataObject(data, true);
            copied = GetClipboardSequenceNumber();
            clearAt = Environment.TickCount64 + 30000;
            Status.Text = "Key copied. Clipboard clears in 30 seconds.";
        }
        catch (ExternalException) { Status.Text = "Clipboard busy. Try copying again."; }
    }

    void ClearCopy()
    {
        if (copied == 0) return;
        try {
            if (GetClipboardSequenceNumber() == copied) Clipboard.Clear();
            copied = 0;
            if (Home.IsVisible) RenderRows();
        } catch (ExternalException) { }
    }

    void AddKey(object sender, RoutedEventArgs e) => Edit(-1);
    void Edit(int index)
    {
        editing = index;
        var item = index < 0 ? new Entry("", "", "", filter ?? "", null) : vault.Entries[index];
        Home.Visibility = Visibility.Collapsed;
        Editor.Visibility = Visibility.Visible;
        EditTitle.Text = index < 0 ? "Add key" : "Edit key";
        Delete.Visibility = index < 0 ? Visibility.Collapsed : Visibility.Visible;
        Service.Text = item.Service;
        KeyName.Text = item.Name;
        Secret.Password = item.Key;
        Category.ItemsSource = Names.ToList();
        Category.Text = item.Category;
        Expiry.SelectedDate = item.Expiry;
        Service.Focus();
    }

    void Save(object sender, RoutedEventArgs e)
    {
        var entry = new Entry(Service.Text.Trim(), KeyName.Text.Trim(), Secret.Password, Category.Text.Trim(), Expiry.SelectedDate);
        if (entry.Service == "" || entry.Name == "" || string.IsNullOrWhiteSpace(entry.Key))
        { EditError.Text = "Enter a service, name and key."; return; }
        var next = vault.Entries.ToList();
        if (editing < 0) next.Add(entry);
        else next[editing] = entry;
        Apply(next);
    }

    void Remove(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "Permanently delete this API key?", "Delete key", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes || !Editor.IsVisible) return;
        var next = vault.Entries.ToList();
        next.RemoveAt(editing);
        Apply(next);
    }

    void Apply(List<Entry> next)
    {
        try { vault.Save(next); }
        catch (Exception) { EditError.Text = "Save failed. Check disk space and folder access."; return; }
        filter = null;
        Search.Clear();
        CloseEditor();
    }

    void Cancel(object sender, RoutedEventArgs e) => CloseEditor();
    void ClearEditor()
    {
        Service.Clear();
        KeyName.Clear();
        Secret.Clear();
        Expiry.SelectedDate = null;
        Category.ItemsSource = null;
        Category.Text = EditError.Text = "";
    }
    void CloseEditor()
    {
        ClearEditor();
        Editor.Visibility = Visibility.Collapsed;
        Home.Visibility = Visibility.Visible;
        Refresh();
    }
}
