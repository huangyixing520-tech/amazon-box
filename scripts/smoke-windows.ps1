param(
    [Parameter(Mandatory = $true)]
    [string]$Executable
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path $Executable)) {
    throw "未找到 Shopick.exe：$Executable"
}

$process = Start-Process $Executable -PassThru
try {
    Start-Sleep -Seconds 5
    if ($process.HasExited) {
        throw "Shopick 启动后提前退出，退出码：$($process.ExitCode)"
    }

    Write-Host "Shopick Windows startup smoke test passed."
}
finally {
    if (-not $process.HasExited) {
        Stop-Process -Id $process.Id -Force
    }
}
