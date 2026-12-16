# Builds AuroraVisualizer.exe with the C# compiler that ships with Windows.
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpf = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\WPF"    # for playing MP3s
$emoji = Get-ChildItem "$PSScriptRoot\emoji\*.png" | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
& $csc $emoji /nologo /target:winexe /unsafe /optimize+ /platform:x64 `
    "/out:$PSScriptRoot\AuroraVisualizer.exe" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Xaml.dll /r:System.dll "/r:$wpf\PresentationFramework.dll" "/r:$wpf\WindowsFormsIntegration.dll" "/r:$wpf\PresentationCore.dll" "/r:$wpf\WindowsBase.dll" "/win32icon:$PSScriptRoot\icon.ico" `
    "$PSScriptRoot\Program.cs" "$PSScriptRoot\Renderer.cs" "$PSScriptRoot\Audio.cs" "$PSScriptRoot\ControlPanel.cs" "$PSScriptRoot\Constellations.cs" "$PSScriptRoot\Twinkle.cs" "$PSScriptRoot\Player.cs" "$PSScriptRoot\Deck.cs" "$PSScriptRoot\Layer.cs" "$PSScriptRoot\Theme.cs" "$PSScriptRoot\Eclipse.cs" "$PSScriptRoot\Response.cs" "$PSScriptRoot\Songs.cs" "$PSScriptRoot\Library.cs"
if (-not (Test-Path "$PSScriptRoot\songs-folder.txt")) { Copy-Item "$PSScriptRoot\songs-folder.example.txt" "$PSScriptRoot\songs-folder.txt" }
