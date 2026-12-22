using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Multility.App.ViewModels;
using Microsoft.Win32;

namespace Multility.App.Views;

/// <summary>Tela comum das ferramentas de PDF.</summary>
public partial class PdfToolView : UserControl
{
    public PdfToolView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (ViewModel is { } vm)
            {
                vm.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(PdfToolViewModel.ResultIsError)) UpdateResultBar();
                };
                vm.PasswordsCleared += (_, _) =>
                {
                    ProtectPassword.Clear();
                    ProtectConfirm.Clear();
                    UnlockPassword.Clear();
                };
                UpdateResultBar();
            }
        };
    }

    private PdfToolViewModel? ViewModel => DataContext as PdfToolViewModel;

    private void UpdateResultBar() =>
        ResultBar.BorderBrush = (Brush)FindResource(ViewModel?.ResultIsError == true ? "Danger" : "Success");

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } vm) return;
        if (ReferenceEquals(sender, ProtectConfirm)) vm.PasswordConfirm = ProtectConfirm.Password;
        else if (ReferenceEquals(sender, UnlockPassword)) vm.Password = UnlockPassword.Password;
        else vm.Password = ProtectPassword.Password;
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        if (ViewModel is null) return;
        var dialog = new OpenFileDialog
        {
            Title = "Escolher arquivos",
            Multiselect = true,
            Filter = ViewModel.BrowseFilter,
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) ViewModel.AddPaths(dialog.FileNames);
    }
}
