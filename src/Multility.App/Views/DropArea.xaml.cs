using System.Windows;
using System.Windows.Controls;

namespace Multility.App.Views;

/// <summary>Área de soltar arquivos das ferramentas. Quem recebe o arquivo é a janela inteira; aqui fica o convite e o botão.</summary>
public partial class DropArea : UserControl
{
    public static readonly DependencyProperty TitleProperty = Register(nameof(Title), "Solte arquivos aqui");
    public static readonly DependencyProperty HintProperty = Register(nameof(Hint), "");
    public static readonly DependencyProperty CompactTitleProperty = Register(nameof(CompactTitle), "Solte mais arquivos para juntar à fila");

    public static readonly DependencyProperty IsCompactProperty =
        DependencyProperty.Register(nameof(IsCompact), typeof(bool), typeof(DropArea), new PropertyMetadata(false));

    public DropArea() => InitializeComponent();

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string Hint { get => (string)GetValue(HintProperty); set => SetValue(HintProperty, value); }
    public string CompactTitle { get => (string)GetValue(CompactTitleProperty); set => SetValue(CompactTitleProperty, value); }
    public bool IsCompact { get => (bool)GetValue(IsCompactProperty); set => SetValue(IsCompactProperty, value); }

    /// <summary>Clique em "Escolher": a tela abre a janela de arquivos com o filtro dela.</summary>
    public event RoutedEventHandler? Browse;

    private void OnBrowseClick(object sender, RoutedEventArgs e) => Browse?.Invoke(this, e);

    private static DependencyProperty Register(string name, string value) =>
        DependencyProperty.Register(name, typeof(string), typeof(DropArea), new PropertyMetadata(value));
}
