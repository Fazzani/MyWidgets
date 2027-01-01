# Run in PowerShell 7 with the widget visible and the port input empty.
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Windows.Forms
Add-Type @"
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class Probe {
    public delegate bool Callback(IntPtr w, IntPtr s);
    [DllImport("user32.dll")] public static extern bool EnumWindows(Callback cb,IntPtr s);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr w);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr w,int cmd);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr w,int index);
    [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr w,out int pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr w,StringBuilder b,int size);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(System.Drawing.Point p);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr w,out System.Drawing.Rectangle r);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    public static IntPtr Bar, Host;
    public static void Find(int proc, int host) {
      EnumWindows((w,s)=>{
        GetWindowThreadProcessId(w,out var p);
        if(p!=proc && p!=host)return true;
        var b=new StringBuilder(80);GetWindowText(w,b,80);
        if(b.ToString()=="Dev Pulse")Host=w;
        else if(b.ToString()=="Ports de Dev Pulse" || b.ToString()=="Dev Pulse ports")Bar=w;
        else return true;
        GetWindowRect(w,out var r);
        Console.WriteLine($"{w} {b} shown={IsWindowVisible(w)} enabled={IsWindowEnabled(w)} owner={GetWindow(w,4)} style={GetWindowLong(w,-20):X} bounds={r}");
        return true;
      },IntPtr.Zero);
    }
}
"@
[Probe]::SetProcessDPIAware()|Out-Null
[Probe]::Find((Get-Process MyWidgets).Id,(Get-Process WidgetHost).Id)
if(![Probe]::Bar -or ![Probe]::Host){throw 'missing'}
Add-Type @"
using System;
using System.Runtime.InteropServices;
using System.Drawing;
public static class PortCheck {
[DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr window,int mode);
[DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
[DllImport("user32.dll")] public static extern bool GetCursorPos(out Point p);
[DllImport("user32.dll")] public static extern void mouse_event(int flags,int dx,int dy,int data,int extra);
[DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h,int what);
[DllImport("user32.dll")] public static extern IntPtr GetDlgItem(IntPtr h,int id);
[DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern IntPtr SendMessageTimeout(IntPtr h,uint id,IntPtr size,System.Text.StringBuilder b,int flags,int timeout,out IntPtr result);
public static string Read(IntPtr h){
    var b=new System.Text.StringBuilder(7);
    SendMessageTimeout(h,13,(IntPtr)7,b,2,500,out var result);
    return b.ToString();
}
[DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr w,IntPtr a,int x,int y,int width,int height,int flags);
[DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] public static extern int GetClassNameW(IntPtr h,System.Text.StringBuilder s,int c);
}
"@
$rect=New-Object Drawing.Rectangle
[Probe]::GetWindowRect([Probe]::Bar,[ref]$rect) | Out-Null
$hostBounds=New-Object Drawing.Rectangle
[Probe]::GetWindowRect([Probe]::Host,[ref]$hostBounds)|Out-Null
$hostWidth=$hostBounds.Width-$hostBounds.X
$rect.X=$hostBounds.X+[Math]::Floor($hostWidth*0.415)
$rect.Width=$rect.X+[Math]::Floor($hostWidth*0.38)
$rect.Y=$hostBounds.Height-[Math]::Floor($hostWidth*0.163)
$pt=[Drawing.Point]::new($rect.X+28,$rect.Y+15)
$hit=[Probe]::WindowFromPoint($pt)
$name=[Text.StringBuilder]::new(100)
[PortCheck]::GetClassNameW($hit,$name,100)|Out-Null
"hit: $hit $name root=$([PortCheck]::GetAncestor($hit,2))"
if([PortCheck]::GetAncestor($hit,2) -ne [Probe]::Bar -or $name.ToString() -notlike '*EDIT*'){throw 'port not clickable'}
$position=New-Object Drawing.Point
[PortCheck]::GetCursorPos([ref]$position)|Out-Null
if([PortCheck]::Read($hit)){throw "Port already in use"}
try{
[PortCheck]::SetCursorPos($pt.X,$pt.Y)|Out-Null
if([Probe]::WindowFromPoint($pt) -ne $hit){throw 'occluded'}
[PortCheck]::mouse_event(2,0,0,0,0)
[PortCheck]::mouse_event(4,0,0,0,0)
Start-Sleep -Milliseconds 300
if([Probe]::GetForegroundWindow() -ne [Probe]::Bar){throw 'focus lost'}
foreach($char in '58123'.ToCharArray()){
    if([Probe]::GetForegroundWindow() -ne [Probe]::Bar){throw 'Focus lost'}
    [Windows.Forms.SendKeys]::SendWait("$char")
}
} finally {
    [PortCheck]::SetCursorPos($position.X,$position.Y)|Out-Null
}
function Verify-Controls {
    if([PortCheck]::Read($hit) -ne '58123'){throw 'Input lost'}
    foreach($fraction in 0.2,0.58,0.86){
        $point=[Drawing.Point]::new($rect.X+($rect.Width-$rect.X)*$fraction,($rect.Y+$rect.Height)/2)
        $child=[Probe]::WindowFromPoint($point)
        [PortCheck]::GetClassNameW($child,$name,100)|Out-Null
        $kind=if($fraction -eq 0.2){'*Edit*'}else{'*Button*'}
        if([PortCheck]::GetAncestor($child,2) -ne [Probe]::Bar -or $name.ToString() -notlike $kind){
            throw "Missing control $fraction"
        }
    }
}
Verify-Controls
'Keyboard OK'
1..17 | % {Start-Sleep -Seconds 1; Verify-Controls}
'Refresh OK'
try {
    [PortCheck]::ShowWindowAsync([Probe]::Host,6)|Out-Null
    Start-Sleep -Seconds 1
    if([Probe]::IsWindowVisible([Probe]::Bar)){throw 'Bar still visible'}
} finally {
    [PortCheck]::ShowWindowAsync([Probe]::Host,9)|Out-Null
}
Start-Sleep -Seconds 2
Verify-Controls
'Restore OK'
if([PortCheck]::Read($hit) -eq '58123'){
    $saved=New-Object Drawing.Point
    [PortCheck]::GetCursorPos([ref]$saved)|Out-Null
    try{
        if([Probe]::WindowFromPoint($pt) -ne $hit){throw 'Input covered after restore'}
        [PortCheck]::SetCursorPos($pt.X,$pt.Y)|Out-Null
        [PortCheck]::mouse_event(2,0,0,0,0)
        [PortCheck]::mouse_event(4,0,0,0,0)
        Start-Sleep -Milliseconds 250
        if([Probe]::GetForegroundWindow() -eq [Probe]::Bar){[Windows.Forms.SendKeys]::SendWait('^a{BACKSPACE}')}
    }finally{[PortCheck]::SetCursorPos($saved.X,$saved.Y)|Out-Null}
}
