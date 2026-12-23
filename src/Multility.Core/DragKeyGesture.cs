namespace Multility.Core;

public enum DragKeyAction
{
    None,
    /// <summary>A tecla foi tocada durante um arrasto: abrir a roda.</summary>
    Open,
    /// <summary>A tecla foi tocada de novo: fechar a roda sem soltar os arquivos.</summary>
    Close,
    /// <summary>O botão do mouse foi solto com a roda aberta.</summary>
    Released,
}

/// <summary>
/// Reconhece "tocar a tecla enquanto arrasta" a partir do estado do botão esquerdo, da tecla e do cursor.
/// Só o toque dado depois de o mouse andar conta: Shift+clique (seleção no Explorer) não abre a roda.
/// </summary>
public sealed class DragKeyGesture
{
    /// <summary>Pixels que o mouse precisa andar com o botão apertado para valer como arrasto.</summary>
    public const int Threshold = 6;

    private bool _buttonWasDown;
    private bool _keyWasDown;
    private bool _dragging;
    private bool _open;
    private int _startX;
    private int _startY;

    public DragKeyAction Update(bool buttonDown, bool keyDown, int x, int y)
    {
        var keyPressed = keyDown && !_keyWasDown;
        _keyWasDown = keyDown;

        if (!buttonDown)
        {
            var wasOpen = _open;
            _buttonWasDown = _dragging = _open = false;
            return wasOpen ? DragKeyAction.Released : DragKeyAction.None;
        }
        if (!_buttonWasDown)
        {
            _buttonWasDown = true;
            (_startX, _startY) = (x, y);
            return DragKeyAction.None;
        }
        if (!_dragging) _dragging = Math.Max(Math.Abs(x - _startX), Math.Abs(y - _startY)) >= Threshold;
        if (!_dragging || !keyPressed) return DragKeyAction.None;

        _open = !_open;
        return _open ? DragKeyAction.Open : DragKeyAction.Close;
    }

    /// <summary>A roda fechou por conta própria (o arrasto não era de arquivos): o próximo toque abre de novo.</summary>
    public void Dismissed() => _open = false;
}
