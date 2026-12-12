using System.Diagnostics;
using System.Windows;
using System.Windows.Input;

namespace Aion2DpsOverlay;

public partial class UpdateWindow : Window
{
    private readonly UpdateInfo _info;
    private readonly AppSettings _settings;

    public UpdateWindow(UpdateInfo info, AppSettings settings)
    {
        InitializeComponent();
        _info = info;
        _settings = settings;

        string l = _settings.Language;
        var cur = UpdateChecker.GetCurrentVersion();
        string curStr = $"{cur.Major}.{cur.Minor}" + (cur.Build > 0 ? $".{cur.Build}" : "");

        TxtTitle.Text = Loc.T(l, "UpdTitle");
        TxtVersions.Text = $"{Loc.T(l, "UpdCurrent")} v{curStr}  →  {Loc.T(l, "UpdNew")} v{info.Version}";
        TxtNotesLabel.Text = Loc.T(l, "UpdNotes");
        TxtNotes.Text = info.ReleaseNotes;

        BtnSkip.Content = Loc.T(l, "UpdSkip");
        BtnLater.Content = Loc.T(l, "UpdLater");
        BtnOpenGitHub.Content = Loc.T(l, "UpdOpenGitHub");
        BtnDownload.Content = Loc.T(l, "UpdDownload");
    }

    private void Download_Click(object sender, RoutedEventArgs e)
    {
        OpenUrl(_info.DownloadUrl);
        Close();
    }

    private void OpenGitHub_Click(object sender, RoutedEventArgs e)
    {
        OpenUrl(_info.HtmlUrl);
    }

    private void Skip_Click(object sender, RoutedEventArgs e)
    {
        _settings.SkippedUpdateVersion = _info.Version;
        _settings.Save();
        Close();
    }

    private void Later_Click(object sender, RoutedEventArgs e) => Close();

    private void Header_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private static void OpenUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { }
    }
}