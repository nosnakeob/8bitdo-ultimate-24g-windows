# Pure conversion for the classic Bluetooth service record of the original 2.4G model.
function Convert-PadDescriptor {
    param([byte[]]$Record, [ValidateSet('Apply','Restore')][string]$Mode)
    if ($Record.Length -ne 372) { throw 'Unknown service record length.' }
    $hex = [BitConverter]::ToString($Record)
    if (!$hex.StartsWith('36-01-71-09-00-00-0A-00-02-00-00-09-00-01-35-03-19-11-24-')) {
        throw 'Unexpected HID service or record handle.'
    }
    $inputHeader = '09-02-06-35-83-35-81-08-22-25-7D-05-01-09-05-A1-01-85-03'
    $battery = '05-06-09-20-15-00-25-64-75-08-95-01-81-02-'
    $stock = '05-0F-09-70-85-05-15-00-25-64-75-08-95-04-91-02-C0'
    $fixed = '05-0F-09-70-85-A5-15-00-25-64-75-08-95-03-91-02-C0'
    if ([BitConverter]::ToString($Record,195,19) -ne $inputHeader) { throw 'Unknown gamepad input collection.' }
    $region = [BitConverter]::ToString($Record,291,31)
    if ($region -ne ($battery+$stock) -and $region -ne ($battery+$fixed)) {
        throw 'Unrecognized output or battery layout. No changes made.'
    }
    [byte[]]$copy = $Record.Clone()
    # Keep all SDP lengths and every input field. Only change the HID output ID and count.
    if ($Mode -eq 'Apply') { $copy[310] = 0xA5; $copy[318] = 3 }
    else { $copy[310] = 5; $copy[318] = 4 }
    return ,$copy
}
