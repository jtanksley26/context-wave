using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ContextWave.Core;

namespace ContextWave.App;

/// <summary>
/// Edits the pronunciation list inside Context Wave. Notepad on Windows 11 can reopen a file
/// from its own saved session, showing an old copy that Ctrl+S never writes back.
/// </summary>
public sealed class PronunciationsWindow : Window
{
    private readonly PronunciationFile _file;
    private readonly Action _saved;
    private readonly TextBox _editor;
    private readonly TextBlock _status;
    private string _savedText;

    /// <param name="saved">Called after each save, to drop sentences already made with the old list.</param>
    public PronunciationsWindow(PronunciationFile file, bool dark, Action saved)
    {
        _file = file;
        _saved = saved;
        Title = "Pronunciations";
        Width = 560;
        Height = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "PageBrush");

        _editor = new TextBox
        {
            AcceptsReturn = true,
            AcceptsTab = true,
            TextWrapping = TextWrapping.NoWrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 14,
            Padding = new Thickness(6),
            BorderThickness = new Thickness(1),
        };
        _editor.SetResourceReference(BackgroundProperty, "ControlBrush");
        _editor.SetResourceReference(ForegroundProperty, "ChromeTextBrush");
        _editor.SetResourceReference(BorderBrushProperty, "ControlBorderBrush");
        _editor.SetResourceReference(TextBox.CaretBrushProperty, "ChromeTextBrush");
        _editor.TextChanged += (_, _) => UpdateTitle();

        _status = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        _status.SetResourceReference(TextBlock.ForegroundProperty, "ChromeTextBrush");

        var save = new Button { Content = "_Save", Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(8, 0, 0, 0) };
        save.Click += (_, _) => Save();
        var close = new Button { Content = "_Close", Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
        close.Click += (_, _) => Close();

        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(save);
        buttons.Children.Add(close);

        var bar = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(buttons, Dock.Right);
        bar.Children.Add(buttons);
        bar.Children.Add(_status);

        var root = new DockPanel { Margin = new Thickness(10) };
        DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(bar);
        root.Children.Add(_editor);
        Content = root;

        InputBindings.Add(new KeyBinding(new SaveCommand(Save), Key.S, ModifierKeys.Control));
        SourceInitialized += (_, _) => ThemeApplier.SetTitleBar(this, dark);
        Loaded += (_, _) => _editor.Focus();

        _savedText = Load();
        _editor.Text = _savedText;
        Describe("Changes apply from the next sentence read.");
    }

    private bool Changed => _editor.Text != _savedText;

    private string Load()
    {
        try
        {
            return _file.ReadText();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            FileLog.Write($"Could not open the pronunciation list: {ex}");
            return "";
        }
    }

    private bool Save()
    {
        try
        {
            _file.Save(_editor.Text);
            _savedText = _editor.Text;
            _saved();
            UpdateTitle();
            Describe("Saved. Changes apply from the next sentence read.");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            FileLog.Write($"Could not save the pronunciation list: {ex}");
            _status.Text = $"Could not save: {ex.Message}";
            return false;
        }
    }

    private void Describe(string message)
    {
        var count = Pronunciations.Parse(_editor.Text).Count;
        _status.Text = $"{count} {(count == 1 ? "word" : "words")}. {message}";
    }

    private void UpdateTitle() => Title = Changed ? "Pronunciations (not saved)" : "Pronunciations";

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!Changed) return;
        var answer = MessageBox.Show(this, "Save your changes to the pronunciation list?", "Pronunciations",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (answer == MessageBoxResult.Cancel || (answer == MessageBoxResult.Yes && !Save())) e.Cancel = true;
    }

    private sealed class SaveCommand(Func<bool> save) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => save();
    }
}
