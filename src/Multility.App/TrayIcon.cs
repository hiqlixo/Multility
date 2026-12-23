using System;
using System.Drawing;
using Forms = System.Windows.Forms;

namespace Multility.App;

/// <summary>Ícone na bandeja do sistema com menu (Abrir / Sair).</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Icon _image;

    public TrayIcon(Action open, Action exit, string wheelKey, Action<string> setWheelKey)
    {
        _image = CreateIcon();
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Abrir Multility", null, (_, _) => open());
        menu.Items.Add(WheelMenuItem(wheelKey, setWheelKey));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Sair", null, (_, _) => exit());

        _icon = new Forms.NotifyIcon
        {
            Icon = _image,
            Text = "Multility",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) open();
        };
    }

    /// <summary>Tecla que abre a roda de formatos ao arrastar arquivos.</summary>
    private static Forms.ToolStripMenuItem WheelMenuItem(string current, Action<string> set)
    {
        var parent = new Forms.ToolStripMenuItem("Roda ao arrastar arquivos");
        foreach (var (key, text) in new[] { ("shift", "Tocar Shift"), ("ctrl", "Tocar Ctrl"), ("alt", "Tocar Alt"), ("off", "Desligada") })
        {
            var item = new Forms.ToolStripMenuItem(text) { Checked = key == current };
            item.Click += (_, _) =>
            {
                foreach (Forms.ToolStripMenuItem other in parent.DropDownItems) other.Checked = other == item;
                set(key);
            };
            parent.DropDownItems.Add(item);
        }
        return parent;
    }

    public void Notify(string title, string text) =>
        _icon.ShowBalloonTip(3000, title, text, Forms.ToolTipIcon.None);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _image.Dispose();
    }

    /// <summary>Ícone do app (Assets/Multility.ico) no tamanho pequeno do sistema.</summary>
    public static Icon CreateIcon()
    {
        using var stream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/Multility.ico")).Stream;
        return new Icon(stream, Forms.SystemInformation.SmallIconSize);
    }
}
