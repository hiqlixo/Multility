using System;
using System.ComponentModel;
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
    private FrameMode _frameMode;

    public MainWindow(ShellViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        ViewModel = viewModel;

        if (FrameExperiment.Glass0)
        {
            var c = (System.Windows.Shell.WindowChrome)System.Windows.Shell.WindowChrome.GetWindowChrome(this).Clone();
            c.GlassFrameThickness = new Thickness(0);
            System.Windows.Shell.WindowChrome.SetWindowChrome(this, c);
        }

        if (FrameExperiment.GlassBottom)
        {
            // Vidro estendido só a partir da borda de baixo, cobrindo a altura toda: sem a "folha de vidro" (-1),
            // o DWM não pinta a faixa de título por cima do material.
            var c = (System.Windows.Shell.WindowChrome)System.Windows.Shell.WindowChrome.GetWindowChrome(this).Clone();
            System.Windows.Shell.WindowChrome.SetWindowChrome(this, c);
            void Update() => c.GlassFrameThickness = new Thickness(0, 0, 0,
                FrameExperiment.GlassBottomFixed > 0 ? FrameExperiment.GlassBottomFixed : Math.Max(1, ActualHeight > 0 ? ActualHeight : Height));
            Update();
            SizeChanged += (_, _) => Update();
        }

        SourceInitialized += (_, _) =>
        {
            _frameMode = (FrameMode)Math.Clamp(FrameModeOverride ?? ViewModel.Prefs.FrameMode, 0, Backdrop.ModeCount - 1);
            if (NoTint) Root.Background = Brushes.Transparent;
            WorkArea.Attach(this);
            if (!Backdrop.TryApply(this, _frameMode))
            {
                Background = (Brush)FindResource("FallbackBackground");
            }
        };
        StateChanged += (_, _) =>
        {
            Backdrop.ApplyStyle(this, _frameMode); // o WPF pode recolocar os bits de estilo ao trocar de estado
            MaxIcon.Data = (Geometry)FindResource(WindowState == WindowState.Maximized ? "GeoRestore" : "GeoMaximize");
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

    /// <summary>Diagnóstico (--frame-mode=N): ignora o modo salvo nas preferências.</summary>
    public int? FrameModeOverride { get; init; }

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
            case nameof(ShellViewModel.Notice) when ViewModel.HasNotice:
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

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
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

    private void OnDrop(object sender, DragEventArgs e)
    {
        DragOverlay.Visibility = Visibility.Collapsed;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
        {
            ViewModel.HandleDrop(paths);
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

    /// <summary>Ctrl+Shift+F: alterna o modo do quadro (para comparar Acrylic/Mica com e sem barra nativa).</summary>
    private void CycleFrameMode()
    {
        if (!Backdrop.IsSupported) return;
        _frameMode = (FrameMode)(((int)_frameMode + 1) % Backdrop.ModeCount);
        ViewModel.Prefs.FrameMode = (int)_frameMode;
        ViewModel.SavePrefs();
        Backdrop.TryApply(this, _frameMode);
        UpdateMaximizedMargin();
        ViewModel.Notice = $"Quadro {(int)_frameMode + 1} de {Backdrop.ModeCount}: {Backdrop.Describe(_frameMode)}";
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            CycleFrameMode();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && !ViewModel.IsPaletteOpen && ViewModel.IsToolOpen)
        {
            ViewModel.CloseToolCommand.Execute(null);
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    // ---- Barra de título ----

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
