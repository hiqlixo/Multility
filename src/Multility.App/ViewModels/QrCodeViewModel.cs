using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Multility.Core;
using Multility.Core.Utilities;

namespace Multility.App.ViewModels;

public enum QrKind { Text, Wifi, Email, Phone, WhatsApp }

/// <summary>QR Code: gera (texto/link, Wi-Fi, e-mail, telefone, WhatsApp) com prévia ao vivo e lê de imagens.</summary>
public sealed class QrCodeViewModel : Observable, IClipboardImageTarget, IDiagnosticInput
{
    private const int PreviewPixels = 300;

    private Choice<bool> _mode;
    private Choice<QrKind> _kind;
    private Choice<QrErrorLevel> _level;
    private Choice<int> _size;
    private string _text = "";
    private string _ssid = "", _wifiPassword = "";
    private Choice<WifiSecurity> _security;
    private bool _hidden;
    private string _emailTo = "", _emailSubject = "", _emailBody = "";
    private string _phone = "";
    private string _waNumber = "", _waMessage = "";
    private string _payload = "";
    private ImageSource? _preview;
    private string? _generateError;
    private string? _notice;

    private ImageSource? _readImage;
    private string? _readText;
    private string? _readKind;
    private string? _readError;
    private string? _readSource;
    private bool _isReading;
    private int _readVersion;

    public QrCodeViewModel()
    {
        _mode = Modes[0];
        _kind = Kinds[0];
        _level = Levels[1];
        _size = Sizes[1];
        _security = Securities[0];
        CopyReadCommand = new RelayCommand(_ => CopyText(ReadText), _ => HasReadText);
        CopyPasswordCommand = new RelayCommand(_ => CopyText(WifiReadPassword), _ => WifiReadPassword is not null);
        OpenLinkCommand = new RelayCommand(_ => OpenLink(), _ => ReadIsLink);
        UseReadCommand = new RelayCommand(_ => UseRead(), _ => HasReadText);
        Regenerate();
    }

    // ---------------- Opções ----------------

    public IReadOnlyList<Choice<bool>> Modes { get; } = [new("Gerar", false), new("Ler", true)];
    public IReadOnlyList<Choice<QrKind>> Kinds { get; } =
        [new("Texto ou link", QrKind.Text), new("Wi-Fi", QrKind.Wifi), new("E-mail", QrKind.Email), new("Telefone", QrKind.Phone), new("WhatsApp", QrKind.WhatsApp)];
    public IReadOnlyList<Choice<QrErrorLevel>> Levels { get; } =
        [new("Baixa · 7%", QrErrorLevel.L), new("Média · 15%", QrErrorLevel.M), new("Alta · 25%", QrErrorLevel.Q), new("Máxima · 30%", QrErrorLevel.H)];
    public IReadOnlyList<Choice<int>> Sizes { get; } = [new("256 px", 256), new("512 px", 512), new("1024 px", 1024), new("2048 px", 2048)];
    public IReadOnlyList<Choice<WifiSecurity>> Securities { get; } =
        [new("WPA/WPA2/WPA3", WifiSecurity.Wpa), new("WEP", WifiSecurity.Wep), new("Sem senha", WifiSecurity.None)];

    public Choice<bool> Mode
    {
        get => _mode;
        set
        {
            if (value is null || !Set(ref _mode, value)) return;
            Raise(nameof(IsReader));
            Raise(nameof(IsGenerator));
        }
    }

    public bool IsReader => Mode.Value;
    public bool IsGenerator => !Mode.Value;

    public Choice<QrKind> Kind
    {
        get => _kind;
        set
        {
            if (value is null || !Set(ref _kind, value)) return;
            Raise(nameof(IsText));
            Raise(nameof(IsWifi));
            Raise(nameof(IsEmail));
            Raise(nameof(IsPhone));
            Raise(nameof(IsWhatsApp));
            Regenerate();
        }
    }

