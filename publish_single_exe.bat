@echo off
setlocal EnableExtensions

REM Usage:
REM   publish_single_exe.bat -> build both tiny and standalone (Release/win-x64 fixed)

set "RID=win-x64"
set "CONFIG=Release"
set "PROJECT=FakeScreen.csproj"
set "BASE_DIR=%~dp0"
set "PUBLISH_DIR=%BASE_DIR%publish"
set "STAGE_TINY=%PUBLISH_DIR%\.tiny"
set "STAGE_STANDALONE=%PUBLISH_DIR%\.standalone"
set "LEGACY_TINY_DIR=%PUBLISH_DIR%\tiny"
set "LEGACY_STANDALONE_DIR=%PUBLISH_DIR%\standalone"
set "FINAL_TINY=%PUBLISH_DIR%\FakeScreen.exe"
set "FINAL_STANDALONE=%PUBLISH_DIR%\FakeScreen_portable.exe"

pushd "%BASE_DIR%" >nul

echo.
echo [FakeScreen] Configuration: %CONFIG%
echo [FakeScreen] Runtime Identifier: %RID%
echo [FakeScreen] Final tiny: %FINAL_TINY%
echo [FakeScreen] Final standalone: %FINAL_STANDALONE%
echo.

if not exist "%PUBLISH_DIR%" mkdir "%PUBLISH_DIR%"
if exist "%STAGE_TINY%" rmdir /s /q "%STAGE_TINY%"
if exist "%STAGE_STANDALONE%" rmdir /s /q "%STAGE_STANDALONE%"
if exist "%LEGACY_TINY_DIR%" rmdir /s /q "%LEGACY_TINY_DIR%"
if exist "%LEGACY_STANDALONE_DIR%" rmdir /s /q "%LEGACY_STANDALONE_DIR%"
if exist "%FINAL_TINY%" del /f /q "%FINAL_TINY%"
if exist "%FINAL_STANDALONE%" del /f /q "%FINAL_STANDALONE%"

echo [1/2] Publishing tiny ^(framework-dependent single file^)...
dotnet publish "%PROJECT%" -c %CONFIG% -r %RID% --self-contained false ^
  -p:PublishSingleFile=true ^
  -p:PublishReadyToRun=false ^
  -p:DebugType=None ^
  -p:DebugSymbols=false ^
  -p:ErrorOnDuplicatePublishOutputFiles=false ^
    -o "%STAGE_TINY%"

if errorlevel 1 (
    echo.
    echo [ERROR] Tiny publish failed.
    popd >nul
    exit /b 1
)

echo [2/2] Publishing standalone ^(self-contained single file^)...
dotnet publish "%PROJECT%" -c %CONFIG% -r %RID% --self-contained true ^
  -p:PublishSingleFile=true ^
  -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=true ^
  -p:PublishReadyToRun=false ^
  -p:DebugType=None ^
  -p:DebugSymbols=false ^
  -p:ErrorOnDuplicatePublishOutputFiles=false ^
    -o "%STAGE_STANDALONE%"

if errorlevel 1 (
    echo.
    echo [ERROR] Standalone publish failed.
    popd >nul
    exit /b 1
)

echo.
echo [DONE] Publish completed.
if not exist "%STAGE_TINY%\FakeScreen.exe" (
    echo [ERROR] tiny output not found.
    popd >nul
    exit /b 1
)

if not exist "%STAGE_STANDALONE%\FakeScreen.exe" (
    echo [ERROR] standalone output not found.
    popd >nul
    exit /b 1
)

copy /y "%STAGE_TINY%\FakeScreen.exe" "%FINAL_TINY%" >nul
copy /y "%STAGE_STANDALONE%\FakeScreen.exe" "%FINAL_STANDALONE%" >nul

if exist "%STAGE_TINY%" rmdir /s /q "%STAGE_TINY%"
if exist "%STAGE_STANDALONE%" rmdir /s /q "%STAGE_STANDALONE%"

for %%I in ("%FINAL_TINY%") do echo [SIZE] FakeScreen.exe = %%~zI bytes
for %%I in ("%FINAL_STANDALONE%") do echo [SIZE] FakeScreen_portable.exe = %%~zI bytes

echo.
echo [OK] %FINAL_TINY%
echo [OK] %FINAL_STANDALONE%
echo [NOTE] tiny mode needs installed .NET Desktop Runtime 8 on target PC.

popd >nul
exit /b 0
