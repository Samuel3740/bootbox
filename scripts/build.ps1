param(
    [switch]$RunTests,
    # 코드 서명 인증서 지문(CurrentUser\My). 비우면 서명하지 않는다.
    [string]$CertThumbprint
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$RepoRoot = Split-Path -Parent $PSScriptRoot
$SrcDir = Join-Path $RepoRoot "src"
$ConfigDir = Join-Path $RepoRoot "config"
$AssetsDir = Join-Path $RepoRoot "assets"
$BuildDir = Join-Path $RepoRoot "build"
$PayloadDir = Join-Path $BuildDir "payload"
$DistDir = Join-Path $RepoRoot "dist"

$NetDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$WpfDir = Join-Path $NetDir "WPF"
$Csc = Join-Path $NetDir "csc.exe"
if (-not (Test-Path $Csc)) {
    throw ".NET Framework C# compiler not found at: $Csc"
}

$IconPath = Join-Path $AssetsDir "bootbox.ico"
if (-not (Test-Path $IconPath)) {
    & (Join-Path $PSScriptRoot "generate_icon.ps1") -OutputPath $IconPath
}

$ManifestPath = Join-Path $SrcDir "app.manifest"

$SignTool = $null
if ($CertThumbprint) {
    $CertThumbprint = $CertThumbprint -replace '\s', ''
    $SignTool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue |
        Sort-Object { [version]$_.Directory.Parent.Name } | Select-Object -Last 1 -ExpandProperty FullName
    if (-not $SignTool) { throw "signtool.exe not found. Install the Windows SDK signing tools." }
}

function Invoke-CodeSign([string]$Path) {
    if (-not $SignTool) { return }
    & $SignTool sign /q /sha1 $CertThumbprint /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 $Path
    if ($LASTEXITCODE -ne 0) { throw "Signing failed: $Path" }
    $sig = Get-AuthenticodeSignature $Path
    if (-not $sig.TimeStamperCertificate) { throw "Signature has no timestamp: $Path" }
    if ($sig.Status -ne "Valid") { Write-Warning "Signed, but not trusted on this PC ($($sig.Status)): $Path" }
}

if (Test-Path $BuildDir) {
    Remove-Item -Path $BuildDir -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $PayloadDir | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $PayloadDir "installers") | Out-Null
New-Item -ItemType Directory -Force -Path $DistDir | Out-Null

# 1. Compile BootBox.exe (WPF Modern Fluent UI)
Write-Output "[1/4] Compiling BootBox.exe..."
& $Csc /nologo /utf8output /codepage:65001 /target:winexe /optimize+ `
    "/out:$PayloadDir\BootBox.exe" `
    "/win32icon:$IconPath" `
    "/win32manifest:$ManifestPath" `
    /r:System.dll /r:System.Core.dll /r:System.Runtime.Serialization.dll /r:System.Xml.dll /r:System.Xaml.dll `
    "/r:$WpfDir\WindowsBase.dll" `
    "/r:$WpfDir\PresentationCore.dll" `
    "/r:$WpfDir\PresentationFramework.dll" `
    "$SrcDir\BootBoxApp.cs" "$SrcDir\AssemblyInfo.cs" "$SrcDir\ProtectedPaths.cs" "$SrcDir\StandardUser.cs" "$SrcDir\HiddenConsole.cs" "$SrcDir\InstallSignal.cs"
if ($LASTEXITCODE -ne 0) { throw "Failed to compile BootBox.exe" }

# 2. Compile Uninstall.exe
Write-Output "[2/4] Compiling Uninstall.exe..."
& $Csc /nologo /utf8output /codepage:65001 /target:winexe /optimize+ `
    "/out:$PayloadDir\Uninstall.exe" `
    "/win32icon:$IconPath" `
    "/win32manifest:$ManifestPath" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    "$SrcDir\Uninstaller.cs" "$SrcDir\AssemblyInfo.cs" "$SrcDir\UserData.cs" "$SrcDir\ProtectedPaths.cs" "$SrcDir\StandardUser.cs" "$SrcDir\InstallSignal.cs"
if ($LASTEXITCODE -ne 0) { throw "Failed to compile Uninstall.exe" }

# 설치 파일 안에 들어가기 전에 서명해야 설치된 프로그램도 서명된 상태가 된다
Invoke-CodeSign (Join-Path $PayloadDir "BootBox.exe")
Invoke-CodeSign (Join-Path $PayloadDir "Uninstall.exe")

# 3. Assemble payload archive
Write-Output "[3/4] Packaging payload.zip..."
Copy-Item (Join-Path $ConfigDir "apps.json") (Join-Path $PayloadDir "apps.json") -Force
Copy-Item $IconPath (Join-Path $PayloadDir "bootbox.ico") -Force
Copy-Item (Join-Path $RepoRoot "README.md"), (Join-Path $RepoRoot "README.ko.md") $PayloadDir -Force

$guideText = @(
    "Put installer files (.exe / .msi) here for apps that winget does not have.",
    "Example: BootBox runs an easyDSP installer placed here. Without one, it opens the official download page.",
    "",
    "이 폴더(installers)는 winget을 지원하지 않는 전용 설치 파일(.exe / .msi)을 보관하는 곳입니다.",
    "예: easyDSP 설치 파일을 넣어두면 BootBox에서 자동 실행되며, 파일이 없으면 공식 다운로드 페이지를 열어줍니다."
) -join "`r`n"
[System.IO.File]::WriteAllText(
    (Join-Path $PayloadDir "installers\README_installers.txt"),
    $guideText,
    (New-Object System.Text.UTF8Encoding($true))
)

$ZipPath = Join-Path $BuildDir "payload.zip"
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($PayloadDir, $ZipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false)

# 4. Compile single-file BootBox_Setup.exe (WPF Modern Fluent UI)
$SetupExe = Join-Path $DistDir "BootBox_Setup.exe"
Write-Output "[4/4] Compiling dist\BootBox_Setup.exe..."
& $Csc /nologo /utf8output /codepage:65001 /target:winexe /optimize+ `
    "/out:$SetupExe" `
    "/win32icon:$IconPath" `
    "/win32manifest:$ManifestPath" `
    "/resource:$ZipPath,BootBox.Payload.zip" `
    /r:System.dll /r:System.Core.dll /r:System.Windows.Forms.dll /r:System.Xaml.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll `
    "/r:$WpfDir\WindowsBase.dll" `
    "/r:$WpfDir\PresentationCore.dll" `
    "/r:$WpfDir\PresentationFramework.dll" `
    "$SrcDir\Installer.cs" "$SrcDir\AssemblyInfo.cs" "$SrcDir\UserData.cs" "$SrcDir\ProtectedPaths.cs" "$SrcDir\StandardUser.cs" "$SrcDir\InstallSignal.cs"
if ($LASTEXITCODE -ne 0) { throw "Failed to compile BootBox_Setup.exe" }
Invoke-CodeSign $SetupExe

$hashObj = Get-FileHash -Path $SetupExe -Algorithm SHA256
$hashLine = "$($hashObj.Hash.ToLowerInvariant())  BootBox_Setup.exe"
[System.IO.File]::WriteAllText("$SetupExe.sha256", "$hashLine`r`n", (New-Object System.Text.UTF8Encoding($false)))
Write-Output "Build complete: $SetupExe ($((Get-Item $SetupExe).Length) bytes)"
Write-Output "SHA256: $($hashObj.Hash.ToLowerInvariant())"

if ($RunTests) {
    Write-Output "Running end-to-end verification (install -> selftest -> uninstall)..."
    $verifyDir = Join-Path $BuildDir "verify-install"
    $p1 = Start-Process -FilePath $SetupExe -ArgumentList "--test-install `"$verifyDir`"" -Wait -PassThru
    if ($p1.ExitCode -ne 0) { throw "Installer --test-install failed with code $($p1.ExitCode)" }

    $stOut = Join-Path $BuildDir "selftest.txt"
    $p2 = Start-Process -FilePath (Join-Path $verifyDir "BootBox.exe") -ArgumentList "--selftest --selftest-out `"$stOut`"" -Wait -PassThru
    if ($p2.ExitCode -ne 0) { throw "BootBox.exe --selftest failed with code $($p2.ExitCode)" }
    Write-Output ([System.IO.File]::ReadAllText($stOut, [System.Text.Encoding]::UTF8))

    # 사용자 파일 보존 검증: 편집한 목록은 재설치 때 백업되고, 넣어 둔 파일은 제거 후에도 남아야 한다
    $marker = Join-Path $verifyDir "installers\user-marker.txt"
    Set-Content -Path $marker -Value "keep"
    Add-Content -Path (Join-Path $verifyDir "apps.json") -Value " "
    $p4 = Start-Process -FilePath $SetupExe -ArgumentList "--test-install `"$verifyDir`"" -Wait -PassThru
    if ($p4.ExitCode -ne 0) { throw "Reinstall failed with code $($p4.ExitCode)" }
    if (@(Get-ChildItem $verifyDir -Filter "apps.json.bak-*").Count -ne 1) { throw "Edited apps.json was not backed up" }

    $p3 = Start-Process -FilePath $SetupExe -ArgumentList "--test-uninstall `"$verifyDir`"" -Wait -PassThru
    if ($p3.ExitCode -ne 0) { throw "Installer --test-uninstall failed with code $($p3.ExitCode)" }
    if (Test-Path (Join-Path $verifyDir "BootBox.exe")) { throw "Uninstall verification failed: BootBox.exe still exists" }
    if (-not (Test-Path $marker)) { throw "Uninstall verification failed: user installer file was deleted" }
    Remove-Item -Path $verifyDir -Recurse -Force
    Write-Output "UNINSTALL_TEST_OK: Program files removed, user files kept"

    # "모두 삭제": 폴더 이름이 BootBox가 아니어도 BootBox 파일은 모두 지우고, 같은 폴더의 다른 파일은 남겨야 한다
    $customDir = Join-Path $BuildDir "verify custom"
    $p5 = Start-Process -FilePath $SetupExe -ArgumentList "--test-install `"$customDir`"" -Wait -PassThru
    if ($p5.ExitCode -ne 0) { throw "Installer --test-install failed with code $($p5.ExitCode)" }
    Set-Content -Path (Join-Path $customDir "installers\user-marker.txt") -Value "delete"
    Add-Content -Path (Join-Path $customDir "apps.json") -Value " "
    New-Item -ItemType Directory -Path (Join-Path $customDir "other-app") | Out-Null
    Set-Content -Path (Join-Path $customDir "other-app\keep.txt") -Value "keep"
    $p6 = Start-Process -FilePath $SetupExe -ArgumentList "--test-uninstall `"$customDir`" --delete-all" -Wait -PassThru
    if ($p6.ExitCode -ne 0) { throw "Installer --test-uninstall --delete-all failed with code $($p6.ExitCode)" }
    $left = @(Get-ChildItem $customDir -Recurse -File | ForEach-Object { $_.Name }) -join ","
    if ($left -ne "keep.txt") { throw "Delete-all verification failed: files left: $left" }
    Remove-Item -Path $customDir -Recurse -Force
    Write-Output "DELETE_ALL_TEST_OK: BootBox files removed, other files kept"
}
