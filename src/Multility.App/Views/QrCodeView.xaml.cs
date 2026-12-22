using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Multility.App.ViewModels;

namespace Multility.App.Views;

public partial class QrCodeView : UserControl
{
    public QrCodeView() => InitializeComponent();

    private QrCodeViewModel? Vm => DataContext as QrCodeViewModel;

    private void OnSavePng(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Title = "Salvar QR Code", FileName = "qrcode.png", Filter = "Imagem PNG|*.png", DefaultExt = ".png" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) Vm?.SavePng(dialog.FileName);
    }

    private void OnSaveSvg(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Title = "Salvar QR Code", FileName = "qrcode.svg", Filter = "Imagem vetorial SVG|*.svg", DefaultExt = ".svg" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) Vm?.SaveSvg(dialog.FileName);
    }

    private void OnCopyImage(object sender, RoutedEventArgs e) => Vm?.CopyImage();

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Abrir imagem com QR Code",
            Filter = "Imagens|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif;*.tif;*.tiff;*.heic;*.avif|Todos os arquivos|*.*",
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) Vm?.LoadFiles([dialog.FileName]);
    }

    private void OnPaste(object sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm) return;
        try
        {
            if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } image) vm.PasteImage(image);
            else if (Clipboard.ContainsFileDropList()) vm.LoadFiles(Clipboard.GetFileDropList().Cast<string>().ToArray());
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            // Área de transferência ocupada: o usuário tenta de novo.
        }
    }
}
