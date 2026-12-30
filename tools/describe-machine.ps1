# Prints the facts that a test or benchmark result needs to mean anything.
# Fails when the WebView2 Runtime is missing, because the browser tests cannot run without it.
$ErrorActionPreference = 'Stop'
$os = Get-CimInstance Win32_OperatingSystem
$keys = 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}',
        'HKCU:\Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}'
$runtime = $keys | Where-Object { Test-Path $_ } | ForEach-Object { (Get-ItemProperty $_).pv } | Select-Object -First 1
[pscustomobject]@{
    Windows   = "$($os.Caption) $($os.Version)"
    Processor = (Get-CimInstance Win32_Processor | Select-Object -First 1).Name
    Cores     = [Environment]::ProcessorCount
    MemoryGB  = [math]::Round($os.TotalVisibleMemorySize / 1MB, 1)
    Graphics  = (Get-CimInstance Win32_VideoController).Name -join ', '
    WebView2  = $runtime
    DotNetSdk = dotnet --version
} | Format-List
if (-not $runtime) { throw 'The WebView2 Runtime is not installed.' }
