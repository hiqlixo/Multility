using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Multility.App.ViewModels;

namespace Multility.App.Views;

/// <summary>Ferramentas de texto: caixa de entrada, opções e resultado (ou contagem).</summary>
public partial class TextToolView : UserControl
{
    internal const string TextFilter = "Texto|*.txt;*.md;*.csv;*.log;*.json;*.xml;*.html;*.srt|Todos os arquivos|*.*";

    public TextToolView() => InitializeComponent();

    private TextToolViewModel? ViewModel => DataContext as TextToolViewModel;

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Abrir texto", Filter = TextFilter };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) ViewModel?.LoadFile(dialog.FileName);
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Title = "Salvar resultado", Filter = TextFilter, FileName = "texto.txt" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) ViewModel?.SaveOutput(dialog.FileName);
    }
}
