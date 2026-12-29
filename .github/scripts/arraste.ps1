# Mouse, teclado e janela do Explorer simulados, para testar-roda.ps1 e gravar-roda.ps1. Use com: . arraste.ps1
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class Entrada {
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int dx, int dy, uint d, UIntPtr e);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint f, UIntPtr e);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hgt, bool r);
  [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
  [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
  [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr dc, int x, int y);
  // Cor de um ponto da tela, em 0xBBGGRR.
  public static uint Cor(int x, int y) { var dc = GetDC(IntPtr.Zero); try { return GetPixel(dc, x, y); } finally { ReleaseDC(IntPtr.Zero, dc); } }
}
'@
$zero = [UIntPtr]::Zero
function RodaVisivel { [Entrada]::IsWindowVisible([Entrada]::FindWindow([NullString]::Value, 'Roda do Multility')) }
function Mover([int]$x, [int]$y, [int]$passos = 12) {
  $de = [System.Windows.Forms.Cursor]::Position
  for ($i = 1; $i -le $passos; $i++) {
    [Entrada]::SetCursorPos($de.X + ($x - $de.X) * $i / $passos, $de.Y + ($y - $de.Y) * $i / $passos) | Out-Null
    [Entrada]::mouse_event(1, 0, 0, 0, $zero)
    Start-Sleep -Milliseconds 25
  }
}
function Apertar { [Entrada]::mouse_event(2, 0, 0, 0, $zero); Start-Sleep -Milliseconds 200 }
function Soltar { [Entrada]::mouse_event(4, 0, 0, 0, $zero); Start-Sleep -Milliseconds 300 }
function TocarShift {
  [Entrada]::keybd_event(0x10, 0x2A, 0, $zero); Start-Sleep -Milliseconds 80
  [Entrada]::keybd_event(0x10, 0x2A, 2, $zero); Start-Sleep -Milliseconds 900
}

# Põe a janela do Explorer no lugar e devolve os itens dela (UI Automation) quando o esperado aparece.
function ItensDoExplorer([string]$esperado, [int]$x, [int]$y, [int]$largura, [int]$altura) {
  $ae = [System.Windows.Automation.AutomationElement]
  $cond = [System.Windows.Automation.PropertyCondition]::new($ae::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
  for ($i = 0; $i -lt 30; $i++) {
    Start-Sleep 1
    $h = [Entrada]::FindWindow('CabinetWClass', [NullString]::Value)
    if ($h -eq [IntPtr]::Zero) { continue }
    [Entrada]::MoveWindow($h, $x, $y, $largura, $altura, $true) | Out-Null
    [Entrada]::SetForegroundWindow($h) | Out-Null
    $itens = @($ae::FromHandle($h).FindAll('Descendants', $cond))
    if ($itens | Where-Object { $_.Current.Name -like $esperado }) { return $itens }
  }
}