    public bool IsText => Kind.Value == QrKind.Text;
    public bool IsWifi => Kind.Value == QrKind.Wifi;
    public bool IsEmail => Kind.Value == QrKind.Email;
    public bool IsPhone => Kind.Value == QrKind.Phone;
    public bool IsWhatsApp => Kind.Value == QrKind.WhatsApp;

    public Choice<QrErrorLevel> Level { get => _level; set { if (value is not null && Set(ref _level, value)) Regenerate(); } }
    public Choice<int> Size { get => _size; set { if (value is not null && Set(ref _size, value)) Regenerate(); } }

    public string Text { get => _text; set { if (Set(ref _text, value ?? "")) Regenerate(); } }
    public string Ssid { get => _ssid; set { if (Set(ref _ssid, value ?? "")) Regenerate(); } }
    public string WifiPassword { get => _wifiPassword; set { if (Set(ref _wifiPassword, value ?? "")) Regenerate(); } }

    public Choice<WifiSecurity> Security
    {
        get => _security;
        set
        {
            if (value is null || !Set(ref _security, value)) return;
            Raise(nameof(NeedsPassword));
            Regenerate();
        }
    }

    public bool NeedsPassword => Security.Value != WifiSecurity.None;
    public bool Hidden { get => _hidden; set { if (Set(ref _hidden, value)) Regenerate(); } }
    public string EmailTo { get => _emailTo; set { if (Set(ref _emailTo, value ?? "")) Regenerate(); } }
    public string EmailSubject { get => _emailSubject; set { if (Set(ref _emailSubject, value ?? "")) Regenerate(); } }
    public string EmailBody { get => _emailBody; set { if (Set(ref _emailBody, value ?? "")) Regenerate(); } }
    public string Phone { get => _phone; set { if (Set(ref _phone, value ?? "")) Regenerate(); } }
    public string WaNumber { get => _waNumber; set { if (Set(ref _waNumber, value ?? "")) Regenerate(); } }
    public string WaMessage { get => _waMessage; set { if (Set(ref _waMessage, value ?? "")) Regenerate(); } }

    // ---------------- Geração ----------------

    /// <summary>O conteúdo que vai no código (mostrado embaixo da prévia).</summary>
    public string Payload { get => _payload; private set { if (Set(ref _payload, value)) Raise(nameof(HasPayload)); } }
    public bool HasPayload => Payload.Length > 0;
    public ImageSource? Preview { get => _preview; private set { if (Set(ref _preview, value)) Raise(nameof(HasPreview)); } }
    public bool HasPreview => Preview is not null;
    public string? GenerateError { get => _generateError; private set { if (Set(ref _generateError, value)) Raise(nameof(HasGenerateError)); } }
    public bool HasGenerateError => GenerateError is not null;
    public string SizeInfo { get; private set; } = "";

    public string? Notice { get => _notice; private set { if (Set(ref _notice, value)) Raise(nameof(HasNotice)); } }
    public bool HasNotice => Notice is not null;

    /// <summary>Pronto para salvar ou copiar.</summary>
    public bool CanExport => HasPayload && !HasGenerateError;

    private string BuildPayload() => Kind.Value switch
    {
        QrKind.Wifi => Ssid.Length == 0 ? "" : QrPayload.Wifi(Ssid, WifiPassword, Security.Value, Hidden),
        QrKind.Email => EmailTo.Trim().Length == 0 ? "" : QrPayload.Email(EmailTo, EmailSubject, EmailBody),
        QrKind.Phone => Phone.Trim().Length == 0 ? "" : QrPayload.Phone(Phone),
        QrKind.WhatsApp => WaNumber.Trim().Length == 0 ? "" : QrPayload.WhatsApp(WaNumber, WaMessage),
        _ => Text,
    };

