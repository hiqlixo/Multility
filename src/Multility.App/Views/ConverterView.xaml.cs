using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Multility.App.ViewModels;
using Microsoft.Win32;

namespace Multility.App.Views;

/// <summary>Aba Conversor: fila mista (imagens, áudio, vídeo e PDF), com os formatos de cada tipo.</summary>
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
            // Mesmas extensões que AutoConvert.Detect reconhece.
            Filter = "Arquivos convertíveis|*.jpg;*.jpeg;*.jfif;*.png;*.webp;*.heic;*.heif;*.tif;*.tiff;*.avif;*.bmp;*.gif;*.ico;*.svg;*.jxl;*.psd;" +
                     "*.jp2;*.tga;*.qoi;*.dng;*.cr2;*.cr3;*.nef;*.nrw;*.arw;*.raf;*.orf;*.rw2;*.pef;*.srw;*.m4r;*.caf;*.alac;*.aifc;*.srt;*.vtt;*.ass;*.ssa;" +
                     "*.mp3;*.m4a;*.aac;*.wav;*.flac;*.ogg;*.oga;*.opus;*.aiff;*.aif;*.wma;*.amr;" +
                     "*.mp4;*.mov;*.mkv;*.webm;*.avi;*.wmv;*.m4v;*.mpg;*.mpeg;*.3gp;*.flv;*.ts;*.pdf;" +
                     "*.txt;*.csv;*.tsv;*.json;*.md;*.markdown;*.html;*.htm|Todos os arquivos|*.*",
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) ViewModel?.AddPaths(dialog.FileNames);
    }

    /// <summary>
    /// Os chips são ListBox, que engolem a roda do mouse mesmo sem ter o que rolar: o painel de opções rola por aqui,
    /// esteja o mouse sobre um chip ou não.
    /// </summary>
    private void OnOptionsWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (OptionsScroll.ScrollableHeight <= 0) return;
        OptionsScroll.ScrollToVerticalOffset(OptionsScroll.VerticalOffset - e.Delta * 0.4); // 120 por "dente" = 48 px, como o padrão
        e.Handled = true;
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
