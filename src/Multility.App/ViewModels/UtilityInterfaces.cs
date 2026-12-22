using System.Windows.Media.Imaging;

namespace Multility.App.ViewModels;

/// <summary>Ferramenta que usa o Esc antes da janela (que fecharia a ferramenta). true = tratou.</summary>
public interface IEscapeHandler
{
    bool HandleEscape();
}

/// <summary>Ferramenta que recebe uma imagem colada (Ctrl+V) diretamente, sem salvar em Downloads. true = tratou.</summary>
public interface IClipboardImageTarget
{
    bool PasteImage(BitmapSource image);
}

/// <summary>Modo diagnóstico/captura: --text= preenche a entrada, --mode= escolhe aba ou categoria, --run executa.</summary>
public interface IDiagnosticInput
{
    void ApplyDiagnostic(string? text, string? mode, bool run);
}
