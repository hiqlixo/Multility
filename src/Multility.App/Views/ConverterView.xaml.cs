using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Multility.App.ViewModels;
using Microsoft.Win32;

namespace Multility.App.Views;

/// <summary>Ferramenta de conversão em lote (imagens, áudio e vídeo).</summary>
public partial class ConverterView : UserControl
{
    private Brush? _idleStroke;

    public ConverterView()
    {
        InitializeComponent();
        Loaded += (_, _) => _idleStroke ??= DropOutline.Stroke;
    }

    private ConverterViewModel? ViewModel => DataContext as ConverterViewModel;

    /// <summary>Destaca a área de soltar enquanto um arquivo é arrastado sobre a janela.</summary>
    public void SetDropHighlight(bool on)
    {
        _idleStroke ??= DropOutline.Stroke;
        DropOutline.Stroke = on ? (Brush)FindResource("Accent") : _idleStroke;
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Escolher arquivos para converter",
            Multiselect = true,
            // Mesmas extensões que Formats.KindOf reconhece.
            Filter = "Imagens, áudio e vídeo|*.jpg;*.jpeg;*.jfif;*.png;*.webp;*.heic;*.heif;*.tif;*.tiff;*.avif;*.bmp;*.gif;*.ico;*.svg;*.jxl;*.psd;" +
                     "*.mp3;*.m4a;*.aac;*.wav;*.flac;*.ogg;*.oga;*.opus;*.aiff;*.aif;*.wma;*.amr;" +
                     "*.mp4;*.mov;*.mkv;*.webm;*.avi;*.wmv;*.m4v;*.mpg;*.mpeg;*.3gp;*.flv;*.ts|Todos os arquivos|*.*",
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) ViewModel?.AddPaths(dialog.FileNames);
    }

    private void OnChooseFolder(object sender, RoutedEventArgs e)
    {
        if (ViewModel is null) return;
        var dialog = new OpenFolderDialog { Title = "Pasta de saída" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            ViewModel.OutputFolder = dialog.FolderName;
            ViewModel.KeepBesideOriginal = false;
        }
    }
}
