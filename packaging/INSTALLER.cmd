@echo off
setlocal
tasklist /FI "IMAGENAME eq Revit.exe" | find /I "Revit.exe" >nul
if not errorlevel 1 (
  echo Revit est ouvert. Enregistrez, fermez Revit, puis relancez ce fichier.
  if not defined DIM_TEST pause
  exit /b 1
)
if not exist "%~dp0DimAerau.bundle\PackageContents.xml" (
  echo Extrayez d'abord tout le fichier ZIP, puis relancez INSTALLER.cmd.
  if not defined DIM_TEST pause
  exit /b 1
)
set "CIBLE=%APPDATA%\Autodesk\ApplicationPlugins\DimAerau.bundle"
robocopy "%~dp0DimAerau.bundle" "%CIBLE%" /E /NFL /NDL /NJH /NJS /NP >nul
if errorlevel 8 (
  echo La copie a echoue.
  if not defined DIM_TEST pause
  exit /b 1
)
powershell -NoProfile -Command "Get-ChildItem -LiteralPath $env:CIBLE -Recurse -File | Unblock-File"
echo DIM Aerau {{VERSION}} est installe. Ouvrez Revit.
if not defined DIM_TEST pause
exit /b 0