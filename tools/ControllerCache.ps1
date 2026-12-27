# Run Check without elevation. Write only with a physically unplugged Bluetooth adapter.
[CmdletBinding(SupportsShouldProcess=$true,ConfirmImpact='High')]
param([ValidateSet('Check','Apply','Restore')][string]$Mode='Check')
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\Descriptor.ps1"
$path = 'SYSTEM\CurrentControlSet\Services\BTHPORT\Parameters\Devices'
$hive = [Microsoft.Win32.Registry]::LocalMachine
$root = $hive.OpenSubKey($path)
if (!$root) { throw 'No Bluetooth service cache.' }
try {
    $matchesFound = @(foreach ($name in $root.GetSubKeyNames()) {
        if ($name -notmatch '^[0-9a-f]{12}$') { continue }
        $device = $root.OpenSubKey($name)
        if (!$device) { continue }
        try {
            if ($device.GetValue('VID') -eq 0x2DC8 -and $device.GetValue('PID') -eq 0x3012 -and
                $device.GetValue('VIDType') -eq 2) { $name }
        } finally { $device.Dispose() }
    })
} finally { $root.Dispose() }
if ($matchesFound.Count -ne 1) { throw 'Expected exactly one paired 2DC8:3012 Bluetooth device.' }
$devicePath = "$path\$($matchesFound[0])"
$value = '00020000'
$stores = 'CachedServices','DynamicCachedServices'
$original = @{}
$target = @{}
foreach ($store in $stores) {
    $key = $hive.OpenSubKey("$devicePath\$store")
    if (!$key) { throw 'Missing service cache.' }
    try { $original[$store] = $key.GetValue($value) } finally { $key.Dispose() }
    if ($original[$store] -isnot [byte[]]) { throw 'Missing HID service record.' }
    $target[$store] = Convert-PadDescriptor $original[$store] $(if ($Mode -eq 'Restore') {'Restore'} else {'Apply'})
    Write-Output ('{0} output ID 0x{1:X2}, payload {2} bytes' -f $store,$original[$store][310],$original[$store][318])
}
function Test-SameRecord([byte[]]$A,[byte[]]$B) {
    return [Convert]::ToBase64String($A) -ceq [Convert]::ToBase64String($B)
}
if (!(Test-SameRecord $original[$stores[0]] $original[$stores[1]])) { throw 'Service caches disagree. Refusing to write.' }
if ($Mode -eq 'Check') { return }
if (Test-SameRecord $original[$stores[0]] $target[$stores[0]]) { Write-Output 'Already in the requested state.'; return }
if (!$PSCmdlet.ShouldProcess('Paired 8BitDo 2DC8:3012 Bluetooth HID service caches',$Mode)) { return }
$admin = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if (!$admin.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'An elevated PowerShell is needed for writes.' }
function Assert-RadioOffline {
    $devices = @(Get-PnpDevice -PresentOnly -ErrorAction Stop)
    if (!$devices.Count -or ($devices | Where-Object {
        $_.InstanceId -like 'BTH\MS_BTHBRB*' -or $_.InstanceId -like 'BTHENUM\*' -or
        ($_.Class -eq 'Bluetooth' -and $_.InstanceId -like 'USB\*')
    })) { throw 'Disconnect the USB Bluetooth radio first. Do not use this on a built-in adapter.' }
}
Assert-RadioOffline
$backup = Join-Path $env:LOCALAPPDATA ('BatteryPad\Backup\'+[Guid]::NewGuid().ToString('N'))
$null = New-Item -Path $backup -ItemType Directory
foreach ($store in $stores) {
    $file = Join-Path $backup "$store.bin"
    [IO.File]::WriteAllBytes($file,$original[$store])
    if (!(Test-SameRecord ([IO.File]::ReadAllBytes($file)) $original[$store])) { throw 'Backup verification failed.' }
}
Write-Output "Local backup saved in $backup"
$keys = @{}
$written = @()
try {
    foreach ($store in $stores) {
        $keys[$store] = $hive.OpenSubKey("$devicePath\$store",$true)
        if (!$keys[$store]) { throw 'Cannot open service key.' }
    }
    Assert-RadioOffline
    foreach ($store in $stores) {
        $k = $keys[$store]
        if (!(Test-SameRecord ($k.GetValue($value)) $original[$store])) { throw 'Record changed during update.' }
        $k.SetValue($value,$target[$store],[Microsoft.Win32.RegistryValueKind]::Binary)
        $written += $store
        $k.Flush()
        if (!(Test-SameRecord ($k.GetValue($value)) $target[$store])) { throw 'Readback mismatch.' }
    }
    Write-Output 'Both records verified. Reconnect the adapter and controller, then run --probe.'
} catch {
    foreach ($store in $written) {
        try {
            $k = $keys[$store]
            if (!(Test-SameRecord ($k.GetValue($value)) $target[$store])) { throw 'Unexpected current value.' }
            $k.SetValue($value,$original[$store],[Microsoft.Win32.RegistryValueKind]::Binary)
            $k.Flush()
            if (!(Test-SameRecord ($k.GetValue($value)) $original[$store])) { throw 'Rollback mismatch.' }
        } catch { Write-Warning "Could not verify rollback of $store. Keep the local backup." }
    }
    throw
} finally { foreach ($k in $keys.Values) { if ($k) { $k.Dispose() } } }
