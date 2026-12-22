using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Multility.App.ViewModels;

namespace Multility.App.Views;

public partial class DiffView : UserControl
{
    public DiffView() => InitializeComponent();

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        if (DataContext is not DiffViewModel vm) return;
        var dialog = new OpenFileDialog { Title = "Abrir texto", Filter = TextToolView.TextFilter };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        if ((sender as FrameworkElement)?.Tag as string == "new") vm.LoadNew(dialog.FileName);
        else vm.LoadOld(dialog.FileName);
    }
}
