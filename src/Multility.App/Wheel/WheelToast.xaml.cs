using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Multility.App.ViewModels;

namespace Multility.App.Wheel;

/// <summary>Aviso de uma conversão iniciada pela roda: em andamento, concluída ou com erro.</summary>
public sealed class WheelToastItem : Observable
{
    private string _title;
    private string _detail;
    private bool _isRunning = true;
    private string? _output;
    private double _progress;

    internal WheelToastItem(string title, string detail, string formatId, Action<WheelToastItem> close)
    {
        var (icon, category) = Icons.ForFormat(formatId);
        SetIcon(icon, Core.Tools.ToolCatalog.Category(category).Accent);
        _title = title;
        _detail = detail;
        CloseCommand = new RelayCommand(_ => close(this));
        RevealCommand = new RelayCommand(_ =>
        {
            try
            {
                if (File.Exists(_output)) Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_output}\"") { UseShellExecute = true });
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                // Sem Explorador de Arquivos: nada a mostrar.
            }
            close(this);
        });
    }

    public string Title { get => _title; private set => Set(ref _title, value); }
    public string Detail { get => _detail; private set => Set(ref _detail, value); }
    public Geometry? Icon { get; private set; }
    public Brush? Tint { get; private set; }
    public Brush? TintSoft { get; private set; }
    public double Progress { get => _progress; internal set => Set(ref _progress, value); }
    public bool IsRunning { get => _isRunning; private set => Set(ref _isRunning, value); }
    public bool HasError { get; private set; }
    public bool CanReveal => _output is not null;
    public RelayCommand CloseCommand { get; }
    public RelayCommand RevealCommand { get; }

    internal void Finish(string title, string detail, string? output, bool hasError)
    {
        Title = title;
        Detail = detail;
        _output = output;
        HasError = hasError;
        IsRunning = false;
        if (hasError) SetIcon(Icons.Get("alert"), "#FF8A8A"); // Danger
        else if (output is not null) SetIcon(Icons.Get("check"), "#6FD39A"); // Success
        Raise(string.Empty);
    }

    private void SetIcon(Geometry icon, string color) =>
        (Icon, Tint, TintSoft) = (icon, ShellViewModel.BrushFrom(color), ShellViewModel.BrushFrom(color, 0x2E));
}

/// <summary>Pilha de avisos no canto da tela. Não recebe o foco: o usuário continua no Explorer.</summary>
public partial class WheelToast : Window
{
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(IntPtr h, int i, int v);

    private readonly ObservableCollection<WheelToastItem> _items = [];

    public WheelToast()
    {
        InitializeComponent();
        DataContext = _items;
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            SetWindowLong(hwnd, -20, GetWindowLong(hwnd, -20) | 0x80 | 0x08000000); // WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE
        };
        SizeChanged += (_, _) => Place();
    }

    internal WheelToastItem Add(string title, string detail, string formatId)
    {
        var item = new WheelToastItem(title, detail, formatId, Remove);
        _items.Add(item);
        if (!IsVisible) Show();
        Place();
        return item;
    }

    /// <summary>Tira o aviso depois de um tempo, mas não enquanto o mouse estiver sobre ele.</summary>
    internal async Task RemoveLaterAsync(WheelToastItem item, TimeSpan delay)
    {
        await Task.Delay(delay);
        while (IsMouseOver) await Task.Delay(500);
        Remove(item);
    }

    private void Remove(WheelToastItem item)
    {
        _items.Remove(item);
        if (_items.Count == 0) Hide();
    }

    private void Place()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - ActualWidth;
        Top = area.Bottom - ActualHeight;
    }
}
