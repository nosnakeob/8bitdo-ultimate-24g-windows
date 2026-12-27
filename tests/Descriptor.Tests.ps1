$ErrorActionPreference='Stop'
. "$PSScriptRoot\..\tools\Descriptor.ps1"
# Synthetic sections only. Do not commit pairing data or exported cache records.
function Set-SampleBytes($Data,$Offset,$Hex) {
    foreach ($part in $Hex.Split('-')) { $Data[$Offset++] = [Convert]::ToByte($part,16) }
}
$record = New-Object byte[] 372
Set-SampleBytes $record 0 '36-01-71-09-00-00-0A-00-02-00-00-09-00-01-35-03-19-11-24'
Set-SampleBytes $record 195 '09-02-06-35-83-35-81-08-22-25-7D-05-01-09-05-A1-01-85-03'
Set-SampleBytes $record 291 '05-06-09-20-15-00-25-64-75-08-95-01-81-02-05-0F-09-70-85-05-15-00-25-64-75-08-95-04-91-02-C0'
$original = [Convert]::ToBase64String($record)
$fixed = Convert-PadDescriptor $record Apply
$diff = @(0..371 | Where-Object { $fixed[$_] -ne $record[$_] })
if (($diff -join ',') -ne '310,318' -or $fixed[310] -ne 165 -or $fixed[318] -ne 3) { throw 'Unexpected diff' }
if ([Convert]::ToBase64String((Convert-PadDescriptor $fixed Apply)) -ne [Convert]::ToBase64String($fixed)) { throw 'Second apply changed data' }
if ([Convert]::ToBase64String((Convert-PadDescriptor $fixed Restore)) -cne $original) { throw 'Restore failed' }
foreach ($position in 0,18,195,213,304,310,318,321) {
    $bad = $record.Clone()
    $bad[$position] = 255
    $rejected = $false
    try { $null = Convert-PadDescriptor $bad Apply } catch { $rejected=$true }
    if (!$rejected) { throw "Did not reject mutation at $position" }
}
Write-Output 'Descriptor guard, two-byte diff, idempotence and restore OK'
