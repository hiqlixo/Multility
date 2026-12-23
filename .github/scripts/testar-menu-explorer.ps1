# Testa o menu do botão direito com o próprio Explorer (IContextMenu do Windows, o mesmo de "Mostrar mais opções"):
# registra, lê o submenu de vários tipos, converte pelo menu com o app fechado e aberto e confere que a remoção não deixa rastro.
param([Parameter(Mandatory)][string]$Exe)
$ErrorActionPreference = 'Stop'
$Exe = (Resolve-Path $Exe).Path
$title = 'Converter com o Multility'
$assoc = 'HKCU:\Software\Classes\SystemFileAssociations'
Get-ChildItem Env:MULTILITY_* | ForEach-Object { Remove-Item "Env:$($_.Name)" }

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public static class ShellMenu
{
    [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellFolder
    {
        void ParseDisplayName(IntPtr h, IntPtr b, [MarshalAs(UnmanagedType.LPWStr)] string n, IntPtr e, out IntPtr pidl, IntPtr a);
        void EnumObjects(IntPtr h, int f, out IntPtr e);
        void BindToObject(IntPtr pidl, IntPtr b, ref Guid iid, out IntPtr p);
        void BindToStorage(IntPtr pidl, IntPtr b, ref Guid iid, out IntPtr p);
        [PreserveSig] int CompareIDs(IntPtr l, IntPtr a, IntPtr b);
        void CreateViewObject(IntPtr h, ref Guid iid, out IntPtr p);
        void GetAttributesOf(uint c, IntPtr p, ref uint f);
        void GetUIObjectOf(IntPtr h, uint c, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] p, ref Guid iid, IntPtr r, out IntPtr o);
    }

    [ComImport, Guid("000214F4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu2
    {
        [PreserveSig] int QueryContextMenu(IntPtr m, uint i, uint first, uint last, uint flags);
        [PreserveSig] int InvokeCommand(ref InvokeInfo i);
        [PreserveSig] int GetCommandString(UIntPtr c, uint t, IntPtr r, IntPtr s, uint n);
        [PreserveSig] int HandleMenuMsg(uint msg, IntPtr w, IntPtr l);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct InvokeInfo { public int Size, Mask; public IntPtr Hwnd, Verb, Parameters, Directory; public int Show, HotKey; public IntPtr Icon; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHParseDisplayName(string n, IntPtr b, out IntPtr pidl, uint i, IntPtr o);
    [DllImport("shell32.dll", PreserveSig = false)]
    static extern void SHBindToParent(IntPtr pidl, ref Guid iid, out IntPtr p, out IntPtr last);
    [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr m);
    [DllImport("user32.dll")] static extern int GetMenuItemCount(IntPtr m);
    [DllImport("user32.dll")] static extern uint GetMenuItemID(IntPtr m, int i);
    [DllImport("user32.dll")] static extern IntPtr GetSubMenu(IntPtr m, int i);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetMenuStringW(IntPtr m, uint i, StringBuilder s, int n, uint f);

    static string Text(IntPtr menu, int i)
    {
        var s = new StringBuilder(256);
        GetMenuStringW(menu, (uint)i, s, s.Capacity, 0x400);
        return s.ToString().Replace("&", "");
    }

    /// Itens do submenu para os arquivos (mesma pasta); null se o submenu não aparece. Com "pick", aciona o item.
    public static string[] Open(string[] files, string title, string pick)
    {
        if (string.IsNullOrEmpty(pick)) pick = null; // o PowerShell passa $null como ""
        string[] result = null;
        Exception error = null;
        var t = new Thread(() => { try { result = Run(files, title, pick); } catch (Exception e) { error = e; } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (error != null) throw new Exception(error.ToString());
        return result;
    }

    static string[] Run(string[] files, string title, string pick)
    {
        var iidFolder = typeof(IShellFolder).GUID;
        var iidMenu = new Guid("000214E4-0000-0000-C000-000000000046");
        var pidls = new IntPtr[files.Length];
        IntPtr folderPtr = IntPtr.Zero;
        for (var i = 0; i < files.Length; i++)
        {
            IntPtr full;
            SHParseDisplayName(files[i], IntPtr.Zero, out full, 0, IntPtr.Zero);
            SHBindToParent(full, ref iidFolder, out folderPtr, out pidls[i]);
        }
        var folder = (IShellFolder)Marshal.GetObjectForIUnknown(folderPtr);
        IntPtr menuPtr;
        folder.GetUIObjectOf(IntPtr.Zero, (uint)pidls.Length, pidls, ref iidMenu, IntPtr.Zero, out menuPtr);
        var context = (IContextMenu2)Marshal.GetObjectForIUnknown(menuPtr);
        var menu = CreatePopupMenu();
        try
        {
            const uint first = 1;
            var hr = context.QueryContextMenu(menu, 0, first, 0x7FFF, 0);
            if (hr < 0) Marshal.ThrowExceptionForHR(hr);
            for (var i = 0; i < GetMenuItemCount(menu); i++)
            {
                if (Text(menu, i) != title) continue;
                var sub = GetSubMenu(menu, i);
                if (sub == IntPtr.Zero) throw new Exception("O item existe, mas sem submenu.");
                context.HandleMenuMsg(0x0117, sub, (IntPtr)i); // WM_INITMENUPOPUP: o Explorer só monta o submenu ao abrir
                var items = new List<string>();
                for (var j = 0; j < GetMenuItemCount(sub); j++)
                {
                    var text = Text(sub, j);
                    if (text.Length == 0) continue; // separador
                    items.Add(text);
                    if (text != pick) continue;
                    var info = new InvokeInfo { Size = Marshal.SizeOf(typeof(InvokeInfo)), Mask = 0x100 /* sem thread própria */, Show = 1 };
                    info.Verb = (IntPtr)(GetMenuItemID(sub, j) - first);
                    hr = context.InvokeCommand(ref info);
                    if (hr < 0) Marshal.ThrowExceptionForHR(hr);
                    pick = null;
                }
                if (pick != null) throw new Exception("Item não encontrado: " + pick + " em " + string.Join(" | ", items));
                return items.ToArray();
            }
            return null;
        }
        finally { DestroyMenu(menu); }
    }
}
'@

function Fail([string]$message) { "::error::Menu do Explorer: $message"; Get-Content "$env:LOCALAPPDATA\Multility\erros.log" -ErrorAction SilentlyContinue; exit 1 }
function Run-Exe([string]$option) {
  $p = Start-Process $Exe $option -PassThru
  if (-not $p.WaitForExit(60000)) { Stop-Process $p -Force; Fail "$option não terminou" }
  if ($p.ExitCode -ne 0) { Fail "$option saiu com código $($p.ExitCode)" }
}
function Wait-Files([string[]]$files, [int]$seconds = 90) {
  $limit = (Get-Date).AddSeconds($seconds)
  while ($files | Where-Object { -not (Test-Path -LiteralPath $_) }) {
    if ((Get-Date) -gt $limit) { Fail "não gerou: $(($files | Where-Object { -not (Test-Path -LiteralPath $_) } | Split-Path -Leaf) -join ', ')" }
    Start-Sleep -Milliseconds 300
  }
}
function Snapshot { @(Get-ChildItem $assoc -Recurse -ErrorAction SilentlyContinue | ForEach-Object Name | Sort-Object) -join "`n" }

$dir = Join-Path $env:RUNNER_TEMP 'Relatórios do mês (menu)'
New-Item -ItemType Directory -Force $dir | Out-Null
$photos = 1..20 | ForEach-Object { $f = Join-Path $dir ("foto {0:00}.png" -f $_); Copy-Item assets\Multility-256.png $f; $f }
Copy-Item .github\amostras\relatorio.pdf $dir
Copy-Item .github\amostras\legenda.srt $dir
'x' | Set-Content (Join-Path $dir 'planilha.xlsx')
$pdf = Join-Path $dir 'relatorio.pdf'

$before = Snapshot
Run-Exe '--register-explorer-menu'
Run-Exe '--register-explorer-menu' # repetir (atualização) não pode falhar nem duplicar

# 1. O submenu de cada tipo
foreach ($f in $photos[0], $pdf, (Join-Path $dir 'legenda.srt')) {
  $items = [ShellMenu]::Open(@($f), $title, $null)
  if (-not $items) { Fail "o submenu não aparece em $(Split-Path $f -Leaf)" }
  "{0,-14} {1}" -f (Split-Path $f -Leaf), ($items -join ' | ')
  if ($items[-1] -ne 'Abrir no Multility') { Fail 'falta "Abrir no Multility"' }
}
if ([ShellMenu]::Open(@(Join-Path $dir 'planilha.xlsx'), $title, $null)) { Fail 'o submenu aparece em .xlsx, que não é convertível' }

# 2. App fechado, 20 fotos de uma vez (o Explorer abre um processo por arquivo): todas convertidas por um app só
if (Get-Process Multility -ErrorAction SilentlyContinue) { Fail 'já havia um Multility aberto' }
$clock = [Diagnostics.Stopwatch]::StartNew()
[ShellMenu]::Open($photos, $title, 'JPG') | Out-Null
Wait-Files ($photos | ForEach-Object { $_ -replace '\.png$', '.jpg' })
"20 fotos convertidas com o app fechado em {0:N1} s" -f $clock.Elapsed.TotalSeconds
Start-Sleep 2
$app = @(Get-Process Multility)
if ($app.Count -ne 1) { Fail "sobraram $($app.Count) processos do Multility" }
if ($app[0].MainWindowHandle -ne 0) { Fail 'a conversão direta abriu a janela' }

# 3. App já aberto: PDF → texto
$clock.Restart()
[ShellMenu]::Open(@($pdf), $title, 'Texto (TXT)') | Out-Null
Wait-Files @(Join-Path $dir 'relatorio.txt')
"PDF convertido com o app aberto em {0:N1} s" -f $clock.Elapsed.TotalSeconds

# 4. "Abrir no Multility" mostra a janela do app que já estava aberto
[ShellMenu]::Open($photos[0..2], $title, 'Abrir no Multility') | Out-Null
$limit = (Get-Date).AddSeconds(30)
do { Start-Sleep -Milliseconds 500; $app[0].Refresh() } while ($app[0].MainWindowHandle -eq 0 -and (Get-Date) -lt $limit)
if ($app[0].MainWindowHandle -eq 0) { Fail '"Abrir no Multility" não mostrou a janela' }
if (@(Get-Process Multility).Count -ne 1) { Start-Sleep 5; if (@(Get-Process Multility).Count -ne 1) { Fail 'abriu um segundo Multility' } }

# 5. O app na bandeja não pode prender a pasta dos arquivos
Start-Sleep 2
Remove-Item -LiteralPath $dir -Recurse -Force
if (Test-Path -LiteralPath $dir) { Fail 'a pasta ficou presa pelo app' }

# 6. Remoção com o app aberto: nada sobra no Registro
Run-Exe '--unregister-explorer-menu'
if ((Snapshot) -ne $before) { Fail 'a remoção deixou chaves no Registro' }
Stop-Process -Id $app[0].Id -Force
'Menu do Explorer: tudo certo.'
