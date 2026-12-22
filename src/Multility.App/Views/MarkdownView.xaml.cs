using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Multility.App.ViewModels;

namespace Multility.App.Views;

public static class MarkdownCommands
{
    public static readonly RoutedCommand Save = new();
}

/// <summary>Editor à esquerda, prévia à direita (atualizada após uma pausa na digitação).</summary>
public partial class MarkdownView : UserControl
{
    private const string MdFilter = "Markdown|*.md;*.markdown|Texto|*.txt|Todos os arquivos|*.*";
    private readonly DispatcherTimer _renderTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };

    public MarkdownView()
    {
        InitializeComponent();
        _renderTimer.Tick += (_, _) => { _renderTimer.Stop(); Render(); };
        CommandBindings.Add(new CommandBinding(MarkdownCommands.Save, (_, _) => OnSave(this, new RoutedEventArgs())));
        InputBindings.Add(new KeyBinding(MarkdownCommands.Save, Key.S, ModifierKeys.Control));
        Loaded += (_, _) => Render();
        DataContextChanged += (_, _) => Render();
    }

    private MarkdownViewModel? ViewModel => DataContext as MarkdownViewModel;

    /// <summary>Acima disso (caracteres), a prévia mostra só o começo: o FlowDocument não virtualiza e travaria a tela.</summary>
    private const int PreviewLimit = 300_000;

    private int _renderVersion;

    private void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        _renderTimer.Stop();
        _renderTimer.Interval = TimeSpan.FromMilliseconds(Editor.Text.Length > LiveWork.ImmediateLimit ? 800 : 250);
        _renderTimer.Start();
    }

    private async void Render()
    {
        if (ViewModel is not { } vm) return;
        var version = ++_renderVersion;
        var text = vm.Text;
        string? footnote = null;
        if (text.Length > PreviewLimit)
        {
            var cut = text.LastIndexOf('\n', PreviewLimit);
            text = text[..(cut > 0 ? cut : PreviewLimit)];
            footnote = "Documento grande: a prévia mostra só o começo. O arquivo salvo e o HTML exportado têm o texto inteiro.";
        }
        Markdig.Syntax.MarkdownDocument md;
        try
        {
            md = text.Length > LiveWork.ImmediateLimit
                ? await System.Threading.Tasks.Task.Run(() => Markdig.Markdown.Parse(text, MarkdownRenderer.Pipeline))
                : Markdig.Markdown.Parse(text, MarkdownRenderer.Pipeline);
        }
        catch (Exception)
        {
            return; // Prévia é só conveniência: um erro do analisador não pode derrubar o editor.
        }
        if (version != _renderVersion) return;
        var keepOffset = FindScroll(Preview)?.VerticalOffset ?? 0;
        Preview.Document = MarkdownRenderer.Render(md, footnote,
            (Brush)FindResource("Text"), (Brush)FindResource("TextMuted"), (Brush)FindResource("Accent"),
            (Brush)FindResource("Glass3"), (Brush)FindResource("StrokeStrong"));
        _ = Dispatcher.BeginInvoke(() => FindScroll(Preview)?.ScrollToVerticalOffset(keepOffset), DispatcherPriority.Loaded);
    }

    private static ScrollViewer? FindScroll(DependencyObject root)
    {
        if (root is ScrollViewer sv) return sv;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (FindScroll(VisualTreeHelper.GetChild(root, i)) is { } found) return found;
        return null;
    }

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Abrir Markdown", Filter = MdFilter };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) ViewModel?.Open(dialog.FileName);
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } vm) return;
        if (vm.FilePath is null) OnSaveAs(sender, e);
        else vm.Save();
    }

    private void OnSaveAs(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } vm) return;
        var dialog = new SaveFileDialog { Title = "Salvar Markdown", Filter = MdFilter, FileName = vm.SuggestedName, DefaultExt = ".md" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) vm.Save(dialog.FileName);
    }

    private void OnExport(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } vm) return;
        var name = System.IO.Path.ChangeExtension(vm.SuggestedName, ".html");
        var dialog = new SaveFileDialog { Title = "Exportar HTML", Filter = "Página HTML|*.html", FileName = name, DefaultExt = ".html" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) vm.ExportHtml(dialog.FileName);
    }
}