    private void Regenerate()
    {
        Notice = null;
        try
        {
            Payload = BuildPayload();
            if (Payload.Length == 0)
            {
                Preview = null;
                GenerateError = null;
                SizeInfo = "";
            }
            else
            {
                var modules = QrCodec.ModuleCount(Payload, Level.Value);
                var ppm = Math.Max(1, PreviewPixels / modules);
                Preview = ToImage(QrCodec.Png(Payload, Level.Value, ppm));
                var exportSide = modules * QrCodec.PixelsPerModule(Payload, Level.Value, Size.Value);
                SizeInfo = $"{modules - 8} × {modules - 8} módulos · PNG de {exportSide} × {exportSide} px";
                GenerateError = null;
            }
        }
        catch (ConversionException ex)
        {
            Preview = null;
            GenerateError = ex.Message;
            SizeInfo = "";
        }
        Raise(nameof(SizeInfo));
        Raise(nameof(CanExport));
    }

    private static BitmapImage ToImage(byte[] png)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = new MemoryStream(png);
        image.EndInit();
        image.Freeze();
        return image;
    }

    private byte[] ExportPng() => QrCodec.Png(Payload, Level.Value, QrCodec.PixelsPerModule(Payload, Level.Value, Size.Value));

    public void SavePng(string path)
    {
        if (!CanExport) return;
        Write(path, () => File.WriteAllBytes(path, ExportPng()));
    }

    public void SaveSvg(string path)
    {
        if (!CanExport) return;
        // No SVG o tamanho é só o padrão de exibição; o desenho é vetorial.
        Write(path, () => File.WriteAllText(path, QrCodec.Svg(Payload, Level.Value, 10), new UTF8Encoding(false)));
    }

    private void Write(string path, Action write)
    {
        try
        {
            write();
            Notice = $"Salvo: {path}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notice = "Não foi possível salvar: " + ex.Message;
        }
    }

    public void CopyImage()
    {
        if (!CanExport) return;
        try
        {
            Clipboard.SetImage(ToImage(ExportPng()));
            Notice = "Imagem copiada. Cole (Ctrl+V) no Word, WhatsApp, e-mail…";
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            Notice = "A área de transferência está ocupada; tente de novo.";
        }
    }

    // ---------------- Leitura ----------------

    public ImageSource? ReadImage { get => _readImage; private set { if (Set(ref _readImage, value)) Raise(nameof(HasReadImage)); } }
    public bool HasReadImage => ReadImage is not null;

    public string? ReadText
    {
        get => _readText;
        private set
        {
            if (!Set(ref _readText, value)) return;
            Raise(nameof(HasReadText));
            Raise(nameof(ReadIsLink));
            Raise(nameof(WifiReadPassword));
            Raise(nameof(HasWifiPassword));
        }
    }

    public bool HasReadText => ReadText is not null;
    public bool ReadIsLink => ReadText is not null && QrPayload.IsLink(ReadText);
    public string? WifiReadPassword => ReadText is null ? null : QrPayload.ParseWifi(ReadText)?.Password;
    public bool HasWifiPassword => WifiReadPassword is not null;
    public string? ReadKind { get => _readKind; private set => Set(ref _readKind, value); }
    public string? ReadError { get => _readError; private set { if (Set(ref _readError, value)) Raise(nameof(HasReadError)); } }
    public bool HasReadError => ReadError is not null;
    public string? ReadSource { get => _readSource; private set => Set(ref _readSource, value); }
    public bool IsReading { get => _isReading; private set => Set(ref _isReading, value); }

    public RelayCommand CopyReadCommand { get; }
    public RelayCommand CopyPasswordCommand { get; }
    public RelayCommand OpenLinkCommand { get; }
    public RelayCommand UseReadCommand { get; }

    /// <summary>Arquivos soltos, abertos ou passados na linha de comando: lê a primeira imagem.</summary>
    public void LoadFiles(IEnumerable<string> paths)
    {
        var path = paths.FirstOrDefault(p => FileKinds.Detect(p) == FileKind.Image) ?? paths.FirstOrDefault();
        if (path is null) return;
        Mode = Modes[1];
        _ = ReadFileAsync(path);
    }

    private async Task ReadFileAsync(string path)
    {
        var version = BeginRead(Path.GetFileName(path));
        if (FileKinds.Detect(path) != FileKind.Image)
        {
            ReadImage = null;
            EndRead(null, FileKinds.Detect(path) == FileKind.Pdf
                ? "Para ler um QR de PDF, converta a página em imagem (ferramenta “PDF → imagens”) ou cole um print dela (Ctrl+V)."
                : "Este arquivo não é uma imagem. Use um print, uma foto ou cole a imagem (Ctrl+V).");
            return;
        }
        try
        {
            ReadImage = LoadThumbnail(path);
        }
        catch (Exception)
        {
            // Só a miniatura: HEIC/AVIF sem codec do Windows não aparecem, mas a leitura segue pelo Magick.
            ReadImage = null;
        }
        try
        {
            var text = await Task.Run(() => QrCodec.DecodeFile(path));
            if (version == _readVersion) EndRead(text, null);
        }
        catch (ConversionException ex)
        {
            if (version == _readVersion) EndRead(null, ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ImageMagick.MagickException)
        {
            if (version == _readVersion) EndRead(null, "Não foi possível ler a imagem: " + ex.Message);
        }
        catch (Exception)
        {
            // Qualquer outra falha (memória, formato exótico): não deixa a tela presa em "lendo".
            if (version == _readVersion) EndRead(null, "Não foi possível ler esta imagem.");
        }
    }

    public bool PasteImage(BitmapSource image)
    {
        Mode = Modes[1];
        var version = BeginRead("imagem colada");
        BitmapSource bgra = image.Format == PixelFormats.Bgra32 ? image : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var width = bgra.PixelWidth;
        var height = bgra.PixelHeight;
        var pixels = new byte[width * height * 4];
        bgra.CopyPixels(pixels, width * 4, 0);
        var frozen = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        frozen.Freeze();
        ReadImage = frozen;
        _ = Task.Run(() => QrCodec.DecodePixels(pixels, width, height, QrPixelFormat.Bgra32)).ContinueWith(t =>
        {
            if (version != _readVersion) return;
            if (t.IsFaulted) EndRead(null, "Não foi possível ler a imagem colada.");
            else EndRead(t.Result, null);
        }, TaskScheduler.FromCurrentSynchronizationContext());
        return true;
    }

    private int BeginRead(string source)
    {
        ReadSource = source;
        ReadText = null;
        ReadKind = null;
        ReadError = null;
        IsReading = true;
        return ++_readVersion;
    }

    private void EndRead(string? text, string? error)
    {
        IsReading = false;
        if (error is not null)
        {
            ReadError = error;
            return;
        }
        if (text is null)
        {
            ReadError = "Nenhum QR Code encontrado. Tente uma imagem mais nítida, recortada perto do código.";
            return;
        }
        ReadText = text;
        ReadKind = QrPayload.Describe(text);
    }

    private static BitmapImage LoadThumbnail(string path)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = 600;
        image.UriSource = new Uri(path);
        image.EndInit();
        image.Freeze();
        return image;
    }

    private void CopyText(string? text)
    {
        if (string.IsNullOrEmpty(text)) return;
        try
        {
            Clipboard.SetText(text);
            Notice = "Copiado.";
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            Notice = "A área de transferência está ocupada; tente de novo.";
        }
    }

    private void OpenLink()
    {
        if (!ReadIsLink) return;
        try
        {
            Process.Start(new ProcessStartInfo(ReadText!.Trim()) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Notice = "Não foi possível abrir o navegador.";
        }
    }

    /// <summary>Leva o texto lido para o gerador (para refazer o código, em outro tamanho por exemplo).</summary>
    private void UseRead()
    {
        if (ReadText is null) return;
        Kind = Kinds[0];
        Text = ReadText;
        Mode = Modes[0];
    }

    public void ApplyDiagnostic(string? text, string? mode, bool run)
    {
        if (mode is "wifi")
        {
            Kind = Kinds[1];
            Ssid = text ?? "Casa";
            WifiPassword = "senha-do-wifi";
            return;
        }
        if (text is not null) Text = text;
    }
}
