using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Multility.App.ViewModels;
using Microsoft.Win32;

namespace Multility.App.Views;

/// <summary>Organizar páginas: arrastar miniaturas para reordenar.</summary>
public partial class PdfPagesView : UserControl
{
    private Point _dragStart;
    private PdfPageItem? _dragItem;

    public PdfPagesView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (ViewModel is { } vm)
            {
                vm.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(PdfPagesViewModel.ResultIsError)) UpdateResultBar();
                };
                UpdateResultBar();
            }
        };
    }

    private PdfPagesViewModel? ViewModel => DataContext as PdfPagesViewModel;

    private void UpdateResultBar() =>
        ResultBar.BorderBrush = (Brush)FindResource(ViewModel?.ResultIsError == true ? "Danger" : "Success");

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Escolher PDF", Filter = "PDF|*.pdf" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) ViewModel?.AddPaths([dialog.FileName]);
    }

    private void OnItemMouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(PageList);
        // Clique nos botões da miniatura não inicia arrasto.
        _dragItem = FindAncestor<ButtonBase>(e.OriginalSource as DependencyObject) is null
            ? ItemAt(e.OriginalSource as DependencyObject)
            : null;
    }

    private void OnItemMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragItem is null || e.LeftButton != MouseButtonState.Pressed) return;
        var delta = e.GetPosition(PageList) - _dragStart;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        var item = _dragItem;
        _dragItem = null;
        DragDrop.DoDragDrop(PageList, new DataObject(typeof(PdfPageItem), item), DragDropEffects.Move);
    }

    private void OnPageDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(typeof(PdfPageItem)) ? DragDropEffects.Move : DragDropEffects.None;
        // Arquivos de fora seguem para a janela (abrir outro PDF).
        if (e.Data.GetDataPresent(typeof(PdfPageItem))) e.Handled = true;
    }

    private void OnPageDrop(object sender, DragEventArgs e)
    {
        if (ViewModel is null || e.Data.GetData(typeof(PdfPageItem)) is not PdfPageItem dragged) return;
        e.Handled = true;

        var target = ItemAt(e.OriginalSource as DependencyObject);
        if (target is null)
        {
            ViewModel.MovePage(dragged, ViewModel.Pages.Count - 1);
            return;
        }

        // Solto na metade direita da miniatura = depois dela.
        var container = (ListBoxItem)PageList.ItemContainerGenerator.ContainerFromItem(target);
        var after = e.GetPosition(container).X > container.ActualWidth / 2;
        var from = ViewModel.Pages.IndexOf(dragged);
        var to = ViewModel.Pages.IndexOf(target) + (after ? 1 : 0);
        if (from < to) to--;
        ViewModel.MovePage(dragged, to);
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && ViewModel is { } vm)
        {
            vm.DeleteSelected();
            e.Handled = true;
        }
    }

    private PdfPageItem? ItemAt(DependencyObject? source) =>
        FindAncestor<ListBoxItem>(source)?.DataContext as PdfPageItem;

    private static T? FindAncestor<T>(DependencyObject? node) where T : DependencyObject
    {
        while (node is not null and not T)
        {
            node = node is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(node)
                : LogicalTreeHelper.GetParent(node);
        }
        return node as T;
    }
}
