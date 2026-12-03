@echo off
rem Compila BateriaMouse.exe con el compilador de C# que ya incluye Windows (.NET Framework 4).
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x86 /optimize+ /out:BateriaMouse.exe BateriaMouse.cs
