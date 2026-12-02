using System;
using System.Windows;
using System.Windows.Media;
using HConverter.App.Interop;
using HConverter.App.ViewModels;
using Microsoft.Win32;

namespace HConverter.App;

public partial class MainWindow : Window
{
    private readonly Brush _idleStroke;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        ViewModel = viewModel;
        _idleStroke = DropOutline.Stroke;

        SourceInitialized += (_, _) =>
        {
            if (!Backdrop.TryApplyAcrylic(this))
            {
                Background = (Brush)FindResource("FallbackBackground");
            }
        };
        StateChanged += (_, _) =>
        {
            // Maximizada, a janela "vaza" a borda de redimensionamento; compensa com margem.
            Root.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
            MaxButton.Content = WindowState == WindowState.Maximized ? "" : "";
        };
    }

    public MainViewModel ViewModel { get; }

    /// <summary>Se true, fechar a janela encerra o app em vez de ir para a bandeja.</summary>
    public bool AllowClose { get; set; }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!AllowClose)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }

    public void ShowAndActivate()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    private void OnDragEnter(object sender, DragEventArgs e)
    {
        SetDropHighlight(e.Data.GetDataPresent(DataFormats.FileDrop));
        OnDragOver(sender, e);
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDragLeave(object sender, DragEventArgs e) => SetDropHighlight(false);

    private void OnDrop(object sender, DragEventArgs e)
    {
        SetDropHighlight(false);
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
        {
            ViewModel.AddPaths(paths);
        }
    }

    private void SetDropHighlight(bool on) =>
        DropOutline.Stroke = on ? (Brush)FindResource("Accent") : _idleStroke;

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Escolher arquivos para converter",
            Multiselect = true,
            Filter = "Imagens, áudio e vídeo|*.jpg;*.jpeg;*.png;*.webp;*.heic;*.heif;*.tif;*.tiff;*.avif;*.bmp;*.gif;*.ico;*.svg;" +
                     "*.mp3;*.m4a;*.aac;*.wav;*.flac;*.ogg;*.opus;*.aiff;*.wma;*.mp4;*.mov;*.mkv;*.webm;*.avi;*.wmv;*.m4v|Todos os arquivos|*.*",
        };
        if (dialog.ShowDialog(this) == true) ViewModel.AddPaths(dialog.FileNames);
    }

    private void OnChooseFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Pasta de saída" };
        if (dialog.ShowDialog(this) == true)
        {
            ViewModel.OutputFolder = dialog.FolderName;
            ViewModel.KeepBesideOriginal = false;
        }
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
