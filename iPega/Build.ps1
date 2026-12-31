$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$compiler='C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /codepage:65001 /platform:x64 /optimize+ /target:winexe /r:System.Drawing.dll /r:System.Windows.Forms.dll /out:PadReader.exe Reader.cs Extras.cs Routing.cs
if($LASTEXITCODE -ne 0){throw 'Build failed'}
& .\PadReader.exe --test | Out-Null
if($LASTEXITCODE -ne 0){throw 'Tests failed'}
& .\PadReader.exe --preview | Out-Null
if($LASTEXITCODE -ne 0){throw 'Preview failed'}
'PASS device selection, gamepad collection, 15 buttons, D-pad, history and axis tests'
