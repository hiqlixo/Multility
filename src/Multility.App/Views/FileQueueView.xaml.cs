using System.Windows;
using System.Windows.Controls;
using Multility.App.ViewModels;
using Microsoft.Win32;

namespace Multility.App.Views;

/// <summary>Área de soltar, fila e barra de resultado, comuns às ferramentas de arquivos.</summary>
public partial class FileQueueView : UserControl
{
    public FileQueueView() => InitializeComponent();

    private FileToolViewModel? ViewModel => DataContext as FileToolViewModel;

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        if (ViewModel is null) return;
        var dialog = new OpenFileDialog { Title = "Escolher arquivos", Multiselect = true, Filter = ViewModel.BrowseFilter };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) ViewModel.AddPaths(dialog.FileNames);
    }
}
