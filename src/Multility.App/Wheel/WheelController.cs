using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Multility.Core;

namespace Multility.App.Wheel;

/// <summary>
/// Abre a roda quando a tecla escolhida é tocada durante um arrasto em qualquer lugar do Windows.
/// Privacidade: não instala gancho de teclado. Com o mouse solto só consulta o botão esquerdo; com ele apertado,
/// consulta também a tecla da roda, e nenhuma outra.
/// </summary>
internal sealed class WheelController : IDisposable
{
    private static readonly TimeSpan Idle = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan Dragging = TimeSpan.FromMilliseconds(15);
    private const int LeftButton = 0x01;
    private const int RightButton = 0x02;
    private const int SmSwapButton = 23;

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Input) { Interval = Idle };
    private readonly DragKeyGesture _gesture = new();
    private readonly WheelWindow _window = new();
    private int _virtualKey;

    [StructLayout(LayoutKind.Sequential)]
    private struct Pt { public int X, Y; }

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Pt p);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);

    public WheelController()
    {
        _timer.Tick += (_, _) => Poll();
        _window.Dismissed += (_, _) =>
        {
            _gesture.Dismissed();
            Closed?.Invoke(this, EventArgs.Empty);
        };
        _window.FormatChosen += (_, choice) => FormatChosen?.Invoke(this, choice);
        _window.MoreChosen += (_, paths) => MoreChosen?.Invoke(this, paths);
    }

    /// <summary>Arquivos soltos numa fatia de formato.</summary>
    public event EventHandler<(IReadOnlyList<string> Files, WheelOption Option)>? FormatChosen;

    /// <summary>Arquivos soltos em "Mais opções".</summary>
    public event EventHandler<IReadOnlyList<string>>? MoreChosen;

    /// <summary>A roda saiu da tela, com ou sem escolha.</summary>
    public event EventHandler? Closed;

    /// <param name="key">"shift", "ctrl", "alt" ou "off", como em <see cref="UserPrefs.WheelKey"/>.</param>
    public void SetKey(string key)
    {
        _virtualKey = key switch { "shift" => 0x10, "ctrl" => 0x11, "alt" => 0x12, _ => 0 };
        if (_virtualKey == 0)
        {
            _timer.Stop();
            _window.Dismiss();
            return;
        }
        _window.Prepare();
        _timer.Start();
    }

    public static string KeyLabel(string key) => key switch { "ctrl" => "Ctrl", "alt" => "Alt", _ => "Shift" };

    private void Poll()
    {
        // GetAsyncKeyState lê o botão físico: com os botões trocados (canhoto), o principal é o direito.
        var button = GetSystemMetrics(SmSwapButton) != 0 ? RightButton : LeftButton;
        var buttonDown = (GetAsyncKeyState(button) & 0x8000) != 0;
        // O bit 0 marca um toque ocorrido entre duas leituras.
        var keyDown = buttonDown && (GetAsyncKeyState(_virtualKey) & 0x8001) != 0;
        var interval = buttonDown ? Dragging : Idle;
        if (_timer.Interval != interval) _timer.Interval = interval;

        GetCursorPos(out var p);
        switch (_gesture.Update(buttonDown, keyDown, p.X, p.Y))
        {
            case DragKeyAction.Open: _window.OpenAt(p.X, p.Y); break;
            case DragKeyAction.Close: _window.Dismiss(); break;
            case DragKeyAction.Released: _window.ReleaseSoon(); break;
        }
    }

    public void Dispose()
    {
        _timer.Stop();
        _window.Close();
    }
}
