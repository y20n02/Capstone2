param(
    [Parameter(Mandatory = $true)]
    [string]$PortName,

    [Parameter(Mandatory = $true)]
    [string]$CommandText
)

$port = $null

try {
    $port = New-Object System.IO.Ports.SerialPort($PortName, 115200)
    $port.NewLine = "`n"
    $port.DtrEnable = $false
    $port.RtsEnable = $false
    $port.Open()
    Start-Sleep -Milliseconds 400
    $port.WriteLine($CommandText)
    Start-Sleep -Milliseconds 50
    exit 0
}
catch {
    Write-Error $_
    exit 1
}
finally {
    if ($null -ne $port) {
        if ($port.IsOpen) {
            $port.Close()
        }
        $port.Dispose()
    }
}
