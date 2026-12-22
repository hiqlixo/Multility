using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Multility.App.ViewModels;

namespace Multility.App.Views;

public partial class HashView : UserControl
{
    public HashView() => InitializeComponent();

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Escolher arquivos", Multiselect = true, Filter = "Todos os arquivos|*.*" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) (DataContext as HashViewModel)?.AddPaths(dialog.FileNames);
    }
}
