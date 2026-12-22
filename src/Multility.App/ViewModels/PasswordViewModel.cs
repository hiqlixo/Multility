using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Threading;
using Multility.Core.Security;

namespace Multility.App.ViewModels;

/// <summary>Gerador de senhas e frases-senha. Copiar limpa a área de transferência depois de 30 s.</summary>
public sealed class PasswordViewModel : Observable
{
    private const int ClearAfterSeconds = 30;

    private readonly DispatcherTimer _clearTimer = new() { Interval = TimeSpan.FromSeconds(ClearAfterSeconds) };
    private string? _copied;
    private bool _retried;
    private Choice<bool> _mode;
    private int _length = 20;
    private bool _upper = true, _lower = true, _digits = true, _symbols = true, _avoidAmbiguous = true;
    private int _words = 6;
    private Choice<string> _separator;
    private bool _capitalize = true, _addNumber = true;
    private string _value = "";
    private string? _notice;

    public PasswordViewModel()
    {
        _mode = Modes[0];
        _separator = Separators[0];
        _clearTimer.Tick += (_, _) => ClearClipboard();
        GenerateCommand = new RelayCommand(_ => Generate());
        CopyCommand = new RelayCommand(_ => Copy());
        Generate();
        // Sair do app antes dos 30 s não pode deixar a senha na área de transferência.
        if (Application.Current is { } app) app.Dispatcher.ShutdownStarted += (_, _) => { if (_copied is not null) ClearClipboard(); };
    }

    public IReadOnlyList<Choice<bool>> Modes { get; } = [new("Senha", false), new("Frase-senha", true)];
    public IReadOnlyList<Choice<string>> Separators { get; } =
        [new("hífen  -", "-"), new("ponto  .", "."), new("espaço", " "), new("sublinhado  _", "_")];

    public Choice<bool> Mode { get => _mode; set { if (Set(ref _mode, value)) { Raise(nameof(IsPassphrase)); Raise(nameof(IsPassword)); Generate(); } } }
    public bool IsPassphrase => Mode.Value;
    public bool IsPassword => !Mode.Value;

    public int Length { get => _length; set { if (Set(ref _length, Math.Clamp(value, 6, 64))) Generate(); } }
    public bool Upper { get => _upper; set { if (Set(ref _upper, value)) Generate(); } }
    public bool Lower { get => _lower; set { if (Set(ref _lower, value)) Generate(); } }
    public bool Digits { get => _digits; set { if (Set(ref _digits, value)) Generate(); } }
    public bool Symbols { get => _symbols; set { if (Set(ref _symbols, value)) Generate(); } }
    public bool AvoidAmbiguous { get => _avoidAmbiguous; set { if (Set(ref _avoidAmbiguous, value)) Generate(); } }
    public int Words { get => _words; set { if (Set(ref _words, Math.Clamp(value, 3, 10))) Generate(); } }
    public Choice<string> Separator { get => _separator; set { if (Set(ref _separator, value)) Generate(); } }
    public bool Capitalize { get => _capitalize; set { if (Set(ref _capitalize, value)) Generate(); } }
    public bool AddNumber { get => _addNumber; set { if (Set(ref _addNumber, value)) Generate(); } }

    public string Value { get => _value; private set => Set(ref _value, value); }
    public double Bits { get; private set; }
    public string StrengthText => $"{PasswordGenerator.Strength(Bits)} · {Bits:0} bits";
    public string CrackText => $"Para adivinhar por força bruta: {PasswordGenerator.CrackTime(Bits)}";
    /// <summary>0–1 para a barra (100 bits = cheia).</summary>
    public double StrengthRatio => Math.Clamp(Bits / 100.0, 0.05, 1);
    public int StrengthLevel => Bits switch { < 50 => 0, < 70 => 1, < 100 => 2, _ => 3 };

    public string? Notice { get => _notice; private set { if (Set(ref _notice, value)) Raise(nameof(HasNotice)); } }
    public bool HasNotice => Notice is not null;

    public RelayCommand GenerateCommand { get; }
    public RelayCommand CopyCommand { get; }

    private void Generate()
    {
        if (IsPassphrase)
        {
            var o = new PassphraseOptions { Words = Words, Separator = Separator.Value, Capitalize = Capitalize, AddNumber = AddNumber };
            Value = PasswordGenerator.Passphrase(o);
            Bits = PasswordGenerator.Entropy(o);
        }
        else
        {
            var o = new PasswordOptions
            {
                Length = Length, Upper = Upper, Lower = Lower, Digits = Digits, Symbols = Symbols, AvoidAmbiguous = AvoidAmbiguous,
            };
            Value = PasswordGenerator.Password(o);
            Bits = PasswordGenerator.Entropy(o);
        }
        Raise(nameof(Bits));
        Raise(nameof(StrengthText));
        Raise(nameof(CrackText));
        Raise(nameof(StrengthRatio));
        Raise(nameof(StrengthLevel));
    }

    private void Copy()
    {
        try
        {
            // Fora do histórico (Win+V) e da sincronização entre aparelhos: a senha não fica guardada pelo Windows.
            var data = new DataObject();
            data.SetText(Value, TextDataFormat.UnicodeText);
            data.SetData("ExcludeClipboardContentFromMonitorProcessing", new System.IO.MemoryStream(BitConverter.GetBytes(1)));
            data.SetData("CanIncludeInClipboardHistory", new System.IO.MemoryStream(BitConverter.GetBytes(0)));
            data.SetData("CanUploadToCloudClipboard", new System.IO.MemoryStream(BitConverter.GetBytes(0)));
            Clipboard.SetDataObject(data, copy: true);
            _copied = Value;
            _retried = false;
            _clearTimer.Stop();
            _clearTimer.Interval = TimeSpan.FromSeconds(ClearAfterSeconds);
            _clearTimer.Start();
            Notice = $"Copiada (fora do histórico do Windows). A área de transferência será limpa em {ClearAfterSeconds} s.";
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            Notice = "A área de transferência está ocupada; tente de novo.";
        }
    }

    private void ClearClipboard()
    {
        _clearTimer.Stop();
        try
        {
            // Só limpa se ainda for a senha copiada daqui (o usuário pode ter copiado outra coisa depois).
            if (_copied is not null && Clipboard.ContainsText() && Clipboard.GetText() == _copied)
            {
                Clipboard.Clear();
                Notice = "Área de transferência limpa.";
            }
            else
            {
                Notice = null;
            }
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            // Outro programa segurando a área de transferência: tenta de novo daqui a pouco.
            if (_copied is not null && !_retried)
            {
                _retried = true;
                _clearTimer.Interval = TimeSpan.FromSeconds(2);
                _clearTimer.Start();
                return;
            }
        }
        _retried = false;
        _clearTimer.Interval = TimeSpan.FromSeconds(ClearAfterSeconds);
        _copied = null;
    }
}
