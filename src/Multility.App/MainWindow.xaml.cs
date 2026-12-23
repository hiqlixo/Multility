using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Multility.App.Interop;
using Multility.App.ViewModels;
using Microsoft.Win32;

namespace Multility.App;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(3) };

    public MainWindow(ShellViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        ViewModel = viewModel;

        // Notebook com tela baixa (ex.: 1366×768): 1180×760 passaria da área útil e a barra de título sumiria.
        var work = SystemParameters.WorkArea;
        Width = Math.Max(MinWidth, Math.Min(Width, work.Width - 32));
        Height = Math.Max(MinHeight, Math.Min(Height, work.Height - 32));

        SourceInitialized += (_, _) =>
        {
            if (NoTint) Root.Background = Brushes.Transparent;
            WorkArea.Attach(this);
            if (!Backdrop.TryApplyAcrylic(this))
            {
                Background = (Brush)FindResource("FallbackBackground");
            }
        };
        StateChanged += (_, _) =>
        {
            Backdrop.HideNativeCaptionButtons(this); // o WPF pode recolocar WS_SYSMENU ao trocar de estado
            MaxIcon.Data = (Geometry)FindResource(WindowState == WindowState.Maximized ? "GeoRestore" : "GeoMaximize");
            MaxButton.ToolTip = WindowState == WindowState.Maximized ? "Restaurar" : "Maximizar";
            Dispatcher.BeginInvoke(UpdateMaximizedMargin, DispatcherPriority.Loaded);
        };

        _noticeTimer.Tick += (_, _) =>
        {
            _noticeTimer.Stop();
            ViewModel.Notice = null;
        };
        viewModel.PropertyChanged += OnViewModelChanged;
    }

    public ShellViewModel ViewModel { get; }

    /// <summary>Diagnóstico (--no-tint): sem a camada escura, mostra só o que o DWM desenha.</summary>
    public bool NoTint { get; init; }

    /// <summary>Se true, fechar a janela encerra o app em vez de ir para a bandeja.</summary>
    public bool AllowClose { get; set; }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!AllowClose)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }

    public void ShowAndActivate()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ShellViewModel.IsPaletteOpen) when ViewModel.IsPaletteOpen:
                Dispatcher.BeginInvoke(() =>
                {
                    PaletteBox.Focus();
                    Keyboard.Focus(PaletteBox);
                }, DispatcherPriority.Input);
                break;
            // Troca de tela: entra subindo de leve. A seção também volta ao topo.
            case nameof(ShellViewModel.CurrentTool) when ViewModel.IsToolOpen:
                Controls.Motion.Enter(ToolPanel);
                break;
            case nameof(ShellViewModel.SectionTitle):
                SectionScroll.ScrollToTop();
                Controls.Motion.Enter(SectionPanel);
                break;
            // Arquivos soltos com o Início rolado: as sugestões ficam no topo.
            case nameof(ShellViewModel.HasDrop) when ViewModel.HasDrop:
                SectionScroll.ScrollToTop();
                break;
            case nameof(ShellViewModel.Notice) when ViewModel.HasNotice:
                Controls.Motion.Enter(NoticeBar, offset: 6, milliseconds: 140);
                _noticeTimer.Stop();
                _noticeTimer.Start();
                break;
        }
    }

    // ---- Arrastar e soltar (janela inteira) ----

    private void OnDragEnter(object sender, DragEventArgs e)
    {
        var hasFiles = e.Data.GetDataPresent(DataFormats.FileDrop);
        DragOverlay.Visibility = hasFiles ? Visibility.Visible : Visibility.Collapsed;
        DragOverlayText.Text = ViewModel.IsToolOpen ? "Solte para adicionar à fila" : "Solte para ver o que dá para fazer";
        OnDragOver(sender, e);
    }

    // Arquivos são tratados no túnel (Preview*), antes das caixas de texto, que recusariam o arquivo.
    // Outros arrastos (reordenar páginas) seguem para os elementos da tela.
    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        e.Effects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private void OnDragLeave(object sender, DragEventArgs e)
    {
        // DragLeave também dispara ao passar sobre elementos filhos; só esconde se saiu da janela.
        var p = e.GetPosition(this);
        if (p.X <= 0 || p.Y <= 0 || p.X >= ActualWidth || p.Y >= ActualHeight)
        {
            DragOverlay.Visibility = Visibility.Collapsed;
        }
    }

    public void HideDragOverlay() => DragOverlay.Visibility = Visibility.Collapsed;

    private void OnDrop(object sender, DragEventArgs e)
    {
        DragOverlay.Visibility = Visibility.Collapsed;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
        {
            ViewModel.HandleDrop(paths);
            e.Handled = true;
        }
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Escolher arquivos", Multiselect = true, Filter = "Todos os arquivos|*.*" };
        if (dialog.ShowDialog(this) == true) ViewModel.HandleDrop(dialog.FileNames);
    }

    // ---- Paleta Ctrl+K ----

    private void OnPaletteKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down:
                ViewModel.MovePaletteSelection(1);
                PaletteList.ScrollIntoView(ViewModel.PaletteSelection);
                e.Handled = true;
                break;
            case Key.Up:
                ViewModel.MovePaletteSelection(-1);
                PaletteList.ScrollIntoView(ViewModel.PaletteSelection);
                e.Handled = true;
                break;
            case Key.Enter:
                ViewModel.ActivatePaletteSelection();
                e.Handled = true;
                break;
            case Key.Escape:
                ViewModel.IsPaletteOpen = false;
                e.Handled = true;
                break;
        }
    }

    private void OnPaletteTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) =>
        PalettePlaceholder.Visibility = string.IsNullOrEmpty(PaletteBox.Text) ? Visibility.Visible : Visibility.Collapsed;

    private void OnPaletteClick(object sender, MouseButtonEventArgs e)
    {
        if (PaletteList.SelectedItem is not null) ViewModel.ActivatePaletteSelection();
    }

    private void OnScrimClick(object sender, MouseButtonEventArgs e) => ViewModel.IsPaletteOpen = false;

    /// <summary>Maximizada, a janela pode passar das bordas da tela; compensa com margem medida.</summary>
    private void UpdateMaximizedMargin() =>
        Root.Margin = WindowState == WindowState.Maximized ? WorkArea.Overhang(this) : new Thickness(0);

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        // Paleta aberta: Esc fecha e Enter abre de qualquer lugar dela (também depois de clicar na lista).
        if (ViewModel.IsPaletteOpen && e.Key is Key.Escape or Key.Enter && Keyboard.Modifiers == ModifierKeys.None)
        {
            if (e.Key == Key.Escape) ViewModel.IsPaletteOpen = false;
            else ViewModel.ActivatePaletteSelection();
            e.Handled = true;
            base.OnPreviewKeyDown(e);
            return;
        }

        // Ctrl+V fora de campos de texto: cola arquivos copiados no Explorer ou uma imagem (print, foto).
        if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control && Keyboard.FocusedElement is not TextBoxBase
            && !ViewModel.IsPaletteOpen && PasteFromClipboard())
        {
            e.Handled = true;
            base.OnPreviewKeyDown(e);
            return;
        }

        // Ferramentas que usam o Esc (a calculadora limpa a conta) antes de fechar.
        if (e.Key == Key.Escape && !ViewModel.IsPaletteOpen && ViewModel.CurrentTool is IEscapeHandler escape && escape.HandleEscape())
        {
            e.Handled = true;
            base.OnPreviewKeyDown(e);
            return;
        }

        if (e.Key == Key.Escape && !ViewModel.IsPaletteOpen && ViewModel.IsToolOpen)
        {
            ViewModel.CloseToolCommand.Execute(null);
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    /// <summary>Entrega à área de soltar o que estiver na área de transferência. false = nada útil lá.</summary>
    private bool PasteFromClipboard()
    {
        try
        {
            if (Clipboard.ContainsFileDropList())
            {
                var files = Clipboard.GetFileDropList().Cast<string>().ToArray();
                if (files.Length == 0) return false;
                ViewModel.HandleDrop(files);
                return true;
            }

            // Ferramenta que lê a imagem colada direto (QR Code): não precisa salvar em Downloads.
            if (ViewModel.CurrentTool is IClipboardImageTarget imageTarget && Clipboard.ContainsImage() && Clipboard.GetImage() is { } pasted)
            {
                return imageTarget.PasteImage(pasted);
            }

            if (Clipboard.ContainsImage() && !AcceptsPastedImage())
            {
                ViewModel.Notice = "Esta ferramenta não usa imagens coladas.";
                return true;
            }

            if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } image)
            {
                // Imagem colada não tem pasta de origem: vai para Downloads\Multility, onde os resultados também ficam.
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "Multility");
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, $"colado {DateTime.Now:yyyy-MM-dd HH.mm.ss}.png");
                using (var stream = File.Create(path))
                {
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(image));
                    encoder.Save(stream);
                }
                ViewModel.HandleDrop([path]);
                ViewModel.Notice = "Imagem colada salva em Downloads\\Multility.";
                return true;
            }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or IOException or UnauthorizedAccessException)
        {
            ViewModel.Notice = "Não foi possível ler a área de transferência.";
            return true;
        }
        return false;
    }

    /// <summary>Só salva a imagem colada se a tela atual sabe o que fazer com ela.</summary>
    private bool AcceptsPastedImage() => ViewModel.CurrentTool switch
    {
        null => true, // Início: mostra as sugestões
        FileToolViewModel tool => tool.Accepts("colado.png"),
        ConverterViewModel or HashViewModel => true,
        _ => false,
    };

    // ---- Barra de título ----

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
