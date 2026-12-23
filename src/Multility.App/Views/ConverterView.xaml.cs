using System.Windows;
using System.Windows.Controls;
using Multility.App.ViewModels;
using Microsoft.Win32;

namespace Multility.App.Views;

/// <summary>Aba Conversor: fila mista (imagens, áudio, vídeo e PDF), com os formatos de cada tipo.</summary>
public partial class ConverterView : UserControl
{
    public ConverterView() => InitializeComponent();

    private ConverterViewModel? ViewModel => DataContext as ConverterViewModel;

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Escolher arquivos para converter",
            Multiselect = true,
            Filter = Multility.Core.FileKinds.BrowseFilter("Arquivos convertíveis", Multility.Core.AutoConvert.InputExtensions),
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
