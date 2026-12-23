using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Multility.Core.Explorer;

namespace Multility.App.Explorer;

/// <summary>
/// Grava e remove o menu do botão direito em <c>HKCU\Software\Classes</c>: só para o usuário atual, sem administrador
/// e sem DLL carregada no Explorer. As chaves vêm de <see cref="ExplorerMenu.Build"/>.
/// </summary>
internal static class ExplorerMenuRegistration
{
    private const string ClassesPath = @"Software\Classes";

    /// <summary>Extensão consultada para saber se o menu está registrado (todas são gravadas juntas).</summary>
    private const string ProbeExtension = ".png";

    public static bool IsRegistered => RegisteredExecutable is not null;

    private static string? RegisteredExecutable
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey($@"{ClassesPath}\{ExplorerMenu.VerbPath(ProbeExtension)}");
            return key?.GetValue(ExplorerMenu.ExecutableValue) as string;
        }
    }

    public static bool TryRegister() => Try(() =>
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Caminho do executável desconhecido.");
        Remove(); // itens de uma versão anterior que não existem mais
        using var classes = Registry.CurrentUser.CreateSubKey(ClassesPath);
        foreach (var entry in ExplorerMenu.Build(exe))
        {
            using var key = classes.CreateSubKey(entry.Key);
            key.SetValue(entry.Name, entry.Value, entry.Value is int ? RegistryValueKind.DWord : RegistryValueKind.String);
        }
    });

    public static bool TryUnregister() => Try(Remove);

    /// <summary>Versão portátil que mudou de pasta: se o executável registrado não existe mais, aponta o menu para este.</summary>
    public static void RepairIfMoved()
    {
        try
        {
            if (RegisteredExecutable is { } exe && !File.Exists(exe)) TryRegister();
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex);
        }
    }

    /// <summary>Apaga o verbo de toda extensão em que ele estiver, e as chaves que ficarem vazias.</summary>
    private static void Remove()
    {
        using var associations = Registry.CurrentUser.OpenSubKey($@"{ClassesPath}\{ExplorerMenu.AssociationsKey}", writable: true);
        if (associations is null) return;
        foreach (var extension in associations.GetSubKeyNames())
        {
            using (var shell = associations.OpenSubKey($@"{extension}\shell", writable: true))
            {
                if (shell?.OpenSubKey(ExplorerMenu.VerbKey) is not { } verb) continue; // chave de outro programa: não mexe
                verb.Dispose();
                shell.DeleteSubKeyTree(ExplorerMenu.VerbKey);
            }
            DeleteIfEmpty(associations, $@"{extension}\shell");
            DeleteIfEmpty(associations, extension);
        }
    }

    private static void DeleteIfEmpty(RegistryKey parent, string name)
    {
        using (var key = parent.OpenSubKey(name))
        {
            if (key is null || key.SubKeyCount > 0 || key.ValueCount > 0) return;
        }
        parent.DeleteSubKey(name, throwOnMissingSubKey: false);
    }

    private static bool Try(Action action)
    {
        try
        {
            action();
            SHChangeNotify(AssociationChanged, 0, IntPtr.Zero, IntPtr.Zero); // o Explorer relê os menus sem reiniciar
            return true;
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex);
            return false;
        }
    }

    private const int AssociationChanged = 0x08000000; // SHCNE_ASSOCCHANGED

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
}
