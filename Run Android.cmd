@echo off
setlocal
pushd "%~dp0iPega" || exit /b 1
"%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /platform:x64 /optimize+ /target:winexe /r:System.Drawing.dll /r:System.Windows.Forms.dll /out:PadReader.exe Reader.cs Extras.cs Routing.cs
if errorlevel 1 (
    echo Build failed. Close the running reader and check the compiler output.
    pause
    popd
    exit /b 1
)
start /wait "" "PadReader.exe" --test
if errorlevel 1 (
    echo Reader self-test failed.
    pause
    popd
    exit /b 1
)
if /i not "%~1"=="--test" start "" "PadReader.exe"
popd
